using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Throwing;
using Robust.Server.GameObjects;
using Robust.Shared.Physics.Components;
// Arcane-Start
using Content.Shared.CombatMode;
using Content.Shared.Damage.Systems;
using Content.Shared.Input;
using Content.Shared.Weapons.Misc;
using Robust.Shared.GameObjects;
// Arcane-End

namespace Content.IntegrationTests.Tests.Physics;

public sealed class ItemThrowingTest : InteractionTest
{
    // Arcane-Start
    [TestCase(true)]
    [TestCase(false)]
    public async Task DisarmPredictsHandsOutcomeWithoutPredictingFlight(bool holdingItem)
    {
        NetEntity? pen = holdingItem ? await PlaceInHands("Pen") : null;
        var attacker = await Spawn("InteractionTestMob");
        await Client.WaitPost(() => CEntMan.EnsureComponent<Robust.Client.GameObjects.SpriteComponent>(CPlayer));
        await Server.WaitPost(() => SEntMan.EnsureComponent<StaminaComponent>(SPlayer));
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var ev = new DisarmedEvent(CPlayer, ToClient(attacker), 1f) { StaminaDamage = 10f };
            Assert.That(ev.DisarmProbability, Is.EqualTo(1f));
            CEntMan.EventBus.RaiseLocalEvent(CPlayer, ref ev);
            Assert.That(ev.Handled, Is.EqualTo(holdingItem));
            var stamina = CEntMan.System<SharedStaminaSystem>().GetStaminaDamage(CPlayer);
            Assert.That(stamina, holdingItem ? Is.Zero : Is.GreaterThan(0f));
            if (pen is { } item)
            {
                Assert.That(CEntMan.HasComponent<ThrownItemComponent>(ToClient(item)), Is.False);
                Assert.That(CEntMan.GetComponent<PhysicsComponent>(ToClient(item)).LinearVelocity, Is.EqualTo(Vector2.Zero));
            }
        });

        await Server.WaitAssertion(() =>
        {
            var ev = new DisarmedEvent(SPlayer, ToServer(attacker), 1f) { StaminaDamage = 10f };
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
            Assert.That(ev.Handled, Is.EqualTo(holdingItem));
            var stamina = SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(SPlayer);
            Assert.That(stamina, holdingItem ? Is.Zero : Is.GreaterThan(0f));
            if (pen is { } item)
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(ToServer(item)), Is.True);
        });
    }

    [Test]
    public async Task ClientTetherReleaseDoesNotCreateThrowState()
    {
        var gun = await Spawn("Pen");
        var target = await Spawn("Pen");
        await Client.WaitAssertion(() =>
        {
            var gunUid = ToClient(gun);
            var targetUid = ToClient(target);
            var component = CEntMan.EnsureComponent<TetherGunComponent>(gunUid);
            component.Tethered = targetUid;
            CEntMan.EnsureComponent<TetheredComponent>(targetUid).Tetherer = gunUid;
            Assert.That(CEntMan.HasComponent<ThrownItemComponent>(targetUid), Is.False);

            CEntMan.System<SharedTetherGunSystem>().StopTether(gunUid, component);

            Assert.That(component.Tethered, Is.Null);
            Assert.That(CEntMan.HasComponent<ThrownItemComponent>(targetUid), Is.False,
                "Releasing a tether must not invent client-owned throw state.");
        });
    }

    [Test]
    public async Task ThrowInputUsesServerPhysics()
    {
        var pen = await PlaceInHands("Pen");
        await RunTicks(5);
        TargetCoords = SEntMan.GetNetCoordinates(
            Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(6f, 0f)), MapData.MapUid));

        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(pen);
            var body = CEntMan.GetComponent<PhysicsComponent>(uid);
            var velocity = body.LinearVelocity;
            var throwing = CEntMan.System<ThrowingSystem>();

            Assert.That(throwing.TryThrow(uid, new Vector2(6f, 0f), user: CPlayer), Is.False);
            Assert.That(CEntMan.HasComponent<ThrownItemComponent>(uid), Is.False);
            Assert.That(body.LinearVelocity, Is.EqualTo(velocity));
        });

        await PressKey(ContentKeyFunctions.ThrowItemInHand, coordinates: TargetCoords);
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(pen);
            Assert.That(SEntMan.GetComponent<ThrownItemComponent>(uid).Thrower, Is.EqualTo(SPlayer));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).BodyStatus, Is.EqualTo(BodyStatus.InAir));
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<PhysicsComponent>(ToClient(pen)).Predict, Is.False,
                "A replicated throw must use server motion instead of Trauma's predicted physics.");
        });

        await RunTicks(120);
        AssertExists(pen);
        AssertComp<ThrownItemComponent>(hasComp: false, pen);
    }
    // Arcane-End

    /// <summary>
    /// Check that an egg breaks when thrown at a wall.
    /// </summary>
    [Test]
    [TestOf(typeof(ThrownItemComponent))]
    [TestOf(typeof(DamageOnHighSpeedImpactComponent))]
    public async Task TestThrownEggBreaks()
    {
        // Setup entities
        var egg = await PlaceInHands("FoodEgg");
        // Goobstation start
        TargetCoords =
            SEntMan.GetNetCoordinates(
                Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(5f, 0f)),
                    MapData.MapUid));

        // Goobstation end
        await SpawnTarget("WallSolid");
        await RunTicks(5);
        AssertExists(egg);

        // Currently not a "thrown" item.
        AssertComp<ThrownItemComponent>(hasComp: false, egg);
        Assert.That(Comp<PhysicsComponent>(egg).BodyStatus, Is.Not.EqualTo(BodyStatus.InAir));

        // Throw it.
        await ThrowItem();
        await RunTicks(1);
        AssertExists(egg);
        AssertComp<ThrownItemComponent>(hasComp: true, egg);
        Assert.That(Comp<PhysicsComponent>(egg).BodyStatus, Is.EqualTo(BodyStatus.InAir));

        // Splat
        await RunTicks(30);
        AssertDeleted(egg);
    }

    /// <summary>
    /// Check that an egg thrown into space continues to be an egg.
    /// I.e., verify that the deletions that happen in the other two tests aren't coincidental.
    /// </summary>
    [Test]
    //[TestOf(typeof(Egg))]
    public async Task TestEggIsEgg()
    {
        // Setup entities
        var egg = await PlaceInHands("FoodEgg");
        await RunTicks(5);
        AssertExists(egg);

        // Currently not a "thrown" item.
        AssertComp<ThrownItemComponent>(hasComp: false, egg);
        Assert.That(Comp<PhysicsComponent>(egg).BodyStatus, Is.Not.EqualTo(BodyStatus.InAir));

        // Throw it
        await ThrowItem();
        await RunTicks(5);
        AssertExists(egg);
        AssertComp<ThrownItemComponent>(hasComp: true, egg);
        Assert.That(Comp<PhysicsComponent>(egg).BodyStatus, Is.EqualTo(BodyStatus.InAir));

        // Wait a while
        await RunTicks(60);

        // Egg is egg
        AssertExists(egg);
        AssertPrototype("FoodEgg", egg);
        AssertComp<ThrownItemComponent>(hasComp: false, egg);
        Assert.That(Comp<PhysicsComponent>(egg).BodyStatus, Is.Not.EqualTo(BodyStatus.InAir));
    }

    /// <summary>
    /// Check that a physics can handle deleting a thrown entity. As to why this exists, see
    /// https://github.com/space-wizards/RobustToolbox/pull/4746
    /// </summary>
    [Test]
    [TestOf(typeof(ThrownItemComponent))]
    [TestOf(typeof(PhysicsComponent))]
    public async Task TestDeleteThrownItem()
    {
        // Setup entities
        var pen = await PlaceInHands("Pen");
        var physics = Comp<PhysicsComponent>(pen);
        await RunTicks(5);
        AssertExists(pen);

        // Currently not a "thrown" item.
        AssertComp<ThrownItemComponent>(hasComp: false, pen);
        Assert.That(physics.BodyStatus, Is.Not.EqualTo(BodyStatus.InAir));

        // Throw it
        await ThrowItem();
        await RunTicks(5);
        AssertExists(pen);
        AssertComp<ThrownItemComponent>(hasComp: true, pen);
        Assert.That(physics.BodyStatus, Is.EqualTo(BodyStatus.InAir));
        Assert.That(physics.CanCollide);

        // Attempt to make it sleep mid-air. This happens automatically due to the sleep timer, but we just do it manually.
        await Server.WaitPost(() => Server.System<PhysicsSystem>().SetAwake((ToServer(pen), physics), false));

        // Then try and delete it
        await Delete(pen);
        await RunTicks(5);
        AssertDeleted(pen);
    }
}
