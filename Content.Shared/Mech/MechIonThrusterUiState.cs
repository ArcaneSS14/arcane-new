// Arcane-Start
using Robust.Shared.Serialization;

namespace Content.Shared.Mech;

[Serializable, NetSerializable]
public sealed class MechIonThrusterToggleMessage : MechEquipmentUiMessage
{
    public MechIonThrusterToggleMessage(NetEntity equipment) => Equipment = equipment;
}

[Serializable, NetSerializable]
public sealed class MechIonThrusterUiState(bool enabled) : BoundUserInterfaceState
{
    public readonly bool Enabled = enabled;
}
// Arcane-End
