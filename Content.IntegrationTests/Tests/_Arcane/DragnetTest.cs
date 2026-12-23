using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Weapons.Ranged.Dragnet;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Ensnaring;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Projectiles;
using Content.Shared.StepTrigger.Components;
using Content.Shared.StepTrigger.Systems;
using Content.Trauma.Shared.Projectiles;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DragnetTest : InteractionTest
{
    [Test]
    public async Task NetDeploysOnceAndExpires()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        var missCoords = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(2, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(missCoords), MapData.Grid);

        var blockCoords = missCoords.Offset(new Vector2(1, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(blockCoords), MapData.Grid);

        var wallCoords = blockCoords.Offset(new Vector2(1, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(wallCoords), MapData.Grid);

        EntityUid missed = default;
        EntityUid stepVictim = default;
        HashSet<EntityUid> existing = [];
        await Server.WaitAssertion(() =>
        {
            var projectiles = SEntMan.System<PredictedProjectileSystem>();
            var ensnare = SEntMan.System<SharedEnsnareableSystem>();
            var bolt = SEntMan.SpawnAttachedTo("BulletDragnetSnare", Position(victim));
            var projectile = SEntMan.GetComponent<ProjectileComponent>(bolt);
            var physics = SEntMan.GetComponent<PhysicsComponent>(bolt);
            projectiles.DoHit((bolt, projectile, physics), victim);
            projectiles.DoHit((bolt, projectile, physics), victim);
            Assert.That(ensnare.IsEnsnared(victim), Is.True);
            Assert.That(SEntMan.GetComponent<EnsnareableComponent>(victim).WalkSpeed, Is.EqualTo(0.5f));
            Assert.That(GetNets().Count, Is.EqualTo(1));

            missed = SEntMan.SpawnAttachedTo("BulletDragnetSnare", missCoords);

            // The native full-block path spends and deletes a projectile without a hit event.
            var blocked = SEntMan.SpawnAttachedTo("BulletDragnetSnare", blockCoords);
            SEntMan.GetComponent<ProjectileComponent>(blocked).ProjectileSpent = true;
            SEntMan.DeleteEntity(blocked);
            Assert.That(GetNets().Count, Is.EqualTo(2));

            // Contact inside a blocked tile places the net on the incoming side.
            var wall = SEntMan.SpawnAttachedTo("WallSolid", wallCoords);
            var wallShot = SEntMan.SpawnAttachedTo("BulletDragnetSnare", wallCoords);
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(wallShot, new Vector2(26, 0));
            projectiles.DoHit((wallShot, SEntMan.GetComponent<ProjectileComponent>(wallShot),
                SEntMan.GetComponent<PhysicsComponent>(wallShot)), wall);
            existing = GetNets();
            Assert.That(existing.Count, Is.EqualTo(3));
            var transform = SEntMan.System<SharedTransformSystem>();
            var incoming = transform.ToMapCoordinates(blockCoords).Position;
            Assert.That(existing.Count(uid =>
                Vector2.DistanceSquared(transform.GetMapCoordinates(uid).Position, incoming) < 0.01f), Is.EqualTo(2));
        });

        await RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(missed), Is.True);
            Assert.That(GetNets().Count, Is.EqualTo(4));

            // Exercise the existing step-trigger event with the newly deployed floor net.
            var net = GetNets().Single(uid => !existing.Contains(uid));
            stepVictim = SEntMan.SpawnAttachedTo("MobHuman", missCoords);
            var step = new StepTriggeredOffEvent(net, stepVictim);
            SEntMan.EventBus.RaiseLocalEvent(net, ref step);
            Assert.That(SEntMan.System<SharedEnsnareableSystem>().IsEnsnared(stepVictim), Is.True);
            Assert.That(SEntMan.GetComponent<StepTriggerComponent>(net).Active, Is.False);
        });

        await RunSeconds(10.2f);
        await Server.WaitAssertion(() =>
        {
            var ensnare = SEntMan.System<SharedEnsnareableSystem>();
            Assert.That(ensnare.IsEnsnared(victim), Is.False);
            Assert.That(ensnare.IsEnsnared(stepVictim), Is.False);
            Assert.That(SEntMan.GetComponent<EnsnareableComponent>(victim).WalkSpeed, Is.EqualTo(1f));
            Assert.That(SEntMan.GetComponent<EnsnareableComponent>(stepVictim).WalkSpeed, Is.EqualTo(1f));
            Assert.That(GetNets().Count, Is.Zero);
        });
    }
    private HashSet<EntityUid> GetNets()
    {
        HashSet<EntityUid> nets = [];
        var query = SEntMan.EntityQueryEnumerator<DragnetTrapComponent>();
        while (query.MoveNext(out var uid, out _))
            nets.Add(uid);
        return nets;
    }

}
