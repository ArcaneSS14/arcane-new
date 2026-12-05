// Arcane-Start
#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Animations;
using Content.Client.Inventory;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Inventory;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class OwnInventoryPickupTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task CompletedOrStoppedClonesWaitForTheAnimationPlayerBeforeDeletion()
    {
        try
        {
            await CheckCloneRelease();
        }
        catch (Exception error)
        {
            // Register the failure on the test thread so dirty-dispose warnings cannot hide it.
            Assert.Fail($"Client clone lifecycle regression failed: {error}");
        }
    }

    private async Task CheckCloneRelease()
    {
        var source = await SpawnTarget("Crowbar");
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var pickup = Client.System<EntityPickupAnimationSystem>();
            var player = Client.System<AnimationPlayerSystem>();
            foreach (var stopEarly in new[] { false, true })
            {
                var origin = CEntMan.GetComponent<TransformComponent>(ToClient(source)).Coordinates;
                pickup.AnimateEntityPickup(ToClient(source), origin, origin.Position + Vector2.UnitX, Angle.Zero);
                EntityUid? clone = null;
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
                while (query.MoveNext(out var uid, out _))
                {
                    Assert.That(clone, Is.Null);
                    clone = uid;
                }
                Assert.That(clone, Is.Not.Null);
                Assert.That(CEntMan.HasComponent<Robust.Shared.Spawners.TimedDespawnComponent>(clone!.Value), Is.False,
                    "A simulation tick must not expire an active clone while rendering is stalled.");
                if (stopEarly)
                    player.Stop(clone.Value, "fancy_pickup_anim");
                else
                    player.FrameUpdate(2f); // A stalled render frame still completes safely.
                pickup.FrameUpdate(0);
                Assert.That(CEntMan.EntityExists(clone.Value), Is.True,
                    "Keep metadata alive until the animation player can remove its finished entry.");
                Assert.That(CEntMan.GetComponent<SpriteComponent>(clone.Value).Visible, Is.False);
                player.FrameUpdate(0);
                pickup.FrameUpdate(0);
                Assert.That(CEntMan.EntityExists(clone.Value), Is.False);
            }
        });
    }

    [TestCase(0)]
    [TestCase(90)]
    public async Task UnequippedItemsStayUprightForEveryFacing(int gridRotation)
    {
        // Cycling many outfits must not leave the fixture incapacitated by the empty map's vacuum.
        await Server.WaitPost(() => SEntMan.EnsureComponent<Content.Shared.Damage.Components.GodmodeComponent>(SPlayer));
        foreach (var (prototype, slot) in new[]
        {
            ("ClothingBackpackCargo", "back"),
            ("PassengerPDA", "id"),
            ("ClothingBeltUtility", "belt"),
            ("ClothingUniformJumpsuitColorGrey", "jumpsuit"),
            ("ClothingEyesGlassesSunglasses", "eyes"),
            ("ClothingHeadHatHardhatYellow", "head"),
            ("ClothingShoesColorBlack", "shoes"),
            ("ClothingHandsGlovesColorBlack", "gloves"),
            ("ClothingMaskGas", "mask")
        })
            await CheckItem(prototype, slot, gridRotation);
    }

    private async Task CheckItem(string prototype, string slot, int gridRotation)
    {
        var facings = new[] { 0, 90, 180, 270 };
        var bag = await Spawn(prototype, PlayerCoords);
        var equipped = false;
        await Server.WaitPost(() =>
        {
            Transform.SetLocalRotationNoLerp(Xform(SPlayer).ParentUid, Angle.FromDegrees(gridRotation));
            Transform.SetLocalRotationNoLerp(SPlayer, Angle.FromDegrees(facings[0]));
            equipped = Server.System<InventorySystem>().TryEquip(SPlayer, ToServer(bag), slot, force: true);
        });
        Assert.That(equipped, Is.True, $"Could not equip {prototype} in {slot}.");
        await RunTicks(1);
        await RunUntilSynced();

        var samples = new List<(int Count, bool Upright, bool Held, bool Reequipped,
            Vector2 Start, Vector2 End, Vector2 Scale, Vector2 FadeScale, double Turn)>();
        var originalUpright = true;
        var changedOriginal = false;
        await Client.WaitPost(() =>
        {
            originalUpright = CEntMan.GetComponent<SpriteComponent>(ToClient(bag)).NoRotation;
        });
        for (var facingIndex = 0; facingIndex < facings.Length; facingIndex++)
        {
            var facing = facings[facingIndex];
            (int Count, bool Upright, bool Held, bool Reequipped, Vector2 Start, Vector2 End,
                Vector2 Scale, Vector2 FadeScale, double Turn) sample = default;
            await Client.WaitPost(() =>
            {
                var uid = ToClient(bag);
                var source = CEntMan.GetComponent<SpriteComponent>(uid);
                var transforms = Client.System<TransformSystem>();
                var inventory = Client.System<ClientInventorySystem>();
                var hands = Client.System<Content.Client.Hands.Systems.HandsSystem>();
                var actorPosition = transforms.GetMapCoordinates(CPlayer).Position;
                var eyeRotation = Client.ResolveDependency<IEyeManager>().CurrentEye.Rotation;
                var actorTransform = CEntMan.GetComponent<TransformComponent>(CPlayer);
                var parentTransform = CEntMan.GetComponent<TransformComponent>(actorTransform.ParentUid);
                Assert.That(Vector2.Distance(actorTransform.LocalRotation.RotateVec(Vector2.UnitX),
                    Angle.FromDegrees(facing).RotateVec(Vector2.UnitX)), Is.LessThan(0.0001f), "The requested facing must reach the client before the click.");
                Assert.That(Vector2.Distance(parentTransform.LocalRotation.RotateVec(Vector2.UnitX),
                    Angle.FromDegrees(gridRotation).RotateVec(Vector2.UnitX)), Is.LessThan(0.0001f), "The grid rotation must reach the client before the click.");
                // Exercise the real predictive inventory button, including its session event envelope.
                inventory.UIInventoryActivate(slot);
                var count = 0;
                var upright = false;
                var start = new Vector2(float.NaN);
                var end = start;
                var scale = start;
                var fadeScale = start;
                var turn = double.NaN;
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
                while (query.MoveNext(out var clone, out _, out var sprite))
                {
                    count++;
                    upright = sprite.NoRotation;
                    start = eyeRotation.RotateVec(transforms.GetMapCoordinates(clone).Position - actorPosition);
                    Client.System<AnimationPlayerSystem>().FrameUpdate(0.3f);
                    end = eyeRotation.RotateVec(transforms.GetMapCoordinates(clone).Position - actorPosition);
                    scale = sprite.Scale / source.Scale;
                    turn = sprite.Rotation.Degrees - source.Rotation.Degrees;
                    Client.System<AnimationPlayerSystem>().FrameUpdate(0.05f);
                    fadeScale = sprite.Scale / source.Scale;
                    CEntMan.DeleteEntity(clone);
                }
                var held = hands.IsHolding(CPlayer, uid);
                sample = (count, upright, held, false, start, end, scale, fadeScale, turn);
                changedOriginal |= source.NoRotation != originalUpright;
            });
            // Re-equip authoritatively between clicks; never queue four slot toggles over a local-only reset.
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
            await Server.WaitPost(() =>
            {
                sample.Reequipped = Server.System<InventorySystem>().TryEquip(SPlayer, ToServer(bag), slot, force: true);
                if (sample.Reequipped && facingIndex + 1 < facings.Length)
                    Transform.SetLocalRotationNoLerp(SPlayer, Angle.FromDegrees(facings[facingIndex + 1]));
            });
            await RunTicks(1);
            await RunUntilSynced();
            samples.Add(sample);
        }

        if (prototype == "ClothingBackpackCargo")
            Assert.That(originalUpright, Is.False, "Cargo backpack reproduces the rotating source sprite.");
        Assert.That(changedOriginal, Is.False, "Only temporary pickup clones may change their rendering policy.");
        Assert.That(samples, Has.Count.EqualTo(4));
        foreach (var sample in samples)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(sample.Count, Is.EqualTo(1), prototype);
                Assert.That(sample.Upright, Is.True);
                Assert.That(sample.Held, Is.True);
                Assert.That(sample.Reequipped, Is.True);
                Assert.That(System.Math.Abs(sample.Start.X), Is.EqualTo(6f / 32).Within(0.0001f));
                Assert.That(sample.Start.Y, Is.EqualTo(0).Within(0.0001f));
                Assert.That(Vector2.Distance(sample.End, new Vector2(0, 10f / 32)), Is.LessThan(0.0001f));
                Assert.That(Vector2.Distance(sample.Scale, new Vector2(0.4875f)), Is.LessThan(0.0001f));
                Assert.That(Vector2.Distance(sample.FadeScale, sample.Scale), Is.LessThan(0.0001f));
                Assert.That(System.Math.Abs(sample.Turn), Is.EqualTo(30).Within(0.001));
            }
        }
    }
}
// Arcane-End
