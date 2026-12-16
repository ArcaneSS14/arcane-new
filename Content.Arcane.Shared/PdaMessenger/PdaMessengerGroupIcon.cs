namespace Content.Arcane.Shared.PdaMessenger;

/// <summary>
/// A shared NanoMax group badge from the station sign set, not a Gallery image or an arbitrary resource.
/// Wire values are stable and start at one; a null value restores the group's initials.
/// </summary>
[Serializable, NetSerializable]
public enum PdaMessengerGroupIcon : byte
{
    Cargo = 1,
    Engineering = 2,
    Medical = 3,
    Science = 4,
    Security = 5,
    Hydroponics = 6,
    Kitchen = 7,
    Telecoms = 8,
}
