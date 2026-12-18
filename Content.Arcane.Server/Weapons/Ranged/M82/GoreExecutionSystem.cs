// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Weapons.Ranged.M82;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Wounds;
using Content.Shared.Actions;
using Content.Shared.Administration.Managers;
using Content.Shared.Body;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Weapons.Ranged.M82;

/// <summary>
/// Guards the event-only execution on the server both when armed and when fired.
/// Uses the destination's normal body and severed-organ lifecycle.
/// </summary>
public sealed partial class GoreExecutionSystem : EntitySystem
{
    [Dependency] private ISharedAdminManager _admins = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private BodyPartSystem _parts = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    [SubscribeLocalEvent]
    private void OnToggle(Entity<GoreExecutionComponent> ent, ref ArcaneGoreExecutionActionEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.Performer, ent))
            return;

        args.Handled = true;
        if (!_admins.IsAdmin(args.Performer))
        {
            _popup.PopupEntity(Loc.GetString("arcane-gore-execution-no-access"), ent.Owner, args.Performer);
            return;
        }

        if (ent.Comp.ArmedBy != null)
        {
            Disarm(ent, args.Performer);
            return;
        }

        ent.Comp.ArmedBy = args.Performer;
        ent.Comp.Action = args.Action.Owner;
        _actions.SetToggled(args.Action.Owner, true);
        _popup.PopupEntity(Loc.GetString("arcane-gore-execution-on"), ent.Owner, args.Performer);
    }

    [SubscribeLocalEvent]
    private void OnShot(Entity<GoreExecutionComponent> ent, ref AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0 || ent.Comp.ArmedBy is not {} user)
            return;

        if (!TerminatingOrDeleted(user) && _admins.IsAdmin(user) && _hands.IsHolding(user, ent))
        {
            foreach (var projectile in args.FiredProjectiles)
            {
                if (TryComp<ProjectileComponent>(projectile, out var shot) && shot.Shooter == user)
                    EnsureComp<GoreExecutionBulletComponent>(projectile);
            }
        }

        Disarm(ent, TerminatingOrDeleted(user) ? null : user);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<GoreExecutionComponent> ent, ref GotUnequippedHandEvent args)
    {
        Disarm(ent);
    }

    private void Disarm(Entity<GoreExecutionComponent> ent, EntityUid? user = null)
    {
        if (ent.Comp.ArmedBy == null)
            return;

        ent.Comp.ArmedBy = null;
        if (ent.Comp.Action is {} action && !TerminatingOrDeleted(action))
            _actions.SetToggled(action, false);
        ent.Comp.Action = null;

        if (user is {} viewer)
            _popup.PopupEntity(Loc.GetString("arcane-gore-execution-off"), ent.Owner, viewer);
    }

    [SubscribeLocalEvent]
    private void OnHit(Entity<GoreExecutionBulletComponent> ent, ref ProjectileHitEvent args)
    {
        if (!_mobs.IsAlive(args.Target) || !HasComp<HumanoidProfileComponent>(args.Target) ||
            _body.GetOrgan(args.Target, WoundSystem.HeadCategory) is not {} head ||
            _parts.GetParentPart(head) == null)
            return;

        if (HasComp<WoundableComponent>(head))
        {
            if (!_body.TryDecapitate(args.Target, args.Shooter))
                return;
        }
        else if (!_body.RemoveOrgan(args.Target, head))
            return;

        // Trauma moves attached organs into the severed head; preserve them before removing the head itself.
        if (_parts.GetSeveredOrgansContainer(head) is {} contents)
            _containers.EmptyContainer(contents, force: true, destination: Transform(args.Target).Coordinates);

        QueueDel(head);
        _mobs.ChangeMobState(args.Target, MobState.Dead);
    }
}
