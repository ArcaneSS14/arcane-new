using Content.Medical.Common.Body;
using Content.Shared.Actions;
using Content.Shared.Body;
using Content.Shared.Cuffs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Toggleable;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Augments;

public sealed partial class AntiDropSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<AntiDropComponent, OrganEnabledEvent>(OnOrganEnabled);
        SubscribeLocalEvent<AntiDropComponent, OrganDisabledEvent>(OnOrganDisabled);
        SubscribeLocalEvent<AntiDropComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<AntiDropComponent, ToggleActionEvent>(OnToggle);
        SubscribeLocalEvent<AntiDropUserComponent, OrganRemovedFromEvent>(OnOrganRemovedFromBody);
        SubscribeLocalEvent<AntiDropUserComponent, BeforeTargetHandcuffedEvent>(OnBeforeHandcuffed);
        SubscribeLocalEvent<AntiDropUserComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<AntiDropHeldItemComponent, ContainerGettingRemovedAttemptEvent>(OnRemoveAttempt);
        SubscribeLocalEvent<AntiDropHeldItemComponent, EntGotRemovedFromContainerMessage>(OnRemovedFromContainer);
    }

    private void OnOrganEnabled(Entity<AntiDropComponent> ent, ref OrganEnabledEvent args)
        => SetBodyEnabled(ent, args.Body, true);

    private void OnOrganDisabled(Entity<AntiDropComponent> ent, ref OrganDisabledEvent args)
        => SetBodyEnabled(ent, args.Body, false);

    private void OnShutdown(Entity<AntiDropComponent> ent, ref ComponentShutdown args)
    {
        if (_timing.ApplyingState)
            return;

        if (_body.GetBody(ent) is { } body && !TerminatingOrDeleted(body))
            SetBodyEnabled(ent, body, false);
    }

    private void SetBodyEnabled(Entity<AntiDropComponent> ent, EntityUid body, bool enabled)
    {
        if (_timing.ApplyingState)
            return;

        if (enabled)
        {
            EnsureComp<AntiDropUserComponent>(body);
            _actions.AddAction(body, ref ent.Comp.Action, ent.Comp.ToggleAction, ent);
            Dirty(ent);
        }
        else
        {
            Release(ent, body);
            _actions.RemoveAction(ent.Comp.Action);
            ent.Comp.Action = null;
            Dirty(ent);

            var hasOther = false;
            foreach (var organ in _body.GetOrgans<AntiDropComponent>(body))
            {
                if (organ.Owner != ent.Owner && !TerminatingOrDeleted(organ.Owner) && HasComp<EnabledOrganComponent>(organ.Owner))
                {
                    hasOther = true;
                    break;
                }
            }

            if (!hasOther)
                RemComp<AntiDropUserComponent>(body);
        }
    }

    private void OnToggle(Entity<AntiDropComponent> ent, ref ToggleActionEvent args)
    {
        if (args.Handled || !HasComp<EnabledOrganComponent>(ent) || _body.GetBody(ent) != args.Performer)
            return;

        args.Handled = true;
        if (ent.Comp.Active)
        {
            Release(ent, args.Performer);
            _popup.PopupEntity(Loc.GetString("anti-drop-relaxed"), args.Performer, args.Performer);
            return;
        }

        foreach (var item in _hands.EnumerateHeld(args.Performer))
        {
            if (HasComp<VirtualItemComponent>(item) || HasComp<UnremoveableComponent>(item))
                continue;

            var held = EnsureComp<AntiDropHeldItemComponent>(item);
            held.Implant = ent;
            Dirty(item, held);
            ent.Comp.Active = true;
        }

        _actions.SetToggled(ent.Comp.Action, ent.Comp.Active);
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Active ? "anti-drop-tightened" : "anti-drop-empty"),
            args.Performer,
            args.Performer);
    }

    private void OnOrganRemovedFromBody(Entity<AntiDropUserComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (_timing.ApplyingState || LifeStage(ent) >= EntityLifeStage.Terminating)
            return;

        if (!TryComp<HandOrganComponent>(args.Organ.Owner, out var handOrgan))
            return;

        if (!_hands.TryGetHeldItem(ent.Owner, handOrgan.HandID, out var held) ||
            !TryComp<AntiDropHeldItemComponent>(held, out var antiDrop))
            return;

        var implantUid = antiDrop.Implant;
        RemComp<AntiDropHeldItemComponent>(held.Value);
        RefreshActiveState(ent.Owner, implantUid, excluding: held.Value);
    }

    private void OnBeforeHandcuffed(Entity<AntiDropUserComponent> ent, ref BeforeTargetHandcuffedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        ReleaseAll(ent.Owner);
    }

    private void OnMobStateChanged(Entity<AntiDropUserComponent> ent, ref MobStateChangedEvent args)
    {
        if (_timing.ApplyingState || args.NewMobState != MobState.Dead)
            return;

        ReleaseAll(ent.Owner);
    }

    private void ReleaseAll(EntityUid body)
    {
        foreach (var organ in _body.GetOrgans<AntiDropComponent>(body))
        {
            if (organ.Comp.Active)
                Release(organ, body);
        }
    }

    private void Release(Entity<AntiDropComponent> ent, EntityUid body)
    {
        foreach (var item in _hands.EnumerateHeld(body))
        {
            if (TryComp<AntiDropHeldItemComponent>(item, out var held) && held.Implant == ent.Owner)
                RemComp<AntiDropHeldItemComponent>(item);
        }

        ent.Comp.Active = false;
        _actions.SetToggled(ent.Comp.Action, false);
        Dirty(ent);
    }

    private void OnRemoveAttempt(Entity<AntiDropHeldItemComponent> ent, ref ContainerGettingRemovedAttemptEvent args)
    {
        if (!_timing.ApplyingState
            && TryComp<AntiDropComponent>(ent.Comp.Implant, out var implant) && implant.Active
            && HasComp<EnabledOrganComponent>(ent.Comp.Implant)
            && _body.GetBody(ent.Comp.Implant) == args.Container.Owner && _hands.IsHolding(args.Container.Owner, ent.Owner))
            args.Cancel();
    }

    private void OnRemovedFromContainer(Entity<AntiDropHeldItemComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (_timing.ApplyingState)
            return;

        var implantUid = ent.Comp.Implant;
        RemComp<AntiDropHeldItemComponent>(ent);
        RefreshActiveState(args.Container.Owner, implantUid, excluding: ent.Owner);
    }

    private void RefreshActiveState(EntityUid body, EntityUid implantUid, EntityUid? excluding = null)
    {
        if (!TryComp<AntiDropComponent>(implantUid, out var implant))
            return;

        foreach (var item in _hands.EnumerateHeld(body))
        {
            if (item != excluding && TryComp<AntiDropHeldItemComponent>(item, out var held)
                && held.Implant == implantUid)
                return;
        }

        implant.Active = false;
        _actions.SetToggled(implant.Action, false);
        Dirty(implantUid, implant);
    }
}
