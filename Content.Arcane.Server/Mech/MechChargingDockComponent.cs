using Content.Arcane.Common.Construction.Prototypes;
using Content.Arcane.Shared.Mech;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class MechChargingDockComponent : Component
{
    [DataField(required: true)]
    public EntProtoId IndicatorPrototype;

    [DataField]
    public float BaseChargePerSecond = 30f;

    [DataField]
    public ProtoId<MachinePartPrototype> ChargePart = "Capacitor";

    public float ChargeMultiplier = 1f;
    public float ChargePerSecond => BaseChargePerSecond * ChargeMultiplier;

    [DataField]
    public float IdlePowerDraw = 1f;

    public TimeSpan NextUpdate;
    public TimeSpan? LastChargeUpdate;
    public EntityUid? Occupant;
    public EntityUid? Indicator;
    public EntityCoordinates? ChargePosition;
    public MechChargingDockStatus Status;
    public MechChargingDockReading? Reading;
}
