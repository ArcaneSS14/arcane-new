namespace Content.Arcane.Common.PDA;

/// <summary>
/// The PDA shell can change the master switch without opening the Rings cartridge.
/// The server reports availability and the authoritative value for this handset.
/// </summary>
[Serializable, NetSerializable]
public sealed class RingsSettingsMessage(bool enabled, bool available = true) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
    public readonly bool Available = available;
}
