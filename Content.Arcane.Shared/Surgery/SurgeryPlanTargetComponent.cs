namespace Content.Arcane.Shared.Surgery;

/// <summary>
/// Reverse links used to invalidate surgical plans when a patient or part disappears.
/// </summary>
[RegisterComponent]
public sealed partial class SurgeryToolPlanTargetComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> ToolPlanSurgeons = new();
}

/// <summary>
/// Surgeons whose chart selection references this patient or part.
/// </summary>
[RegisterComponent]
public sealed partial class SurgeryChartPlanTargetComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> ChartPlanSurgeons = new();
}
