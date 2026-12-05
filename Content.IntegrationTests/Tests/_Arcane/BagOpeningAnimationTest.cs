// Arcane-Start
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.ItemAnimations;
using Content.Arcane.Common.CCVar;
using Content.Client.Storage.Systems;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class BagOpeningAnimationTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task OpeningMovesOnlyTheIconWhileTransfersStillDeformWornLayers(int location)
    {
        var bag = await Spawn("ClothingBackpackCargo");
        var prepared = location == 0;
        await Server.WaitPost(() =>
        {
            if (location == 1)
                prepared = HandSys.TryPickup(SPlayer, ToServer(bag), animate: false);
            if (location == 2)
                prepared = Server.System<InventorySystem>().TryEquip(SPlayer, ToServer(bag), "back", force: true);
        });
        Assert.That(prepared, Is.True);
        await RunTicks(1);
        await RunUntilSynced();

        var layerCount = 0;
        var openingAngle = 0d;
        var openingScale = Vector2.Zero;
        var restartElapsed = -1f;
        var reopeningKeptAngle = false;
        var insertionScale = Vector2.Zero;
        var removalScale = Vector2.Zero;
        var layersKeptTheirRotation = true;
        var layersCompressed = location == 0;
        var layersStretchedOnRemoval = location == 0;
        var restored = false;
        await Client.WaitPost(() =>
        {
            var uid = ToClient(bag);
            var sprites = Client.System<SpriteSystem>();
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var scale = sprite.Scale;
            var rotation = sprite.Rotation + Angle.FromDegrees(7);
            sprites.SetRotation((uid, sprite), rotation);
            var visuals = Client.System<BagRustleVisualSystem>();
            var storage = Client.System<StorageSystem>();
            storage.OpenStorageUI(uid, CPlayer);
            if (!CEntMan.TryGetComponent<BagRustleVisualComponent>(uid, out var state))
                return;

            var layers = state.Layers.Select(entry => (entry.Layer, entry.Layer.Scale, entry.Layer.Rotation)).ToArray();
            layerCount = layers.Length;
            visuals.FrameUpdate(0.2f);
            openingAngle = (sprite.Rotation - rotation).Degrees;
            openingScale = sprite.Scale / scale;
            layersKeptTheirRotation &= layers.All(entry => entry.Layer.Rotation == entry.Rotation && entry.Layer.Scale == entry.Scale);
            var beforeReopening = sprite.Rotation;
            storage.OpenStorageUI(uid, CPlayer);
            restartElapsed = state.OpeningElapsed;
            reopeningKeptAngle = sprite.Rotation == beforeReopening;

            storage.NotifyStorageVisuals(uid, CPlayer);
            visuals.FrameUpdate(0.15f);
            insertionScale = sprite.Scale / scale;
            if (layers.Length > 0)
                layersCompressed = layers.All(entry => Vector2.Distance(entry.Layer.Scale / entry.Scale, new Vector2(1.1f, 0.9f)) < 0.0001f);
            storage.NotifyStorageVisuals(uid, CPlayer, removing: true);
            visuals.FrameUpdate(0.15f);
            removalScale = sprite.Scale / scale;
            if (layers.Length > 0)
                layersStretchedOnRemoval = layers.All(entry => Vector2.Distance(entry.Layer.Scale / entry.Scale, new Vector2(0.9f, 1.1f)) < 0.0001f);
            layersKeptTheirRotation &= layers.All(entry => entry.Layer.Rotation == entry.Rotation);

            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var enabled = cfg.GetCVar(ArcaneCVars.ItemAnimations);
            try
            {
                cfg.SetCVar(ArcaneCVars.ItemAnimations, false);
                visuals.FrameUpdate(0);
                restored = Vector2.Distance(sprite.Scale, scale) < 0.0001f &&
                    System.Math.Abs((sprite.Rotation - rotation).Degrees) < 0.0001 &&
                    layers.All(entry => Vector2.Distance(entry.Layer.Scale, entry.Scale) < 0.0001f && entry.Layer.Rotation == entry.Rotation);
            }
            finally
            {
                cfg.SetCVar(ArcaneCVars.ItemAnimations, enabled);
            }
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(System.Math.Abs(openingAngle), Is.EqualTo(25).Within(0.001));
            Assert.That(openingScale, Is.EqualTo(Vector2.One));
            Assert.That(restartElapsed, Is.Zero, "Under the one-window policy, OpenStorageUI closes and reopens the window.");
            Assert.That(reopeningKeptAngle, Is.True, "Reopening must start at the current angle without snapping.");
            if (location != 0)
                Assert.That(layerCount, Is.GreaterThan(0), "Inspect actual held/equipped layers, not an empty binding.");
            Assert.That(layersKeptTheirRotation, Is.True);
            Assert.That(layersCompressed, Is.True);
            Assert.That(layersStretchedOnRemoval, Is.True);
            Assert.That(Vector2.Distance(insertionScale, new Vector2(1.1f, 0.9f)), Is.LessThan(0.0001f));
            Assert.That(Vector2.Distance(removalScale, new Vector2(0.9f, 1.1f)), Is.LessThan(0.0001f));
            Assert.That(restored, Is.True);
        }
    }
}
// Arcane-End
