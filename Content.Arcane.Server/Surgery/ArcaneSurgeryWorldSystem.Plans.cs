using System.Linq;
using Content.Arcane.Shared.Surgery;

namespace Content.Arcane.Server.Surgery;

public sealed partial class ArcaneSurgeryWorldSystem
{
    private void AddChartPlanLinks(EntityUid surgeon, ArcaneSurgeryPlanComponent plan)
    {
        if (TerminatingOrDeleted(surgeon) || plan.Deleted)
            return;

        if (plan.Patient is { } patient && !TerminatingOrDeleted(patient))
            EnsureComp<SurgeryChartPlanTargetComponent>(patient).ChartPlanSurgeons.Add(surgeon);
        if (plan.Part is { } part && !TerminatingOrDeleted(part))
            EnsureComp<SurgeryChartPlanTargetComponent>(part).ChartPlanSurgeons.Add(surgeon);
    }

    private void RemoveChartPlanLinks(EntityUid surgeon, ArcaneSurgeryPlanComponent plan)
    {
        RemoveChartPlanLink(surgeon, plan.Patient);
        RemoveChartPlanLink(surgeon, plan.Part);
    }

    private void RemoveChartPlanLink(EntityUid surgeon, EntityUid? target)
    {
        if (target is not { } uid || TerminatingOrDeleted(uid)
            || !TryComp<SurgeryChartPlanTargetComponent>(uid, out var links))
            return;

        links.ChartPlanSurgeons.Remove(surgeon);
        if (links.ChartPlanSurgeons.Count == 0)
            RemComp<SurgeryChartPlanTargetComponent>(uid);
    }

    [SubscribeLocalEvent]
    private void OnChartPlanShutdown(Entity<ArcaneSurgeryPlanComponent> ent, ref ComponentShutdown args)
        => RemoveChartPlanLinks(ent, ent.Comp);

    [SubscribeLocalEvent]
    private void OnChartPlanTargetTerminating(Entity<SurgeryChartPlanTargetComponent> ent, ref EntityTerminatingEvent args)
    {
        foreach (var surgeon in ent.Comp.ChartPlanSurgeons.ToArray())
        {
            if (TerminatingOrDeleted(surgeon) || !TryComp<ArcaneSurgeryPlanComponent>(surgeon, out var plan)
                || plan.Patient != ent.Owner && plan.Part != ent.Owner)
                continue;

            if (plan.Patient is { } patient)
                ClearPlan(patient, surgeon);
            else
                RemComp<ArcaneSurgeryPlanComponent>(surgeon);
        }
    }
}
