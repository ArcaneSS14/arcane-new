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
}
