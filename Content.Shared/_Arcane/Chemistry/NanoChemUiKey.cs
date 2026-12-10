using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Identifies the wall-mounted chemical calculator's interface.
/// </summary>
[Serializable, NetSerializable]
public enum NanoChemUiKey : byte
{
    Key,
}

/// <summary>
/// Server-selected catalog policy and the snapshot of one operator session.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemUiState(
    ProtoId<NanoChemCatalogPrototype> catalog,
    bool showRestricted,
    NanoChemWorkspace workspace,
    NanoChemSettings settings,
    bool canEditSettings,
    uint session)
    : BoundUserInterfaceState
{
    public readonly ProtoId<NanoChemCatalogPrototype> Catalog = catalog;
    public readonly bool ShowRestricted = showRestricted;
    public readonly NanoChemWorkspace Workspace = workspace;
    public readonly NanoChemSettings Settings = settings;
    public readonly bool CanEditSettings = canEditSettings;
    public readonly uint Session = session;
}
