namespace Content.Arcane.Server.Vehicles;

/// <summary>

/// Tracks spill pulses for an open tank, independent of engine power.

/// </summary>
[RegisterComponent]
public sealed partial class PitbikeOpenFuelCapComponent : Component
{
    public float UntilSpill = 1f;
}
