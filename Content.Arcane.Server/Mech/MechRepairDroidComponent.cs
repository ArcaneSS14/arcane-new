using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class MechRepairDroidComponent : Component
{
    [DataField]
    public EntProtoId ToggleAction = "ActionMechRepairDroid";

    [DataField]
    public FixedPoint2 RepairPerTick = FixedPoint2.New(0.5);

    [DataField]
    public FixedPoint2 EnergyPerTick = 5;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    public EntityUid? Pilot;
    public EntityUid? Action;
    public TimeSpan? NextRepair;
}

[RegisterComponent]
public sealed partial class MechRepairDroidHostComponent : Component;
