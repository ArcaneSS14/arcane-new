using System.Numerics;
using Content.Arcane.Shared.MartialArts;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Atmos.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Reflect;
using Content.Trauma.Shared.Projectiles;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class SaibasanTerminalProjectileTest : InteractionTest
{
    [Test]
    public async Task LauncherResolvesOnlyAtTerminalEvents()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        var wallPosition = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(3, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(wallPosition), MapData.Grid);

        EntityUid rangedOut = default;
        await Server.WaitAssertion(() =>
        {
            var projectiles = SEntMan.System<PredictedProjectileSystem>();

            // The real dodge path must leave the projectile flying, without creating shards.
            var window = SEntMan.EnsureComponent<CapoeiraParryWindowComponent>(victim);
            window.Attempts.Add(new CapoeiraParryAttempt
            {
                End = Server.Timing.CurTime + TimeSpan.FromSeconds(5),
                Chance = 1,
                Sequence = ++window.AttemptSequence,
            });
            var dodge = SEntMan.SpawnAtPosition("HyeseongLauncherBolt", Position(victim));
            projectiles.DoHit(dodge, victim);
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(dodge).ProjectileSpent, Is.False);
            Assert.That(CountShards(), Is.Zero);
            SEntMan.DeleteEntity(dodge);
            Assert.That(CountShards(), Is.Zero);

            var wall = SEntMan.SpawnAtPosition("WallShuttle", wallPosition);
            var reflect = SEntMan.GetComponent<ReflectComponent>(wall);
            reflect.ReflectProb = 1;
            var reflected = SEntMan.SpawnAtPosition("HyeseongLauncherBolt", wallPosition);
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(reflected, new Vector2(12, 0));
            projectiles.DoHit(reflected, wall);
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(reflected).ProjectileSpent, Is.False);
            Assert.That(CountShards(), Is.Zero);
            SEntMan.DeleteEntity(reflected);

            // A confirmed hit creates a native radial payload once, even on a duplicate expiry event.
            reflect.ReflectProb = 0;
            var projectile = SEntMan.SpawnAtPosition("HyeseongLauncherBolt", wallPosition);
            projectiles.DoHit(projectile, wall);
            var expiry = new TimedDespawnEvent();
            SEntMan.EventBus.RaiseLocalEvent(projectile, ref expiry);
            Assert.That(CountShards(), Is.EqualTo(16));

            // A valid map position in space requires no artificial floor tile.
            var space = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(10, 10));
            rangedOut = SEntMan.SpawnAtPosition("HyeseongLauncherBolt", space);
        });

        await RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(rangedOut), Is.True);
            Assert.That(CountShards(), Is.EqualTo(16));
        });

        await RunSeconds(0.3f);
        await Server.WaitAssertion(() => Assert.That(CountShards(), Is.Zero));
    }

    private int CountShards() => CountPrototype("HyeseongPlasmaShard");

    [Test]
    public async Task FlareResolvesOnlyAtTerminalEvents()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        var wallPosition = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(3, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(wallPosition), MapData.Grid);

        EntityUid rangedOut = default;
        await Server.WaitAssertion(() =>
        {
            var projectiles = SEntMan.System<PredictedProjectileSystem>();
            var victimFire = SEntMan.GetComponent<FlammableComponent>(victim);
            var initialFireStacks = victimFire.FireStacks;

            // The real dodge path must leave the projectile flying, without creating a flare or fire.
            var window = SEntMan.EnsureComponent<CapoeiraParryWindowComponent>(victim);
            window.Attempts.Add(new CapoeiraParryAttempt
            {
                End = Server.Timing.CurTime + TimeSpan.FromSeconds(5),
                Chance = 1,
                Sequence = ++window.AttemptSequence,
            });
            var dodge = SEntMan.SpawnAtPosition("HoshiFlareBolt", Position(victim));
            projectiles.DoHit(dodge, victim);
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(dodge).ProjectileSpent, Is.False);
            Assert.That(CountPrototype("HoshiFlareLight"), Is.Zero);
            Assert.That(victimFire.FireStacks, Is.EqualTo(initialFireStacks));
            SEntMan.DeleteEntity(dodge);
            Assert.That(CountPrototype("HoshiFlareLight"), Is.Zero);

            // A confirmed living hit lights the victim, not the floor.
            var flare = SEntMan.SpawnAtPosition("HoshiFlareBolt", Position(victim));
            projectiles.DoHit(flare, victim);
            Assert.That(victimFire.FireStacks, Is.EqualTo(initialFireStacks + 2));
            Assert.That(victimFire.OnFire, Is.True);
            Assert.That(CountPrototype("HoshiFlareLight"), Is.Zero);

            var wall = SEntMan.SpawnAtPosition("WallShuttle", wallPosition);
            var reflect = SEntMan.GetComponent<ReflectComponent>(wall);
            reflect.ReflectProb = 1;
            var reflected = SEntMan.SpawnAtPosition("HoshiFlareBolt", wallPosition);
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(reflected, new Vector2(12, 0));
            projectiles.DoHit(reflected, wall);
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(reflected).ProjectileSpent, Is.False);
            Assert.That(CountPrototype("HoshiFlareLight"), Is.Zero);
            SEntMan.DeleteEntity(reflected);

            // A real unreflected wall hit deploys one light; a duplicate expiry cannot add another.
            reflect.ReflectProb = 0;
            var wallFlare = SEntMan.SpawnAtPosition("HoshiFlareBolt", wallPosition);
            projectiles.DoHit(wallFlare, wall);
            var expiry = new TimedDespawnEvent();
            SEntMan.EventBus.RaiseLocalEvent(wallFlare, ref expiry);
            Assert.That(CountPrototype("HoshiFlareLight"), Is.EqualTo(1));

            // A flare in valid map space must expire normally, without requiring an artificial tile.
            var space = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(10, 10));
            rangedOut = SEntMan.SpawnAtPosition("HoshiFlareBolt", space);
        });

        await RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(rangedOut), Is.True);
            Assert.That(CountPrototype("HoshiFlareLight"), Is.EqualTo(2));
        });
    }

    private int CountPrototype(string id)
    {
        var count = 0;
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var _, out var meta))
        {
            if (meta.EntityPrototype?.ID == id)
                count++;
        }

        return count;
    }
}
