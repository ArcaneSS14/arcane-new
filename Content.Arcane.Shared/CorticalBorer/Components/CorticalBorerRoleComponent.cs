namespace Content.Arcane.Shared.CorticalBorer.Components;

[RegisterComponent]
public sealed partial class CorticalBorerRoleComponent : Component
{
    // Historical objective progress belongs to the participating mind, not its current body.
    [DataField]
    public HashSet<EntityUid> WillingHosts = new();

    [DataField]
    public int EggsLaid;
}
