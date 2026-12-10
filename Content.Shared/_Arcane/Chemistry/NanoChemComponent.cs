using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Owns the catalog and session state of one physical NanoChem terminal.
/// </summary>
[RegisterComponent]
public sealed partial class NanoChemComponent : Component
{
    /// <summary>
    /// Catalog policy used to build the lists of allowed reagents and reactions for this terminal.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<NanoChemCatalogPrototype> Catalog;

    public NanoChemWorkspace Workspace = NanoChemWorkspace.Empty;
    public NanoChemSettings Settings = NanoChemSettings.Standard;
}
