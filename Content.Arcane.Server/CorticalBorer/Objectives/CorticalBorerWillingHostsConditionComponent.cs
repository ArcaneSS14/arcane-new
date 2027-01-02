namespace Content.Arcane.Server.CorticalBorer.Objectives;

[RegisterComponent, Access(typeof(CorticalBorerWillingHostsConditionSystem))]
public sealed partial class CorticalBorerWillingHostsConditionComponent : Component
{
    /// <summary>
    ///     Number of distinct willing hosts required to complete the objective.
    /// </summary>
    [DataField(required: true)]
    public int Target;
}
