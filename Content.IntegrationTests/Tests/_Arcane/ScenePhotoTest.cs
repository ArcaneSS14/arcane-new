#nullable enable
using System.IO;
using Content.Arcane.Server.Photography;
using Content.Arcane.Shared.Photography;
using Content.Client.Viewport;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.Components;
using Content.Shared.Photography;
using Content.Trauma.Shared.Heretic.Components.PathSpecific.Lock;
using Robust.Client.State;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ScenePhotoTest : InteractionTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task ShutterAndUploadRespectHandSwitchAndSceneVisibility(bool protectedScene)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<EyeComponent>(SPlayer);
            HandSys.AddHand((SPlayer, Hands), "hand_left", HandLocation.Left);
            if (protectedScene)
            {
                var subject = SEntMan.SpawnEntity("InteractionTestMob", SEntMan.GetCoordinates(PlayerCoords));
                SEntMan.EnsureComponent<DigitalCamouflageComponent>(subject);
            }
        });

        var camera = ToServer(await PlaceInHands("TravelCamera"));
        await Client.WaitPost(() =>
        {
            // The test supplies a frame instead of using the headless renderer.
            if (Client.ResolveDependency<IStateManager>().CurrentState is IMainViewportState state)
                state.Viewport.Viewport.RenderPaused = true;
        });

        try
        {
            await Server.WaitAssertion(() => Assert.That(InteractSys.UseInHandInteraction(SPlayer, camera), Is.True));
            await SwapHands();
            await Pair.RunUntilSynced();

            uint? ticket = null;
            await Client.WaitAssertion(() =>
            {
                ticket = CEntMan.System<ScenePhotoCaptureObserverSystem>().Ticket;
                if (protectedScene)
                    Assert.That(ticket, Is.Null, "A nearby camouflaged entity must prevent a scene request.");
                else
                    Assert.That(ticket, Is.Not.Null, "A normal shutter must send a scene request.");
            });

            await Server.WaitAssertion(() =>
            {
                // In both cases the normal photography system has already issued the paper print.
                var photo = HandSys.GetActiveItem(SPlayer);
                Assert.That(photo, Is.Not.Null.And.Not.EqualTo(camera));
                Assert.That(SEntMan.HasComponent<PhotographComponent>(photo!.Value), Is.True);
                Assert.That(SEntMan.HasComponent<ScenePhotoComponent>(photo.Value), Is.False);
                if (protectedScene)
                    return;

                var pixels = new byte[ScenePhotoRules.PixelBytes];
                pixels[2] = 220;
                // The integration transport recycles its input before invoking the NetMessage handler.
                // Only substitute the frame reader; use the real session, received ticket and completion.
                SEntMan.System<ScenePhotoSystem>().CompleteCapture(ServerSession!, ticket!.Value, () => pixels);
                Assert.That(SEntMan.GetComponent<ScenePhotoComponent>(photo.Value).Pixels, Is.EqualTo(pixels));
                Assert.That(SUiSys.HasUi(photo.Value, ScenePhotoUiKey.Key), Is.True);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (Client.ResolveDependency<IStateManager>().CurrentState is IMainViewportState state)
                    state.Viewport.Viewport.RenderPaused = false;
                CEntMan.System<ScenePhotoCaptureObserverSystem>().Ticket = null;
            });
        }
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

public sealed partial class ScenePhotoCaptureObserverSystem : EntitySystem
{
    public uint? Ticket { get; set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SceneCaptureRequest>(request => Ticket = request.Ticket);
    }
}
