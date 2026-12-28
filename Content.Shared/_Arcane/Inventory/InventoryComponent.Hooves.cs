using Content.Shared.DisplacementMap;

namespace Content.Shared.Inventory;

public sealed partial class InventoryComponent
{
    /// <summary>
    /// Species-specific clothing maps for a complete pair of hoofed legs and feet.
    /// </summary>
    [DataField]
    public Dictionary<string, DisplacementData>? HoofDisplacements;
}
