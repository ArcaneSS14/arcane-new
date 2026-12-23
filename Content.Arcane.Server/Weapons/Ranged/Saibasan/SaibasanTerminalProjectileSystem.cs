using Content.Shared.Body;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.Arcane.Server.Weapons.Ranged.Saibasan;

public sealed partial class SaibasanTerminalProjectileSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SaibasanTerminalProjectileComponent, ProjectileHitEvent>(OnHit);
        SubscribeLocalEvent<SaibasanTerminalProjectileComponent, TimedDespawnEvent>(OnExpire);
        SubscribeLocalEvent<SaibasanTerminalProjectileComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnHit(Entity<SaibasanTerminalProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        ResolvePayload(ent, args.Target);
        QueueDel(ent);
    }

    private void OnExpire(Entity<SaibasanTerminalProjectileComponent> ent, ref TimedDespawnEvent args)
        => ResolvePayload(ent);

    private void OnTerminating(Entity<SaibasanTerminalProjectileComponent> ent, ref EntityTerminatingEvent args)
    {
        // A completely blocked hit skips ProjectileHitEvent but spends the projectile.
        // Cleanup of a still-flying projectile must not activate its payload.
        if (TryComp<ProjectileComponent>(ent, out var projectile) && projectile.ProjectileSpent)
            ResolvePayload(ent);
    }

    private void ResolvePayload(Entity<SaibasanTerminalProjectileComponent> ent, EntityUid? target = null)
    {
        if (ent.Comp.Resolved)
            return;

        ent.Comp.Resolved = true;
        var xform = Transform(ent);
        if (xform.MapUid is not { } map || TerminatingOrDeleted(map) ||
            xform.GridUid is { } grid && TerminatingOrDeleted(grid))
            return;

        if (ent.Comp.TargetHitKey is { } hitKey &&
            target is { } victim && !TerminatingOrDeleted(victim) &&
            HasComp<BodyComponent>(victim) && HasComp<MobStateComponent>(victim))
        {
            _trigger.Trigger(ent, victim, hitKey, predicted: false);
            return;
        }

        // A valid map position can be in space; both plasma effects expire through native TimedDespawn.
        var position = GetPayloadPosition(ent);
        var payload = SpawnAtPosition(ent.Comp.Payload, position);
        if (ent.Comp.PayloadTriggerKey is { } payloadKey)
            _trigger.Trigger(payload, key: payloadKey, predicted: false);
    }

    private EntityCoordinates GetPayloadPosition(EntityUid projectile)
    {
        var impact = _transform.GetMapCoordinates(projectile);
        var position = _transform.ToCoordinates(impact);
        if (!_turf.TryGetTileRef(position, out var tile) ||
            !_turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable | CollisionGroup.InteractImpassable))
            return position;

        // Put a flare or radial plasma burst in front of the impacted obstruction instead of inside it.
        var velocity = _physics.GetMapLinearVelocity(projectile);
        if (velocity.LengthSquared() <= 0.0001f)
            return position;

        var behind = _transform.ToCoordinates(impact.Offset(-velocity.Normalized()));
        if (!_turf.TryGetTileRef(behind, out var behindTile) ||
            !_turf.IsTileBlocked(behindTile.Value, CollisionGroup.Impassable | CollisionGroup.InteractImpassable))
            return behind;

        return position;
    }
}
