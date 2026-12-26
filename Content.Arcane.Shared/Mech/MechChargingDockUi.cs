using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Mech;

[Serializable, NetSerializable]
public enum MechChargingDockUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum MechChargingDockStatus : byte
{
    NoPower,
    Unanchored,
    NoFloor,
    Ready,
    Charging,
    Charged,
}

[Serializable, NetSerializable]
public readonly record struct MechChargingDockReading(string Name, int ChargePercent, int IntegrityPercent);

[Serializable, NetSerializable]
public sealed class MechChargingDockUiState(MechChargingDockStatus status, MechChargingDockReading? reading)
    : BoundUserInterfaceState
{
    public readonly MechChargingDockStatus Status = status;
    public readonly MechChargingDockReading? Reading = reading;
}
