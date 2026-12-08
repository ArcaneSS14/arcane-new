// Arcane-Start
using Content.Shared.Actions;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Mech;

/// <summary>Splits control between the mech's existing driver's seat and a separate gunner's seat.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MechCrewComponent : Component
{
    public const string GunnerSlotId = "mech-gunner-slot";

    public ContainerSlot? GunnerSlot;

    [AutoNetworkedField]
    public bool EquipmentSuspended;
    public EntityUid? GunnerEjectAction;
    public EntityUid? DriverSeatAction;
    public EntityUid? GunnerSeatAction;

    [DataField]
    public string? StatePrefix;

    [DataField]
    public EntProtoId ChangeSeatAction = "ArcaneActionMechChangeSeat";
}

public sealed partial class MechChangeSeatEvent : InstantActionEvent;

[Flags, Serializable, NetSerializable]
public enum MechCrewOccupancy : byte
{
    Empty = 0,
    Driver = 1,
    Gunner = 2,
}
// Arcane-End
