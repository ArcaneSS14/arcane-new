using Content.Arcane.Shared.Chemistry;

namespace Content.Arcane.Server.Chemistry;

/// <summary>
/// Runtime workspace and settings kept by a physical NanoChem terminal.
/// </summary>
[RegisterComponent]
public sealed partial class NanoChemServerComponent : Component
{
    [Access(typeof(NanoChemSystem))]
    public uint Session;

    internal TimeSpan InputWindowEnds;
    internal byte WorkspaceMessages;
    internal byte SettingsMessages;
    internal bool SettingsLimitNotified;
    internal bool SnapshotSent;
    internal bool SnapshotRequested;
    internal TimeSpan NextSnapshot;
    internal ProtoId<NanoChemCatalogPrototype> PublishedCatalog;
    internal bool PublishedUnlocked;
    internal bool PublishedCanEdit;
    internal NanoChemSettings PublishedSettings;

    public NanoChemWorkspace Workspace { get; internal set; } = NanoChemWorkspace.Empty;
    public NanoChemSettings Settings { get; internal set; } = NanoChemSettings.Standard;
}
