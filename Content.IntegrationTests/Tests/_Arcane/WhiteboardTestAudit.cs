#nullable enable
using System.Collections.Generic;
using Content.Arcane.Server.Paint;
using Content.Arcane.Shared.Paint;
using Content.Arcane.Shared.Whiteboard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class WhiteboardTestAudit : InteractionTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        AdminLogsEnabled = true,
    };

    [Test]
    public async Task PaintingAndErasingKeepTheDrawingInTheirAuditPreviews()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        var name = $"board audit {Guid.NewGuid():N}";
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(STarget!.Value, name));
        await Interact();
        await Pair.RunUntilSynced();
        await SendBui(WhiteboardUiKey.Key, new WhiteboardStrokeMessage(Color.Red, [(1, 0), (2, 0)]));
        await SendBui(WhiteboardUiKey.Key, new WhiteboardStrokeMessage(Color.Red, [(1, 0), (2, 0)], true));
        await CloseBui(WhiteboardUiKey.Key);

        var filter = new LogFilter { Search = name, Types = new HashSet<LogType> { LogType.Paint } };
        var logs = Server.ResolveDependency<IAdminLogManager>();
        var previews = new List<PaintImage>();
        await PoolManager.WaitUntil(Server, async () =>
        {
            previews.Clear();
            await foreach (var json in logs.AllJson(filter))
            {
                using (json)
                {
                    if (json.RootElement.TryGetProperty("image", out var image) &&
                        image.GetString() is { } encoded && PaintImageCodec.Decode(encoded) is { } snapshot)
                        previews.Add(snapshot);
                }
            }

            return previews.Count == 2;
        });

        Assert.That(previews[0].GetPixel(1), Is.EqualTo(Color.Red));
        Assert.That(previews[1].GetPixel(1), Is.EqualTo(Color.Red));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!.Pixels[1], Is.Zero));
    }

    [Test]
    public async Task ReplacingTheImageSeparatesEraseAuditSessions()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        var name = $"board replacement audit {Guid.NewGuid():N}";
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(STarget!.Value, name));
        await Interact();
        await Pair.RunUntilSynced();

        await Replace(Color.Red);
        var erase = new WhiteboardStrokeMessage(Color.White, [(1, 0)], true);
        await SendBui(WhiteboardUiKey.Key, erase);
        // Pixel 2 stays visible, so this first erasure does not replace the image.
        await Replace(Color.Blue);
        await SendBui(WhiteboardUiKey.Key, erase);
        await CloseBui(WhiteboardUiKey.Key);

        var filter = new LogFilter { Search = name, Types = new HashSet<LogType> { LogType.Paint } };
        var logs = Server.ResolveDependency<IAdminLogManager>();
        var previews = new List<Color>();
        await PoolManager.WaitUntil(Server, async () =>
        {
            previews.Clear();
            await foreach (var json in logs.AllJson(filter))
            {
                using (json)
                {
                    if (json.RootElement.TryGetProperty("image", out var image) &&
                        image.GetString() is { } encoded && PaintImageCodec.Decode(encoded) is { } snapshot)
                        previews.Add(snapshot.GetPixel(1));
                }
            }

            return previews.Count >= 2;
        });
        Assert.That(previews, Is.EquivalentTo(new[] { Color.Red, Color.Blue }));

        Task Replace(Color color) => Server.WaitAssertion(() =>
        {
            var board = STarget!.Value;
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(board);
            var image = new PaintImage(surface.Size.X, surface.Size.Y, surface.Background);
            image.Pixels[1] = image.Pixels[2] = image.FindOrAddColor(color, out _);
            Assert.That(SEntMan.System<PaintSurfaceSystem>().SetImage((board, surface), image), Is.True);
        });
    }
}
