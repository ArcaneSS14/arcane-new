using Content.Arcane.Shared.Surgery;
using Content.Medical.Common.Body;
using Content.Medical.Common.CCVar;
using Content.Medical.Common.Targeting;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Medical.Shared.Targeting;
using Content.Shared.ActionBlocker;
using Content.Shared.Body;
using Content.Shared.Interaction;
using Robust.Shared.Configuration;

namespace Content.Arcane.Server.Surgery;

/// <summary>
/// Validates the chart selection and synchronizes it with the targeting HUD.
/// The shared tool system executes the selected steps.
/// </summary>
public sealed partial class ArcaneSurgeryWorldSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTargetingSystem _targeting = default!;
    [Dependency] private SharedSurgeryToolSystem _tools = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SurgerySystem _surgery = default!;

    public override void Initialize()
    {
        Subs.BuiEvents<SurgeryTargetComponent>(SurgeryUIKey.Key, subs =>
        {
            subs.Event<ArcaneSurgeryPlanBuiMsg>(OnPlan);
            subs.Event<ArcaneSurgeryClearPlanBuiMsg>(OnPlanClearRequested);
            subs.Event<BoundUIClosedEvent>(OnClosed);
        });
    }

    private void OnPlan(Entity<SurgeryTargetComponent> patient, ref ArcaneSurgeryPlanBuiMsg message)
    {
        var surgeon = message.Actor;
        if (TerminatingOrDeleted(surgeon) || TerminatingOrDeleted(patient))
            return;

        if (message.Part == NetEntity.Invalid && message.Surgery == null && message.Step == null)
        {
            ClearPlan(patient, surgeon);
            return;
        }

        if (!CanUseChart(patient, surgeon))
            return;

        if (!TryGetEntity(message.Part, out var part) || part is not { } selected ||
            !TryComp(selected, out BodyPartComponent? bodyPart) || _body.GetBody(selected) != patient.Owner)
            return;

        var operation = message.Surgery;
        TargetBodyPart? target;
        if (operation is { } id)
        {
            if (!IsAvailable(patient, selected, surgeon, id, out var procedure) ||
                (message.Step != null && GetStep(patient, selected, surgeon, procedure, message.Step, requireUnordered: true) == null))
                return;
            target = GetTarget(bodyPart, procedure);
        }
        else
        {
            if (message.Step != null)
                return;
            target = ToTarget(bodyPart.PartType, bodyPart.Symmetry);
        }

        if (TerminatingOrDeleted(surgeon) || TerminatingOrDeleted(patient) || TerminatingOrDeleted(selected))
            return;

        if (target is { } hudPart)
            _targeting.SetTarget(surgeon, hudPart);

        var plan = EnsureComp<ArcaneSurgeryPlanComponent>(surgeon);
        if (plan.Patient == patient.Owner && plan.Part == selected && plan.Surgery == operation && plan.Step == message.Step)
            return;

        // A tool click may have cached the previous chart selection in the legacy plan.
        // A new confirmed chart intent must not fall through to that old selection.
        _tools.SetPlan(surgeon, null, null);
        RemoveChartPlanLinks(surgeon, plan);
        plan.Patient = patient.Owner;
        plan.Part = selected;
        plan.Surgery = operation;
        plan.Step = message.Step;
        AddChartPlanLinks(surgeon, plan);
        Dirty(surgeon, plan);
    }

    private void OnClosed(Entity<SurgeryTargetComponent> patient, ref BoundUIClosedEvent args)
        => ClearPlan(patient, args.Actor);

    private void OnPlanClearRequested(Entity<SurgeryTargetComponent> patient, ref ArcaneSurgeryClearPlanBuiMsg message)
    {
        var surgeon = message.Actor;
        if (!TryComp(surgeon, out ArcaneSurgeryPlanComponent? plan) || plan.Patient != patient.Owner ||
            GetNetEntity(plan.Part) != message.Part || plan.Surgery != message.Surgery || plan.Step != message.Step)
            return;

        if (message.Target is { } target)
        {
            if (TryComp(surgeon, out TargetingComponent? targeting) && targeting.Target == target)
                ClearPlan(patient, surgeon);
            return;
        }

        if (plan.Part is not { } part || plan.Surgery is not { } operation)
            return;

        // A selected step can be complete while its operation still belongs in the chart.
        if (_body.GetBody(part) == patient.Owner && IsAvailable(patient, part, surgeon, operation, out var procedure) &&
            (Comp<SurgeryComponent>(procedure).Priority <= 0 || _surgery.GetNextStep(patient, part, procedure, surgeon) != null))
            return;

        ClearPlan(patient, surgeon, operation);
    }

    private void ClearPlan(EntityUid patient, EntityUid surgeon, EntProtoId? expectedToolOperation = null)
    {
        if (TryComp(surgeon, out ArcaneSurgeryPlanComponent? plan) && plan.Patient == patient)
        {
            if (TryComp(surgeon, out SurgeryPlanComponent? toolPlan) && toolPlan.Part == plan.Part &&
                (expectedToolOperation == null || toolPlan.Surgery == expectedToolOperation))
                _tools.SetPlan(surgeon, null, null);
            RemComp<ArcaneSurgeryPlanComponent>(surgeon);
        }
    }

    private (EntProtoId Procedure, EntProtoId Step)? GetStep(EntityUid patient, EntityUid part, EntityUid surgeon,
        EntityUid operation, EntProtoId? selectedStep = null, bool requireUnordered = false)
    {
        if (_surgery.GetNextStep(patient, part, operation, surgeon) is not { } next ||
            Prototype(next.Surgery.Owner) is not { } owner)
            return null;

        // Negative indices encode "ignore prerequisites" in Medical's existing step query.
        if (next.Step >= 0)
            return requireUnordered ? null : (new EntProtoId(owner.ID), next.Surgery.Comp.Steps[next.Step]);

        if (next.Surgery.Owner != operation || selectedStep is not { } chosen ||
            !next.Surgery.Comp.Steps.Contains(chosen) || _surgery.IsStepComplete(patient, part, chosen, next.Surgery))
            return null;

        return (new EntProtoId(owner.ID), chosen);
    }

    private bool CanUseChart(EntityUid patient, EntityUid surgeon)
        => _ui.IsUiOpen(patient, SurgeryUIKey.Key, surgeon) &&
            (surgeon != patient || _configuration.GetCVar(SurgeryCVars.CanOperateOnSelf)) &&
            _actionBlocker.CanInteract(surgeon, patient) &&
            _interaction.InRangeUnobstructed(surgeon, patient);

    private bool IsAvailable(EntityUid patient, EntityUid part, EntityUid surgeon, EntProtoId id, out EntityUid procedure)
    {
        procedure = default;
        if (_surgery.GetSingleton(id) is not { } operation || !HasComp<SurgeryComponent>(operation))
            return false;

        var check = new SurgeryValidEvent(patient, part, surgeon);
        RaiseLocalEvent(operation, ref check);
        procedure = operation;
        return !check.Cancelled;
    }

    private TargetBodyPart? GetTarget(BodyPartComponent bodyPart, EntityUid procedure)
        => TryComp(procedure, out SurgeryPartRemovedConditionComponent? missing)
            ? missing.Category.Id switch
            {
                "Torso" => TargetBodyPart.Chest,
                "Head" => TargetBodyPart.Head,
                "Tail" => TargetBodyPart.Tail,
                "Wings" => TargetBodyPart.Wings,
                "ArmLeft" => TargetBodyPart.LeftArm,
                "ArmRight" => TargetBodyPart.RightArm,
                "HandLeft" => TargetBodyPart.LeftHand,
                "HandRight" => TargetBodyPart.RightHand,
                "LegLeft" => TargetBodyPart.LeftLeg,
                "LegRight" => TargetBodyPart.RightLeg,
                "FootLeft" => TargetBodyPart.LeftFoot,
                "FootRight" => TargetBodyPart.RightFoot,
                _ => null,
            }
            : ToTarget(bodyPart.PartType, bodyPart.Symmetry);

    private static TargetBodyPart? ToTarget(BodyPartType type, BodyPartSymmetry side) => (type, side) switch
    {
        (BodyPartType.Head, _) => TargetBodyPart.Head,
        (BodyPartType.Torso, _) => TargetBodyPart.Chest,
        (BodyPartType.Tail, _) => TargetBodyPart.Tail,
        (BodyPartType.Wings, _) => TargetBodyPart.Wings,
        (BodyPartType.Arm, BodyPartSymmetry.Left) => TargetBodyPart.LeftArm,
        (BodyPartType.Arm, BodyPartSymmetry.Right) => TargetBodyPart.RightArm,
        (BodyPartType.Hand, BodyPartSymmetry.Left) => TargetBodyPart.LeftHand,
        (BodyPartType.Hand, BodyPartSymmetry.Right) => TargetBodyPart.RightHand,
        (BodyPartType.Leg, BodyPartSymmetry.Left) => TargetBodyPart.LeftLeg,
        (BodyPartType.Leg, BodyPartSymmetry.Right) => TargetBodyPart.RightLeg,
        (BodyPartType.Foot, BodyPartSymmetry.Left) => TargetBodyPart.LeftFoot,
        (BodyPartType.Foot, BodyPartSymmetry.Right) => TargetBodyPart.RightFoot,
        _ => null,
    };
}
