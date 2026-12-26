using Content.Arcane.Shared.Weapons.Ranged.Modular;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Predicts the local scope through ordinary action and movement input.
/// The server validates the same inputs and owns the PVS change.
/// </summary>
public sealed partial class RifleScopeSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContentEyeSystem _eye = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnAction(Entity<ArcaneAimComponent> ent, ref ArcaneAimActionEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.Performer, ent))
            return;

        if (TryComp<ArcaneModularGunModesComponent>(ent, out var modular) &&
            (!TryComp<AmmoSelectorComponent>(ent, out var selector) ||
             !modular.TryGetMode(selector, out var mode) || !mode.AllowScope))
            return;

        if (TryComp<ActiveRifleScopeComponent>(args.Performer, out var active))
        {
            if (active.Source != ent.Owner)
                return;

            args.Handled = true;
            Stop(args.Performer);
            return;
        }

        if (ent.Comp.Viewer != null ||
            (TryComp<InputMoverComponent>(args.Performer, out var mover) && mover.HasDirectionalMovement) ||
            !TryComp<WieldableComponent>(ent, out var wieldable) || !wieldable.Wielded)
            return;

        args.Handled = true;
        var scope = AddComp<ActiveRifleScopeComponent>(args.Performer);
        scope.Source = ent.Owner;
        scope.Offset = ent.Comp.Offset;
        Dirty(args.Performer, scope);

        if (_net.IsServer)
        {
            ent.Comp.Viewer = args.Performer;
            scope.PvsIncrease = ent.Comp.PvsIncrease;
            RefreshPvs(args.Performer);
        }
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<ActiveRifleScopeComponent> ent, ref MoveInputEvent args)
    {
        if (args.State)
            Stop(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<ArcaneAimComponent> ent, ref GotUnequippedHandEvent args)
    {
        StopFromRifle(ent.Owner, args.User);
    }

    [SubscribeLocalEvent]
    private void OnUnwielded(Entity<ArcaneAimComponent> ent, ref ItemUnwieldedEvent args)
    {
        StopFromRifle(ent.Owner, args.User);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<ArcaneAimComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Viewer is {} viewer)
            StopFromRifle(ent.Owner, viewer);
    }

    [SubscribeLocalEvent]
    private void OnViewerShutdown(Entity<ActiveRifleScopeComponent> ent, ref ComponentShutdown args)
    {
        if (!_net.IsServer)
            return;

        if (ent.Comp.Source is {} source && TryComp<ArcaneAimComponent>(source, out var scope) && scope.Viewer == ent.Owner)
            scope.Viewer = null;

        // During component shutdown the eye event can still reach this component.
        ent.Comp.PvsIncrease = 0f;
        if (!TerminatingOrDeleted(ent.Owner))
            RefreshPvs(ent.Owner);
    }

    internal void StopForModeChange(EntityUid rifle)
    {
        if (!TryComp<ArcaneAimComponent>(rifle, out var aim))
            return;

        // The authoritative viewer is stored only on the server. On a predicted
        // mode change, the local holder can also have an active scope.
        var viewer = aim.Viewer ?? Transform(rifle).ParentUid;
        if (viewer != EntityUid.Invalid)
            StopFromRifle(rifle, viewer);
    }

    private void StopFromRifle(EntityUid rifle, EntityUid viewer)
    {
        if (TryComp<ActiveRifleScopeComponent>(viewer, out var scope) && scope.Source == rifle)
            Stop(viewer);
    }

    private void Stop(EntityUid viewer)
    {
        // Applying InputMover state can also raise MoveInputEvent; only the real input should predict cancellation.
        if (!_timing.ApplyingState && !TerminatingOrDeleted(viewer))
            RemComp<ActiveRifleScopeComponent>(viewer);
    }

    private void RefreshPvs(EntityUid user)
    {
        if (TryComp<ContentEyeComponent>(user, out var contentEye) && TryComp<EyeComponent>(user, out var eye))
            _eye.UpdatePvsScale(user, contentEye, eye);
    }
}
