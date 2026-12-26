// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Medical.Shared.Surgery.Steps;
using Content.Shared.ActionBlocker;
using Content.Shared.Body;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Surgery;

public sealed partial class DentalImplantSystem : EntitySystem
{
    public const string ContainerId = "dental_implants";

    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private StomachSystem _stomach = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    [SubscribeLocalEvent]
    private void OnPartAttached(Entity<DentalImplantHolderComponent> ent, ref OrganGotInsertedEvent args)
    {
        if (!_net.IsServer)
            return;

        foreach (var pill in GetPills(ent))
        {
            if (TryComp<DentalImplantComponent>(pill, out var implant) && implant.Action is { } action)
                _actions.GrantContainedAction(args.Target.Owner, pill, action);
        }
    }

    [SubscribeLocalEvent]
    private void OnPartDetached(Entity<DentalImplantHolderComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (!_net.IsServer)
            return;

        foreach (var pill in GetPills(ent))
        {
            _actions.RemoveProvidedActions(args.Target, pill);
        }
    }

    [SubscribeLocalEvent]
    private void OnStep(Entity<SurgeryDentalImplantStepComponent> ent, ref SurgeryStepEvent args)
    {
        if (!_net.IsServer)
            return;

        if (ent.Comp.Remove)
        {
            if (GetPill(args.Part) is not { } pill)
                return;

            _actions.RemoveProvidedActions(args.Body, pill);
            if (TryComp<DentalImplantComponent>(pill, out var removed))
                QueueDel(removed.Action);
            RemComp<DentalImplantComponent>(pill);
            _hands.PickupOrDrop(args.User, pill);
            return;
        }

        // A few pills per patient, unlike tgstation's one per tooth.
        if (GetPills(args.Part).Count >= ent.Comp.MaxPills
            || _hands.GetActiveItem(args.User) is not { } held
            || !HasComp<PillComponent>(held))
            return;

        var container = _container.EnsureContainer<Container>(args.Part, ContainerId);
        if (!_container.Insert(held, container))
            return;

        EnsureComp<DentalImplantHolderComponent>(args.Part);
        var implant = EnsureComp<DentalImplantComponent>(held);
        implant.Action = _actions.AddAction(args.Body, ent.Comp.Action, held);
        if (implant.Action is { } action)
            _metaData.SetEntityName(action, Loc.GetString("dental-implant-action-name", ("pill", held)));
    }

    [SubscribeLocalEvent]
    private void OnCanPerform(Entity<SurgeryDentalImplantStepComponent> ent, ref SurgeryCanPerformStepEvent args)
    {
        if (args.IsInvalid || ent.Comp.Remove || HasComp<PillComponent>(args.Tool))
            return;

        args.Invalid = StepInvalidReason.MissingTool;
        args.Popup = Loc.GetString("dental-implant-requires-pill");
    }

    [SubscribeLocalEvent]
    private void OnCompleteCheck(Entity<SurgeryDentalImplantStepComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        var count = GetPills(args.Part).Count;
        if (ent.Comp.Remove ? count > 0 : count < ent.Comp.MaxPills)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnValid(Entity<SurgeryDentalImplantConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (GetPill(args.Part) == null)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnActivate(Entity<DentalImplantComponent> ent, ref ActivateDentalPillActionEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !IsInMouth(ent, user) || !CanBite(user))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dental-implant-grind-self"), user, user);
        _popup.PopupEntity(
            Loc.GetString("dental-implant-grind-others", ("user", user)),
            user,
            Filter.PvsExcept(user, entityManager: EntityManager),
            true);

        if (!_mobState.IsCritical(user))
        {
            Burst(ent, user);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.CriticalDelay, new DentalPillDoAfterEvent(), ent, user, ent)
        {
            BreakOnMove = false,
            RequireCanInteract = false,
        });
    }

    [SubscribeLocalEvent]
    private void OnDoAfter(Entity<DentalImplantComponent> ent, ref DentalPillDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !IsInMouth(ent, args.User) || !CanBite(args.User))
            return;

        args.Handled = true;
        Burst(ent, args.User);
    }

    private void Burst(EntityUid pill, EntityUid user)
    {
        if (!_net.IsServer)
            return;

        if (!TryComp<EdibleComponent>(pill, out var edible)
            || !_solution.TryGetSolution(pill, edible.Solution, out var soln, out var solution))
            return;

        if (!_body.TryGetOrgansWithComponent<StomachComponent>(user, out var stomachs))
            return;

        foreach (var stomach in stomachs)
        {
            if (!_stomach.TryTransferSolution(stomach.AsNullable(), solution))
                continue;

            _solution.RemoveAllSolution(soln.Value);
            _popup.PopupEntity(Loc.GetString("dental-implant-burst", ("pill", pill)), user, user);
            _adminLog.Add(LogType.Ingestion, LogImpact.Medium, $"{ToPrettyString(user):user} burst a dental implant {ToPrettyString(pill):pill}");
            _actions.RemoveProvidedActions(user, pill);
            QueueDel(pill);
            return;
        }
    }

    private bool CanBite(EntityUid user)
    {
        return (_mobState.IsAlive(user) || _mobState.IsSoftCrit(user))
            && !HasComp<SleepingComponent>(user)
            && !_status.HasEffectComp<ForcedSleepingStatusEffectComponent>(user)
            && (_mobState.IsSoftCrit(user) || _blocker.CanConsciouslyPerformAction(user));
    }

    // The head can be cut off with the pill still in it.
    private bool IsInMouth(EntityUid pill, EntityUid user)
    {
        return _container.TryGetContainingContainer(pill, out var container)
            && container.ID == ContainerId
            && HasComp<BodyPartComponent>(container.Owner)
            && TryComp<OrganComponent>(container.Owner, out var part)
            && part.Body == user;
    }

    private EntityUid? GetPill(EntityUid part)
    {
        var pills = GetPills(part);
        return pills.Count > 0 ? pills[^1] : null;
    }

    private IReadOnlyList<EntityUid> GetPills(EntityUid part)
    {
        return _container.TryGetContainer(part, ContainerId, out var container)
            ? container.ContainedEntities
            : [];
    }
}

public sealed partial class ActivateDentalPillActionEvent : InstantActionEvent { }

[Serializable, NetSerializable]
public sealed partial class DentalPillDoAfterEvent : SimpleDoAfterEvent { }
