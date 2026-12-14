#nullable enable
using System.IO;
using Content.Arcane.Server.Photography;
using Content.Arcane.Shared.Photography;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ScenePhotoTest : InteractionTest
{
    [Test]
    public async Task ChangingActiveHandKeepsCaptureEligible()
    {
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<EyeComponent>(SPlayer);
            HandSys.AddHand((SPlayer, Hands), "hand_left", HandLocation.Left);
        });

        var camera = ToServer(await PlaceInHands("TravelCamera"));
        await SwapHands();

        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.Not.EqualTo(camera));
            Assert.That(SEntMan.System<ScenePhotoSystem>().CanFinishCapture(SPlayer, camera), Is.True);
        });
    }

    [Test]
    public async Task SavedPrintRestoresItsImageAndViewer()
    {
        await SpawnTarget("PhotographBlack");
        await Server.WaitAssertion(() =>
        {
            var id = STarget!.Value;
            var photo = SEntMan.EnsureComponent<ScenePhotoComponent>(id);
            photo.Pixels = new byte[ScenePhotoRules.PixelBytes];
            photo.Pixels[2] = 220;

            var loader = SEntMan.System<MapLoaderSystem>();
            using var output = new StringWriter();
            Assert.That(loader.TrySaveEntity(id, output), Is.True);
            using var input = new StringReader(output.ToString());
            Assert.That(loader.TryLoadEntity(input, "saved scene photograph", out var loaded), Is.True);
            var uid = loaded!.Value.Owner;
            var restored = SEntMan.GetComponent<ScenePhotoComponent>(uid);
            Assert.That(restored.Pixels, Is.EqualTo(photo.Pixels));
            Assert.That(SUiSys.HasUi(uid, ScenePhotoUiKey.Key), Is.True);
            SEntMan.DeleteEntity(uid);
        });
    }
}
