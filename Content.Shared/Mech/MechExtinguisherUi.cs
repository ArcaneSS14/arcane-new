// Arcane-Start
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared.Mech;

[Serializable, NetSerializable]
public enum MechExtinguisherCommand : byte
{
    Spray,
    Refill,
}

[Serializable, NetSerializable]
public sealed class MechExtinguisherUiMessage : MechEquipmentUiMessage
{
    public readonly MechExtinguisherCommand Command;

    public MechExtinguisherUiMessage(NetEntity equipment, MechExtinguisherCommand command)
    {
        Equipment = equipment;
        Command = command;
    }
}

[Serializable, NetSerializable]
public sealed class MechExtinguisherUiState(FixedPoint2 volume, FixedPoint2 capacity, FixedPoint2 shotCost)
    : BoundUserInterfaceState
{
    public readonly FixedPoint2 Volume = volume;
    public readonly FixedPoint2 Capacity = capacity;
    public readonly FixedPoint2 ShotCost = shotCost;
}
// Arcane-End
