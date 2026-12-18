// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Weapons.Ranged.M82;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;

namespace Content.Arcane.Server.Weapons.Ranged.M82;

/// <summary>
/// Manages the event rifle's scope lifetime; movement, unwielding, dropping or deleting it ends observation.
/// </summary>
public sealed partial class RifleScopeSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContentEyeSystem _eye = default!;

    [SubscribeLocalEvent]
    private void OnAction(Entity<ArcaneAimComponent> ent, ref ArcaneAimActionEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.Performer, ent))
            return;

        if (ent.Comp.Viewer == args.Performer)
        {
            args.Handled = true;
            Stop(ent);
            return;
        }

        if (ent.Comp.Viewer != null || HasComp<ActiveRifleScopeComponent>(args.Performer) ||
            (TryComp<InputMoverComponent>(args.Performer, out var mover) && mover.HasDirectionalMovement) ||
            !TryComp<WieldableComponent>(ent, out var wieldable) || !wieldable.Wielded)
            return;

        args.Handled = true;
        var scope = EnsureComp<ActiveRifleScopeComponent>(args.Performer);
        ent.Comp.Viewer = args.Performer;
        scope.Source = ent;
        scope.Offset = ent.Comp.Offset;
        scope.PvsIncrease = ent.Comp.PvsIncrease;
        Dirty(args.Performer, scope);
        RefreshView(args.Performer);
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<ActiveRifleScopeComponent> ent, ref MoveInputEvent args)
    {
        if (args.State && ent.Comp.Source is {} source && TryComp<ArcaneAimComponent>(source, out var scope))
            Stop((source, scope));
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<ArcaneAimComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.Viewer == args.User)
            Stop(ent);
    }

    [SubscribeLocalEvent]
    private void OnUnwielded(Entity<ArcaneAimComponent> ent, ref ItemUnwieldedEvent args)
    {
        Stop(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<ArcaneAimComponent> ent, ref ComponentShutdown args)
    {
        Stop(ent);
    }

    [SubscribeLocalEvent]
    private void OnViewerShutdown(Entity<ActiveRifleScopeComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Source is {} source && TryComp<ArcaneAimComponent>(source, out var scope) && scope.Viewer == ent.Owner)
            scope.Viewer = null;

        // During component shutdown the eye event can still reach this component.
        ent.Comp.PvsIncrease = 0f;
        if (!TerminatingOrDeleted(ent.Owner))
            RefreshView(ent.Owner);
    }

    private void Stop(Entity<ArcaneAimComponent> ent)
    {
        if (ent.Comp.Viewer is not {} viewer)
            return;

        ent.Comp.Viewer = null;
        if (TerminatingOrDeleted(viewer) || !TryComp<ActiveRifleScopeComponent>(viewer, out var scope) || scope.Source != ent.Owner)
            return;

        RemComp<ActiveRifleScopeComponent>(viewer);
    }

    private void RefreshView(EntityUid user)
    {
        if (TryComp<ContentEyeComponent>(user, out var contentEye) && TryComp<EyeComponent>(user, out var eye))
            _eye.UpdatePvsScale(user, contentEye, eye);
    }
}
