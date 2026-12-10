using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Selects the reaction catalog for a wall-mounted planner.
/// </summary>
[RegisterComponent]
public sealed partial class NanoChemComponent : Component
{
    [DataField(required: true)]
    public ProtoId<NanoChemCatalogPrototype> Catalog;

    public NanoChemWorkspace Workspace = NanoChemWorkspace.Empty;
    public NanoChemSettings Settings = NanoChemSettings.Standard;
}
