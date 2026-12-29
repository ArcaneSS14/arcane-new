using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage;
using Content.Shared.Hands.Components;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class EmbeddedResistTest : InteractionTest
{
    [Test]
    public async Task AdditionalEmbeddedObjectsReplicateToExistingClient()
    {
        NetEntity first = default;
        NetEntity second = default;

        await Server.WaitAssertion(() => first = Embed());
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<EmbeddedContainerComponent>(CPlayer).EmbeddedObjects,
                Is.EquivalentTo(new[] { ToClient(first) })));

        // The target stays in the same PVS; the second attachment changes an existing component.
        await Server.WaitAssertion(() => second = Embed());
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var embedded = CEntMan.GetComponent<EmbeddedContainerComponent>(CPlayer);
            Assert.That(embedded.EmbeddedObjects, Is.EquivalentTo(new[] { ToClient(first), ToClient(second) }));
            foreach (var projectile in embedded.EmbeddedObjects)
                Assert.That(CEntMan.GetComponent<EmbeddableProjectileComponent>(projectile).RemoveOnResist, Is.True);
        });

        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedProjectileSystem>().TryResistEmbedded(SPlayer), Is.True));
        await RunSeconds(1.1f);
        await RunUntilSynced();

        NetEntity remainingNet = default;
        await Server.WaitAssertion(() =>
        {
            var embedded = SEntMan.GetComponent<EmbeddedContainerComponent>(SPlayer);
            Assert.That(embedded.EmbeddedObjects, Has.Count.EqualTo(1));
            var remaining = embedded.EmbeddedObjects.Single();
            Assert.That(new[] { ToServer(first), ToServer(second) }, Does.Contain(remaining));
            remainingNet = SEntMan.GetNetEntity(remaining);
        });
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<EmbeddedContainerComponent>(CPlayer).EmbeddedObjects,
                Is.EquivalentTo(new[] { ToClient(remainingNet) })));

        NetEntity Embed()
        {
            // A native embeddable without LinkedElectrode must participate in the same opt-in resistance.
            var uid = SEntMan.SpawnAtPosition("SurvivalKnife", SEntMan.GetCoordinates(PlayerCoords));
            var component = SEntMan.GetComponent<EmbeddableProjectileComponent>(uid);
            component.RemoveOnResist = true;
            component.RemovalTime = 1f;
            SEntMan.Dirty(uid, component);
            var hit = new ProjectileHitEvent(new DamageSpecifier(), SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(uid, ref hit);
            Assert.That(component.EmbeddedIntoUid, Is.EqualTo(SPlayer));
            return SEntMan.GetNetEntity(uid);
        }
    }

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
