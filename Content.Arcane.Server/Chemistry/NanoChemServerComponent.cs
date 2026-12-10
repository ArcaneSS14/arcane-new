using Content.Shared._Arcane.Chemistry;

namespace Content.Arcane.Server.Chemistry;

/// <summary>
/// Runtime workspace and settings kept by a physical NanoChem terminal.
/// </summary>
[RegisterComponent]
public sealed partial class NanoChemServerComponent : Component
{
    [Access(typeof(NanoChemSystem))]
    public uint Session;

    public NanoChemWorkspace Workspace { get; internal set; } = NanoChemWorkspace.Empty;
    public NanoChemSettings Settings { get; internal set; } = NanoChemSettings.Standard;
}
