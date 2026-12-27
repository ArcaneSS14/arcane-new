using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Weapons.Ranged.Dragnet;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Ensnaring;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Item;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.StepTrigger.Components;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Throwing;
using Content.Trauma.Shared.Projectiles;
using Robust.Shared.Audio.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DragnetTest : InteractionTest
{
    [Test]
    public async Task NetsExpireOnlyBeforeCapture()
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
        EntityUid directNet = default;
        EntityUid stepNet = default;
        HashSet<EntityUid> existing = [];
        HashSet<EntityUid> directSounds = [];
        await Server.WaitAssertion(() =>
        {
            var before = GetSnapSounds();
            var projectiles = SEntMan.System<PredictedProjectileSystem>();
            var ensnare = SEntMan.System<SharedEnsnareableSystem>();
            var bolt = SEntMan.SpawnAttachedTo("BulletDragnetSnare", Position(victim));
            var projectile = SEntMan.GetComponent<ProjectileComponent>(bolt);
            var physics = SEntMan.GetComponent<PhysicsComponent>(bolt);
            projectiles.DoHit((bolt, projectile, physics), victim);
            projectiles.DoHit((bolt, projectile, physics), victim);
            Assert.That(ensnare.IsEnsnared(victim), Is.True);
            Assert.That(SEntMan.GetComponent<EnsnareableComponent>(victim).WalkSpeed, Is.EqualTo(0.5f));
            directNet = GetNets().Single();
            directSounds = GetSnapSounds();
            Assert.That(directSounds.Except(before).Count(), Is.EqualTo(1),
                "A repeated direct hit must announce a capture only once.");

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
            Assert.That(GetSnapSounds().Except(directSounds), Is.Empty,
                "A wall or blocked hit must not announce a capture.");
        });

        await RunSeconds(7.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(missed), Is.True);
            Assert.That(GetNets().Count, Is.EqualTo(4));

            Assert.That(GetSnapSounds().Except(directSounds), Is.Empty,
                "Deploying a net without catching anyone must be silent.");

            // Exercise the existing step-trigger event with the newly deployed floor net.
            stepNet = GetNets().Single(uid => !existing.Contains(uid));
            stepVictim = SEntMan.SpawnAttachedTo("MobHuman", missCoords);
            var before = GetSnapSounds();
            var step = new StepTriggeredOffEvent(stepNet, stepVictim);
            SEntMan.EventBus.RaiseLocalEvent(stepNet, ref step);
            SEntMan.EventBus.RaiseLocalEvent(stepNet, ref step);
            Assert.That(SEntMan.System<SharedEnsnareableSystem>().IsEnsnared(stepVictim), Is.True);
            Assert.That(SEntMan.GetComponent<StepTriggerComponent>(stepNet).Active, Is.False);
            Assert.That(GetSnapSounds().Except(before).Count(), Is.EqualTo(1),
                "Stepping on a net must announce one successful capture.");
        });

        // The empty nets expire, but the late-caught victim and direct hit must remain ensnared.
        await RunSeconds(3.2f);
        var releaseSeconds = 0f;
        await Server.WaitAssertion(() =>
        {
            var ensnare = SEntMan.System<SharedEnsnareableSystem>();
            Assert.That(GetNets().SetEquals([directNet, stepNet]), Is.True);
            Assert.That(ensnare.IsEnsnared(victim), Is.True);
            Assert.That(ensnare.IsEnsnared(stepVictim), Is.True);

            var direct = SEntMan.GetComponent<EnsnaringComponent>(directNet);
            var stepped = SEntMan.GetComponent<EnsnaringComponent>(stepNet);
            ensnare.TryFree(victim, SPlayer, directNet, direct);
            ensnare.TryFree(stepVictim, stepVictim, stepNet, stepped);
            releaseSeconds = Math.Max(direct.FreeTime, stepped.BreakoutTime);
        });

        await RunSeconds(releaseSeconds + 0.2f);
        await Server.WaitAssertion(() =>
        {
            var ensnare = SEntMan.System<SharedEnsnareableSystem>();
            Assert.That(ensnare.IsEnsnared(victim), Is.False);
            Assert.That(ensnare.IsEnsnared(stepVictim), Is.False);
            Assert.That(SEntMan.GetComponent<EnsnareableComponent>(victim).WalkSpeed, Is.EqualTo(1f));
            Assert.That(SEntMan.GetComponent<EnsnareableComponent>(stepVictim).WalkSpeed, Is.EqualTo(1f));
            Assert.That(GetNets().Count, Is.Zero);

            // Instant force-free effects bypass the normal breakout do-after.
            var net = SEntMan.SpawnAttachedTo("DragnetSnare", blockCoords);
            Assert.That(ensnare.TryEnsnare(stepVictim, net, SEntMan.GetComponent<EnsnaringComponent>(net)), Is.True);
            ensnare.ForceFree(net);
            Assert.That(ensnare.IsEnsnared(stepVictim), Is.False);
        });

        await RunTicks(1);
        await Server.WaitAssertion(() => Assert.That(GetNets(), Is.Empty));
    }

    [Test]
    public async Task MissDeploysOnNearbyTileCenter()
    {
        var playerPosition = SEntMan.GetCoordinates(PlayerCoords);
        var start = playerPosition.Offset(new Vector2(1, 0.2f));
        for (var x = 0; x <= 11; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(start.Offset(new Vector2(x, 0))), MapData.Grid);

        EntityUid bolt = default;
        await Server.WaitAssertion(() =>
        {
            var gun = SEntMan.SpawnAttachedTo("WeaponEnergyDragnet", playerPosition);
            var speed = SEntMan.GetComponent<GunComponent>(gun).ProjectileSpeedModified;
            bolt = SEntMan.SpawnAttachedTo("BulletDragnetSnare", start);
            SGun.ShootProjectile(bolt, Vector2.UnitX, Vector2.Zero, gun, SPlayer, speed);
        });

        await RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(bolt), Is.True);
            var net = GetNets().Single();
            var transform = SEntMan.System<SharedTransformSystem>();
            var turf = SEntMan.System<TurfSystem>();
            var landing = transform.GetMapCoordinates(net).Position;
            var origin = transform.ToMapCoordinates(start).Position;
            // The seven-tile projectile flight is followed by a one-tile rebound.
            // Tick rounding and the final tile center permit a neighboring tile.
            Assert.That(landing.X - origin.X, Is.InRange(5f, 7f));
            var tile = turf.GetTileRef(transform.ToCoordinates(transform.GetMapCoordinates(net)));
            Assert.That(tile.HasValue, Is.True);
            var center = transform.ToMapCoordinates(turf.GetTileCenter(tile!.Value)).Position;
            Assert.That(Vector2.DistanceSquared(landing, center), Is.LessThan(0.0001f));
        });
    }

    [Test]
    public async Task FloorNetReboundsBeforeArming()
    {
        await AddAtmosphere();
        var playerPosition = SEntMan.GetCoordinates(PlayerCoords);
        var impact = playerPosition.Offset(new Vector2(4, 0));
        for (var x = 1; x <= 4; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(playerPosition.Offset(new Vector2(x, 0))), MapData.Grid);

        EntityUid net = default;
        EntityUid victim = default;
        Vector2 start = default;
        FixedPoint2 originalDamage = default;
        HashSet<EntityUid> before = [];
        await Server.WaitAssertion(() =>
        {
            before = GetSnapSounds();
            var turf = SEntMan.System<TurfSystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            var physics = SEntMan.System<SharedPhysicsSystem>();
            var tile = turf.GetTileRef(impact);
            Assert.That(tile.HasValue, Is.True);
            var center = turf.GetTileCenter(tile!.Value);
            var landingTile = turf.GetTileRef(center.Offset(new Vector2(-1, 0)));
            Assert.That(landingTile.HasValue, Is.True);
            Assert.That(landingTile!.Value.GridUid, Is.EqualTo(tile.Value.GridUid));
            start = transform.ToMapCoordinates(center).Position;

            victim = SEntMan.SpawnAttachedTo("MobHuman", center.Offset(new Vector2(-0.5f, 0)));
            originalDamage = SEntMan.System<DamageableSystem>().GetTotalDamage((victim, SEntMan.GetComponent<DamageableComponent>(victim)));
            var bolt = SEntMan.SpawnAttachedTo("BulletDragnetSnare", center);
            physics.SetLinearVelocity(bolt, new Vector2(26, 0));
            var expire = new TimedDespawnEvent();
            SEntMan.EventBus.RaiseLocalEvent(bolt, ref expire);
            SEntMan.QueueDeleteEntity(bolt);

            net = GetNets().Single();
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(net).BodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(net), Is.True);
            Assert.That(SEntMan.GetComponent<StepTriggerComponent>(net).Active, Is.False);
            Assert.That(physics.GetMapLinearVelocity(net).X, Is.LessThan(0f));
            Assert.That(Vector2.DistanceSquared(transform.GetMapCoordinates(net).Position, start), Is.LessThan(0.0001f));
            Assert.That(SEntMan.System<FixtureSystem>().GetFixtureCount(net), Is.EqualTo(2));
            Assert.That(GetSnapSounds().Except(before), Is.Empty);
        });

        await RunSeconds(0.1f);
        await Server.WaitAssertion(() =>
        {
            var position = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(net).Position;
            Assert.That(start.X - position.X, Is.InRange(0.05f, 0.95f));
            Assert.That(SEntMan.GetComponent<StepTriggerComponent>(net).Active, Is.False);
            Assert.That(SEntMan.System<SharedEnsnareableSystem>().IsEnsnared(victim), Is.False);
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage((victim, SEntMan.GetComponent<DamageableComponent>(victim))), Is.EqualTo(originalDamage));
            Assert.That(GetSnapSounds().Except(before), Is.Empty,
                "Rebounding past a character must not announce a capture.");
        });

        await RunSeconds(0.4f);
        await Server.WaitAssertion(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            var physics = SEntMan.System<SharedPhysicsSystem>();
            var position = transform.GetMapCoordinates(net).Position;
            Assert.That(position.X, Is.EqualTo(start.X - 1f).Within(0.01f));
            Assert.That(position.Y, Is.EqualTo(start.Y).Within(0.01f));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(net).BodyType, Is.EqualTo(BodyType.Static));
            Assert.That(physics.GetMapLinearVelocity(net).LengthSquared(), Is.LessThan(0.0001f));
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(net), Is.False);
            Assert.That(SEntMan.GetComponent<StepTriggerComponent>(net).Active, Is.True);
            Assert.That(SEntMan.System<FixtureSystem>().GetFixtureCount(net), Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<ItemComponent>(net), Is.False);
            Assert.That(GetNets().Count, Is.EqualTo(1));
            Assert.That(GetSnapSounds().Except(before), Is.Empty,
                "Landing and arming the net must not announce a capture.");
        });
    }

    [Test]
    public async Task AngledWallImpactDeploysOnIncomingSide()
    {
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        for (var x = 1; x <= 5; x++)
        for (var y = 0; y <= 4; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, y))), MapData.Grid);

        var start = origin.Offset(new Vector2(2, 0));
        var wallPosition = origin.Offset(new Vector2(4, 2));
        EntityUid bolt = default;
        await Server.WaitAssertion(() =>
        {
            var turf = SEntMan.System<TurfSystem>();
            var tile = turf.GetTileRef(wallPosition);
            Assert.That(tile.HasValue, Is.True);
            SEntMan.SpawnAttachedTo("WallSolid", turf.GetTileCenter(tile!.Value));
            var gun = SEntMan.SpawnAttachedTo("WeaponEnergyDragnet", origin);
            var speed = SEntMan.GetComponent<GunComponent>(gun).ProjectileSpeedModified;
            bolt = SEntMan.SpawnAttachedTo("BulletDragnetSnare", start);
            SGun.ShootProjectile(bolt, Vector2.Normalize(new Vector2(1, 1)), Vector2.Zero, gun, SPlayer, speed);
        });

        await RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(bolt), Is.True);
            var net = GetNets().Single();
            var turf = SEntMan.System<TurfSystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            var landing = transform.GetMapCoordinates(net).Position;
            var wall = transform.ToMapCoordinates(wallPosition).Position;
            var tile = turf.GetTileRef(transform.ToCoordinates(transform.GetMapCoordinates(net)));
            Assert.That(tile.HasValue, Is.True);
            Assert.That(turf.IsTileBlocked(tile!.Value, CollisionGroup.MobMask | CollisionGroup.InteractImpassable, minIntersectionArea: 0f), Is.False);
            Assert.That(landing.X + landing.Y, Is.LessThan(wall.X + wall.Y));
            Assert.That(SEntMan.HasComponent<ItemComponent>(net), Is.False);
        });
    }

    private HashSet<EntityUid> GetSnapSounds()
    {
        HashSet<EntityUid> sounds = [];
        var query = SEntMan.EntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out var uid, out var audio))
        {
            if (audio.FileName == "/Audio/Effects/snap.ogg")
                sounds.Add(uid);
        }

        return sounds;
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
