namespace Content.Arcane.Server.CorticalBorer.Objectives;

[RegisterComponent, Access(typeof(CorticalBorerEggsLaidConditionSystem))]
public sealed partial class CorticalBorerEggsLaidConditionComponent : Component
{
    /// <summary>
    ///     Number of eggs the borer must lay to complete the objective.
    /// </summary>
    [DataField(required: true)]
    public int Target;
}
