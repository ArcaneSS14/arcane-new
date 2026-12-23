using Content.Goobstation.Common.DoAfter;
using Content.Shared.Ensnaring;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.Arcane.Server.Weapons.Ranged.Dragnet;

public sealed partial class DragnetSystem : EntitySystem
{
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
        => _stepTrigger.SetActive(ent, false);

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

        if (target is { } victim && !TerminatingOrDeleted(victim) && HasComp<EnsnareableComponent>(victim))
        {
            var coords = Transform(victim).Coordinates;
            var trap = SpawnAtPosition(ent.Comp.Trap, coords);
            if (TryComp<EnsnaringComponent>(trap, out var ensnaring) && _ensnare.TryEnsnare(victim, trap, ensnaring))
                return;

            if (!HasClearFloor(coords))
                QueueDel(trap);
            return;
        }

        var impact = _transform.GetMapCoordinates(ent);
        var coordsAtImpact = _transform.ToCoordinates(impact);
        if (HasClearFloor(coordsAtImpact))
        {
            SpawnAtPosition(ent.Comp.Trap, coordsAtImpact);
            return;
        }

        // If a wall occupies the contact tile, use the incoming side rather than
        // creating an inaccessible trap inside that wall.
        var velocity = _physics.GetMapLinearVelocity(ent);
        if (velocity.LengthSquared() <= 0.0001f)
            return;

        var behind = _transform.ToCoordinates(impact.Offset(-velocity.Normalized()));
        if (HasClearFloor(behind))
            SpawnAtPosition(ent.Comp.Trap, behind);
    }

    private bool HasClearFloor(EntityCoordinates coords)
        => _turf.TryGetTileRef(coords, out var tile) &&
           !TerminatingOrDeleted(tile.Value.GridUid) &&
           !_turf.IsSpace(tile.Value) &&
           !_turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable | CollisionGroup.InteractImpassable);
}
