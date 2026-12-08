using Content.Shared.FixedPoint;

namespace Content.Arcane.Shared.Mech;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MechPlasmaGeneratorComponent : Component
{
    // One sheet powers 20 seconds of charging or 160 seconds of standby.
    public const int FuelUnitsPerSheet = 160;

    [DataField]
    public int Fuel;

    [DataField]
    public int Capacity = 75 * FuelUnitsPerSheet;

    [DataField]
    public int IdleFuelPerSecond = 1;

    [DataField]
    public int ChargingFuelPerSecond = 8;

    [DataField]
    public FixedPoint2 ChargePerSecond = FixedPoint2.New(36);

    [AutoPausedField]
    public TimeSpan? NextCycle;
}
