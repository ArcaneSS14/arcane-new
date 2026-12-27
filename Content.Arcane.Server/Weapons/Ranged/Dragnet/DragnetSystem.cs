using System.Numerics;
using Content.Goobstation.Common.DoAfter;
using Content.Shared.Ensnaring;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.Arcane.Server.Weapons.Ranged.Dragnet;

public sealed partial class DragnetSystem : EntitySystem
{
    private const string GroundFixture = "net";
    private const string ReboundFixture = "rebound";
    private const CollisionGroup FloorBlockers = CollisionGroup.MobMask | CollisionGroup.InteractImpassable;

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedEnsnareableSystem _ensnare = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StepTriggerSystem _stepTrigger = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<DragnetProjectileComponent, ProjectileHitEvent>(OnHit);
        SubscribeLocalEvent<DragnetProjectileComponent, TimedDespawnEvent>(OnExpire);
        SubscribeLocalEvent<DragnetProjectileComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<DragnetTrapComponent, EnsnaredEvent>(OnEnsnared);
        SubscribeLocalEvent<DragnetTrapComponent, TimedDespawnEvent>(OnTrapExpire);
        SubscribeLocalEvent<DragnetTrapComponent, PreventCollideEvent>(OnReboundCollision);
        SubscribeLocalEvent<DragnetTrapComponent, StopThrowEvent>(OnReboundStopped);
        SubscribeLocalEvent<ReboundFinishedEvent>(OnReboundFinished);
    }

    private void OnHit(Entity<DragnetProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        Deploy(ent, args.Target);
        QueueDel(ent);
    }

    private void OnExpire(Entity<DragnetProjectileComponent> ent, ref TimedDespawnEvent args)
        => Deploy(ent);

    private void OnTerminating(Entity<DragnetProjectileComponent> ent, ref EntityTerminatingEvent args)
    {
        // A completely blocked hit skips ProjectileHitEvent but spends the projectile.
        // Ordinary deletion (e.g. admin cleanup) is not an impact.
        if (TryComp<ProjectileComponent>(ent, out var projectile) && projectile.ProjectileSpent)
            Deploy(ent);
    }

    private void OnEnsnared(Entity<DragnetTrapComponent> ent, ref EnsnaredEvent args)
    {
        _stepTrigger.SetActive(ent, false);
        if (TryComp<EnsnaringComponent>(ent, out var ensnaring))
            _audio.PlayPvs(ensnaring.EnsnareSound, args.Target);
    }

    private void OnTrapExpire(Entity<DragnetTrapComponent> ent, ref TimedDespawnEvent args)
    {
        // Release before the timed-despawn system detaches the net from its container.
        _ensnare.ForceFree(ent.Owner);
    }

    private void Deploy(Entity<DragnetProjectileComponent> ent, EntityUid? target = null)
    {
        if (ent.Comp.Deployed)
            return;

        ent.Comp.Deployed = true;
        var xform = Transform(ent);
        if (xform.MapUid is not { } map || TerminatingOrDeleted(map) ||
            xform.GridUid is { } grid && TerminatingOrDeleted(grid))
            return;

        var velocity = _physics.GetMapLinearVelocity(ent);

        if (target is { } victim && !TerminatingOrDeleted(victim) && HasComp<EnsnareableComponent>(victim))
        {
            var coords = Transform(victim).Coordinates;
            var clearFloor = TryGetClearFloor(coords, out var center);
            var trap = SpawnAtPosition(ent.Comp.Trap, clearFloor ? center : coords);
            if (TryComp<EnsnaringComponent>(trap, out var ensnaring) && _ensnare.TryEnsnare(victim, trap, ensnaring))
                return;

            if (clearFloor)
                BeginRebound(trap, center, ent.Comp, velocity);
            else
                QueueDel(trap);
            return;
        }

        var impact = _transform.GetMapCoordinates(ent);
        var coordsAtImpact = _transform.ToCoordinates(impact);
        if (TryGetClearFloor(coordsAtImpact, out var floor))
        {
            DeployOnFloor(ent.Comp, floor, velocity);
            return;
        }

        // If a wall occupies the contact tile, use the incoming side rather than
        // creating an inaccessible trap inside that wall.
        if (velocity.LengthSquared() <= 0.0001f)
            return;

        var tileSize = _turf.TryGetTileRef(coordsAtImpact, out var tile) &&
            TryComp<MapGridComponent>(tile.Value.GridUid, out var mapGrid) ? mapGrid.TileSize : 1f;

        // Half-tile steps find the nearest free tile on the incoming ray; the
        // final step covers a full tile diagonal when contact is oblique.
        var step = -velocity.Normalized() * (tileSize / 2f);
        for (var i = 1; i <= 3; i++)
        {
            var behind = _transform.ToCoordinates(impact.Offset(step * i));
            if (!TryGetClearFloor(behind, out floor))
                continue;

            DeployOnFloor(ent.Comp, floor, velocity);
            return;
        }
    }

    private void DeployOnFloor(DragnetProjectileComponent projectile, EntityCoordinates floor, Vector2 velocity)
    {
        var trap = SpawnAtPosition(projectile.Trap, floor);
        BeginRebound(trap, floor, projectile, velocity);
    }

    private void BeginRebound(EntityUid trap, EntityCoordinates floor, DragnetProjectileComponent projectile, Vector2 velocity)
    {
        if (velocity.LengthSquared() <= 0.0001f ||
            projectile.ReboundTiles <= 0f || projectile.ReboundSpeed <= 0f ||
            !TryComp<MapGridComponent>(floor.EntityId, out var grid) ||
            !TryComp<DragnetTrapComponent>(trap, out var component) ||
            _fixtures.GetFixtureOrNull(trap, GroundFixture) is not { } ground)
            return;

        var destination = _transform.ToMapCoordinates(floor).Offset(-velocity.Normalized() * (grid.TileSize * projectile.ReboundTiles));
        if (!TryGetClearFloor(_transform.ToCoordinates(destination), out var target) ||
            target.EntityId != floor.EntityId || target == floor)
            return;

        component.ReboundOrigin = floor;
        component.GroundCollisionLayer = ground.CollisionLayer;
        _stepTrigger.SetActive(trap, false);
        _physics.SetCollisionLayer(trap, GroundFixture, ground, 0);

        // A temporary hard fixture stops the net at walls. The existing soft
        // trigger is disabled, and the native throw avoids adding its own
        // hit fixture because this body now has two fixtures.
        if (!_fixtures.TryCreateFixture(trap, ground.Shape, ReboundFixture, density: 0f,
                collisionMask: (int) FloorBlockers, restitution: 0f))
        {
            FinishRebound((trap, component));
            return;
        }

        _physics.SetBodyType(trap, BodyType.Dynamic);
        if (!_throwing.TryThrow(trap, target, projectile.ReboundSpeed, recoil: false, animated: false, playSound: false, doSpin: false))
            FinishRebound((trap, component));
    }

    private void OnReboundCollision(Entity<DragnetTrapComponent> ent, ref PreventCollideEvent args)
    {
        // Only fixed hard obstacles stop the moving net. It must not push or
        // generate thrown-item hits against mobs or movable objects.
        if (ent.Comp.ReboundOrigin != null &&
            (!args.OtherFixture.Hard || args.OtherBody.BodyType != BodyType.Static))
            args.Cancelled = true;
    }

    private void OnReboundStopped(Entity<DragnetTrapComponent> ent, ref StopThrowEvent args)
    {
        if (ent.Comp.ReboundOrigin != null)
            QueueLocalEvent(new ReboundFinishedEvent(ent.Owner));
    }

    private void OnReboundFinished(ReboundFinishedEvent args)
    {
        // StopThrow removes its component after raising the event.
        // The native event queue runs after system updates, so changing
        // the body to Static here cannot re-enter StopThrow via PhysicsSleep.
        if (TerminatingOrDeleted(args.Trap) || EntityManager.IsQueuedForDeletion(args.Trap) ||
            HasComp<ThrownItemComponent>(args.Trap) ||
            !TryComp<DragnetTrapComponent>(args.Trap, out var component))
            return;

        FinishRebound((args.Trap, component));
    }

    private void FinishRebound(Entity<DragnetTrapComponent> ent)
    {
        if (ent.Comp.ReboundOrigin is not { } origin)
            return;

        ent.Comp.ReboundOrigin = null;
        _physics.SetBodyType(ent, BodyType.Static);
        _fixtures.DestroyFixture(ent, ReboundFixture);

        if (!TryGetClearFloor(Transform(ent).Coordinates, out var floor) || floor.EntityId != origin.EntityId)
        {
            if (TerminatingOrDeleted(origin.EntityId) || !TryGetClearFloor(origin, out floor))
            {
                QueueDel(ent);
                return;
            }
        }

        _transform.SetCoordinates(ent, floor);
        if (_fixtures.GetFixtureOrNull(ent, GroundFixture) is not { } ground)
        {
            QueueDel(ent);
            return;
        }

        // Reactivate before restoring the fixture layer so the native step
        // trigger sees contacts at the actual landing tile.
        _stepTrigger.SetActive(ent, true);
        _physics.SetCollisionLayer(ent, GroundFixture, ground, ent.Comp.GroundCollisionLayer);
    }

    private sealed class ReboundFinishedEvent(EntityUid trap) : EntityEventArgs
    {
        public EntityUid Trap { get; } = trap;
    }

    private bool TryGetClearFloor(EntityCoordinates coords, out EntityCoordinates center)
    {
        center = default;
        if (!_turf.TryGetTileRef(coords, out var tile) ||
            TerminatingOrDeleted(tile.Value.GridUid) || EntityManager.IsQueuedForDeletion(tile.Value.GridUid) ||
            _turf.IsSpace(tile.Value) ||
            _turf.IsTileBlocked(tile.Value, FloorBlockers, minIntersectionArea: 0f))
            return false;

        center = _turf.GetTileCenter(tile.Value);
        return true;
    }
}
