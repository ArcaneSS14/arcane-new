using System.Collections.Generic;
using Content.Arcane.Client.Humanoid.DirectionalLayering;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class BunchOfTweaksVisualTest : InteractionTest
{
    protected override string PlayerPrototype => "MobReptilian";

    [TestCase("ReptilianTongue", "reptilian_tongue")]
    [TestCase("ReptilianTongueFast", "reptilian_tongue_fast")]
    [TestCase("ReptilianTongueSlow", "reptilian_tongue_slow")]
    public async Task MaskHidesTongue(string marking, string state)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(SPlayer, new()
            {
                ["Head"] = new()
                {
                    [HumanoidVisualLayers.SnoutCover] = new List<Marking> { new(marking, 1) },
                },
            });
        });
        await RunTicks(20);
        await AssertTongueVisibility(true);

        await SpawnTarget("ClothingMaskGas");
        await Pickup();
        await UseInHand();
        await AwaitDoAfters();
        await RunTicks(20);
        await AssertTongueVisibility(false);

        await Server.WaitPost(() => SEntMan.DeleteEntity(STarget));
        await RunTicks(20);
        await AssertTongueVisibility(true);

        Task AssertTongueVisibility(bool visible)
        {
            return Client.WaitAssertion(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                var layer = sprites.LayerMapGet(CPlayer, $"{marking}-{state}");
                var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
                Assert.That(sprite[layer].Visible, Is.EqualTo(visible));
            });
        }
    }

    [Test]
    public async Task FireflyOverlayStaysAboveWingsAndBelowEquipment()
    {
        await SpawnTarget("MobMoth");
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(STarget!.Value, new()
            {
                ["Wings"] = new()
                {
                    [HumanoidVisualLayers.Wings] = new List<Marking> { new("MothWingsDefault", 1) },
                    [HumanoidVisualLayers.WingsOverlay] = new List<Marking> { new("MothFireflyOverlay", 1) },
                },
            });
        });
        await RunTicks(20);

        await Client.WaitAssertion(() =>
        {
            var moth = CTarget!.Value;
            var sprites = CEntMan.System<SpriteSystem>();
            var layering = CEntMan.System<DirectionalLayeringSystem>();
            // Repeat front after turning to catch ordering that depends on the previous view.
            foreach (var direction in new[] { Direction.South, Direction.North, Direction.East, Direction.West, Direction.South })
            {
                layering.ApplyDummyOrdering(moth, direction);
                var wings = sprites.LayerMapGet(moth, "MothWingsDefault-atlas");
                var overlay = sprites.LayerMapGet(moth, "MothFireflyOverlay-firefly_secondary_front");
                var back = sprites.LayerMapGet(moth, "back");
                var wingsBehind = sprites.LayerMapGet(moth, "MothWingsDefaultBehind-atlas_behind");
                var overlayBehind = sprites.LayerMapGet(moth, "MothFireflyOverlayBehind-firefly_secondary_behind");
                var chest = sprites.LayerMapGet(moth, HumanoidVisualLayers.Chest);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(overlay, Is.GreaterThan(wings), $"Front glow must cover wings facing {direction}.");
                    Assert.That(overlay, Is.LessThan(back), $"Front glow must stay below equipment facing {direction}.");
                    Assert.That(overlayBehind, Is.GreaterThan(wingsBehind), $"Rear glow must cover rear wings facing {direction}.");
                    Assert.That(overlayBehind, Is.LessThan(chest), $"Rear glow must stay behind the body facing {direction}.");
                }
            }
        });
    }
}
