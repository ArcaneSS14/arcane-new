namespace Content.Arcane.Shared.CorticalBorer.Components;

[RegisterComponent]
public sealed partial class CorticalBorerRoleComponent : Component
{
    /// <summary>
    ///     Hosts that have agreed to symbiosis, tracked on the participating mind for objective progress.
    /// </summary>
    [DataField]
    public HashSet<EntityUid> WillingHosts = new();

    /// <summary>
    ///     Number of eggs laid by this participating mind for objective progress.
    /// </summary>
    [DataField]
    public int EggsLaid;
}
