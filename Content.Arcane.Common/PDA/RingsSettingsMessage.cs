namespace Content.Arcane.Common.PDA;

/// <summary>
/// The PDA shell can change the master switch without opening the Rings cartridge.
/// The server echoes the authoritative value when the shell opens or the setting changes.
/// </summary>
[Serializable, NetSerializable]
public sealed class RingsSettingsMessage(bool enabled) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
}
