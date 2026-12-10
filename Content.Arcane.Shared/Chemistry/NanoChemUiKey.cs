namespace Content.Arcane.Shared.Chemistry;

/// <summary>
/// Identifies the wall-mounted NanoChem terminal's bound interface.
/// </summary>
[Serializable, NetSerializable]
public enum NanoChemUiKey : byte
{
    Key,
}

/// <summary>
/// Only an opaque session number is replicated with the BUI to establish readiness.
/// The terminal's workspace and catalog policy are sent directly to the operator.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemUiSession(uint session) : BoundUserInterfaceState
{
    public readonly uint Session = session;
}

/// <summary>
/// Signals that the operator's client has applied the opening state and can receive its private snapshot.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemRequestSnapshotMessage(uint session) : BoundUserInterfaceMessage
{
    public readonly uint Session = session;
}

/// <summary>
/// The catalog policy and workspace snapshot, sent exclusively to the current operator.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemUiState(
    ProtoId<NanoChemCatalogPrototype> catalog,
    bool showRestricted,
    NanoChemWorkspace workspace,
    NanoChemSettings settings,
    bool canEditSettings,
    uint session)
    : BoundUserInterfaceMessage
{
    public readonly ProtoId<NanoChemCatalogPrototype> Catalog = catalog;
    public readonly bool ShowRestricted = showRestricted;
    public readonly NanoChemWorkspace Workspace = workspace;
    public readonly NanoChemSettings Settings = settings;
    public readonly bool CanEditSettings = canEditSettings;
    public readonly uint Session = session;
}
