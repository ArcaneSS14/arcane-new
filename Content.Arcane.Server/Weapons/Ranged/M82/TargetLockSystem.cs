using Content.Arcane.Shared.Weapons.Ranged.M82;
using Content.Shared.Actions.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Shared.Wizard.Projectiles;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Arcane.Server.Weapons.Ranged.M82;

/// <summary>
/// Redirects one volley to a selected living game entity. The projectiles do not track it after launch.
/// </summary>
public sealed partial class TargetLockSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnSelect(Entity<TargetLockComponent> ent, ref ArcaneTargetLockSelectEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.Performer, ent) ||
            !TryComp<TargetActionComponent>(args.Action.Owner, out var action))
            return;

        args.Handled = true;
        Clear(ent.Comp);
        if (TerminatingOrDeleted(args.Target) || !_mobs.IsAlive(args.Target))
        {
            _popup.PopupEntity(Loc.GetString("arcane-target-lock-none"), ent.Owner, args.Performer);
            return;
        }

        if (!_transform.GetMapCoordinates(args.Performer).InRange(_transform.GetMapCoordinates(args.Target), action.Range))
        {
            _popup.PopupEntity(Loc.GetString("arcane-target-lock-out-of-range"), ent.Owner, args.Performer);
            return;
        }

        ent.Comp.Target = args.Target;
        ent.Comp.SelectedBy = args.Performer;
        ent.Comp.Range = action.Range;
        _popup.PopupEntity(Loc.GetString("arcane-target-lock-enabled", ("target", Name(args.Target))), ent.Owner, args.Performer);
    }

    [SubscribeLocalEvent]
    private void OnShot(Entity<TargetLockComponent> ent, ref AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0 || ent.Comp.Target is not {} target || ent.Comp.SelectedBy is not {} user)
            return;

        var range = ent.Comp.Range;
        Clear(ent.Comp);
        if (TerminatingOrDeleted(user) || !_hands.IsHolding(user, ent))
            return;

        if (TerminatingOrDeleted(target) || !_mobs.IsAlive(target))
        {
            _popup.PopupEntity(Loc.GetString("arcane-target-lock-lost"), ent.Owner, user);
            return;
        }

        var targetCoords = _transform.GetMapCoordinates(target);
        if (!_transform.GetMapCoordinates(user).InRange(targetCoords, range))
        {
            _popup.PopupEntity(Loc.GetString("arcane-target-lock-lost"), ent.Owner, user);
            return;
        }

        foreach (var projectile in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(projectile, out var shot) || shot.Shooter != user ||
                HasComp<HomingProjectileComponent>(projectile) || !TryComp<PhysicsComponent>(projectile, out var physics))
                continue;

            var origin = _transform.GetMapCoordinates(projectile);
            if (origin.MapId != targetCoords.MapId)
                continue;

            var delta = targetCoords.Position - origin.Position;
            var velocity = _physics.GetMapLinearVelocity(projectile, physics);
            if (delta.LengthSquared() <= 0.0001f || velocity.LengthSquared() <= 0.0001f)
                continue;

            var direction = Vector2.Normalize(delta);
            _physics.SetLinearVelocity(projectile, physics.LinearVelocity + direction * velocity.Length() - velocity, body: physics);
            _transform.SetWorldRotation(projectile, direction.ToWorldAngle() + shot.Angle);
            shot.TargetCoordinates = targetCoords.Position;
        }
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<TargetLockComponent> ent, ref GotUnequippedHandEvent args)
    {
        Clear(ent.Comp);
    }

    private static void Clear(TargetLockComponent comp)
    {
        comp.SelectedBy = null;
        comp.Target = null;
    }
}
