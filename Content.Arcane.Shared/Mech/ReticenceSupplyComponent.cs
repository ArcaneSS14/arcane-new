using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Mech;

[RegisterComponent]
public sealed partial class ReticenceSupplyComponent : Component
{
    [DataField]
    public EntProtoId Pod = "ArcaneReticenceSupplyPod";

    [DataField]
    public int TelecrystalCost = 50;

    [DataField]
    public bool Ordered;
}
