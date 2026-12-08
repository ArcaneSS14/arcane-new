// Arcane-Start
using Robust.Shared.Serialization;

namespace Content.Shared.Mech;

[Serializable, NetSerializable]
public sealed class MechPlasmaGeneratorToggleMessage : MechEquipmentUiMessage
{
    public MechPlasmaGeneratorToggleMessage(NetEntity equipment) => Equipment = equipment;
}

[Serializable, NetSerializable]
public sealed class MechPlasmaGeneratorUiState(bool active, bool canStart, int fuelPercent) : BoundUserInterfaceState
{
    public readonly bool Active = active;
    public readonly bool CanStart = canStart;
    public readonly int FuelPercent = fuelPercent;
}
// Arcane-End
