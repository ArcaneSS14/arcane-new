using Content.Goobstation.Common.Weapons;
using Content.Shared.Actions;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Trauma.Common.Heretic;
using Content.Trauma.Common.MartialArts;
using Robust.Shared.Player;

namespace Content.Arcane.Shared.GuardShepherd;

public sealed partial class GuardShepherdGrabSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PacificationSystem _pacification = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PullingSystem _pulling = default!;

    [SubscribeLocalEvent]
    private void OnBeforeSpawnVirtualItems(Entity<GuardShepherdGrabComponent> ent, ref BeforeSpawnPullingVirtualItemsEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnArmGrab(Entity<GuardShepherdGrabComponent> ent, ref ArmGuardShepherdGrabEvent args)
    {
        if (args.Handled || ent.Comp.ArmedAction != null || !_mobState.IsAlive(ent))
            return;

        ent.Comp.ArmedAction = args.Action.Owner;
        Dirty(ent);
        _actions.SetToggled((args.Action.Owner, args.Action.Comp), true);
        _popup.PopupPredicted(Loc.GetString("guard-shepherd-grab-ready"), ent.Owner, ent.Owner);
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnLightAttack(Entity<GuardShepherdGrabComponent> ent, ref LightAttackSpecialInteractionEvent args)
    {
        if (args.Cancel || ent.Comp.ArmedAction == null || args.User != ent.Owner || args.Target is not { } target)
            return;

        ClearArmedGrab(ent);

        if (!TryComp<MeleeWeaponComponent>(ent, out var melee))
            return;

        var nextAttack = melee.NextAttack;
        if (TryHardGrab(ent, target, args.Range))
        {
            args.Cancel = true;
            return;
        }

        // A rejected grab may have started the attack cooldown. Let this click bite instead.
        if (melee.NextAttack != nextAttack)
        {
            melee.NextAttack = nextAttack;
            DirtyField(ent, melee, nameof(MeleeWeaponComponent.NextAttack));
        }
    }

    private bool TryHardGrab(EntityUid shepherd, EntityUid target, float range)
    {
        if (!TryComp<PullerComponent>(shepherd, out var puller)
            || (puller.Pulling is { } heldTarget && heldTarget != target)
            || !TryComp<PullableComponent>(target, out var pullable)
            || !pullable.CanBeGrabbed
            || !HasComp<MobStateComponent>(target)
            || _pacification.IsPacified(shepherd)
            || (pullable.Puller is { } currentPuller && currentPuller != shepherd)
            || (pullable.Puller == shepherd && pullable.GrabStage >= GrabStage.Hard)
            || _pulling.IsPulled(shepherd)
            || !_interaction.InRangeUnobstructed(shepherd, target, range, overlapCheck: false))
            return false;

        if (puller.Pulling == target)
            return _pulling.TryUpgradeToHardGrab((shepherd, puller), (target, pullable));

        if (!_pulling.TryStartPull(shepherd, target, puller, pullable, grabStageOverride: GrabStage.Hard, force: true))
            return false;

        if (pullable.GrabStage == GrabStage.Hard)
            return true;

        // Trauma can start a pull even when the target rejects the grab itself.
        _pulling.TryStopPull(target, pullable, shepherd, ignoreGrab: true);
        return false;
    }

    [SubscribeLocalEvent]
    private void OnPlayerDetached(Entity<GuardShepherdGrabComponent> ent, ref PlayerDetachedEvent args)
    {
        ClearArmedGrab(ent);
    }

    private void ClearArmedGrab(Entity<GuardShepherdGrabComponent> ent)
    {
        if (ent.Comp.ArmedAction is not { } action)
            return;

        ent.Comp.ArmedAction = null;
        Dirty(ent);
        _actions.SetToggled(action, false);
    }
}

public sealed partial class ArmGuardShepherdGrabEvent : InstantActionEvent;
