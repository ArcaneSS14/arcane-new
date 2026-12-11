using System.Linq;

namespace Content.Arcane.Shared.Surgery;

public abstract partial class SharedSurgeryToolSystem
{
    private void AddToolPlanLink(EntityUid surgeon, EntityUid? part)
    {
        if (_net.IsServer && part is { } target && !TerminatingOrDeleted(target))
            EnsureComp<SurgeryToolPlanTargetComponent>(target).ToolPlanSurgeons.Add(surgeon);
    }

    private void RemoveToolPlanLink(EntityUid surgeon, EntityUid? part)
    {
        if (!_net.IsServer || part is not { } target || TerminatingOrDeleted(target)
            || !TryComp<SurgeryToolPlanTargetComponent>(target, out var links))
            return;

        links.ToolPlanSurgeons.Remove(surgeon);
        if (links.ToolPlanSurgeons.Count == 0)
            RemComp<SurgeryToolPlanTargetComponent>(target);
    }

    [SubscribeLocalEvent]
    private void OnToolPlanStartup(Entity<SurgeryPlanComponent> ent, ref ComponentStartup args)
    {
        if (_net.IsClient)
            return;

        if (ent.Comp.Part is { } part && TerminatingOrDeleted(part))
            SetPlan(ent, null, null);
        else
            AddToolPlanLink(ent, ent.Comp.Part);
    }

    [SubscribeLocalEvent]
    private void OnToolPlanShutdown(Entity<SurgeryPlanComponent> ent, ref ComponentShutdown args)
        => RemoveToolPlanLink(ent, ent.Comp.Part);

    [SubscribeLocalEvent]
    private void OnToolPlanTargetTerminating(Entity<SurgeryToolPlanTargetComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_net.IsClient)
            return;

        foreach (var surgeon in ent.Comp.ToolPlanSurgeons.ToArray())
        {
            if (!TerminatingOrDeleted(surgeon) && TryComp<SurgeryPlanComponent>(surgeon, out var plan)
                && plan.Part == ent.Owner)
                SetPlan(surgeon, null, null);
        }
    }
}
