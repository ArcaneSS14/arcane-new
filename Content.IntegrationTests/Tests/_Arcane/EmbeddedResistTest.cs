using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage;
using Content.Shared.Hands.Components;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class EmbeddedResistTest : InteractionTest
{
    [Test]
    public async Task ResistRequiresFreeHandAndDoesNotRestart()
    {
        EntityUid projectile = default;
        EntityUid secondItem = default;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var projectiles = Server.System<SharedProjectileSystem>();
            projectile = SEntMan.SpawnAtPosition("SurvivalKnife", coords);
            var hit = new ProjectileHitEvent(new DamageSpecifier(), SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(projectile, ref hit);

            var embedded = SEntMan.GetComponent<EmbeddableProjectileComponent>(projectile);
            Assert.That(embedded.EmbeddedIntoUid, Is.EqualTo(SPlayer));
            Assert.That(projectiles.TryResistEmbedded(SPlayer), Is.False);

            embedded.RemoveOnResist = true;
            embedded.RemovalTime = 1f;
            SEntMan.Dirty(projectile, embedded);
            HandSys.AddHand((SPlayer, Hands), "hand_left", HandLocation.Left);

            var firstItem = SEntMan.SpawnAtPosition("Multitool", coords);
            secondItem = SEntMan.SpawnAtPosition("Multitool", coords);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, firstItem), Is.True);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, secondItem), Is.True);
            Assert.That(projectiles.TryResistEmbedded(SPlayer), Is.False);
        });

        await RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(projectile).EmbeddedIntoUid,
                Is.EqualTo(SPlayer));
            Assert.That(HandSys.TryDrop(SPlayer, secondItem, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SharedProjectileSystem>().TryResistEmbedded(SPlayer), Is.True);
        });

        await RunSeconds(0.25f);

        await Server.WaitAssertion(() =>
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, secondItem), Is.True));

        await RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(projectile).EmbeddedIntoUid,
                Is.EqualTo(SPlayer));
            Assert.That(HandSys.TryDrop(SPlayer, secondItem, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SharedProjectileSystem>().TryResistEmbedded(SPlayer), Is.True);
        });

        await RunSeconds(0.6f);

        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedProjectileSystem>().TryResistEmbedded(SPlayer), Is.False));

        await RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(projectile).EmbeddedIntoUid, Is.Null);
            Assert.That(HandSys.EnumerateHeld(SPlayer), Does.Not.Contain(projectile));
        });
    }
}
