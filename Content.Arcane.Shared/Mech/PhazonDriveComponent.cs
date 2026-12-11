using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Mech;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class PhazonDriveComponent : Component
{
    [DataField]
    public EntProtoId ActionPrototype = "ArcaneActionPhazonPhase";

    [DataField]
    public FixedPoint2 StepCost = 72;

    [DataField]
    public FixedPoint2 UpkeepCost = 72;

    [DataField]
    public DamageSpecifier EgressDamage = new() { DamageDict = { ["Blunt"] = 10 } };

    public EntityUid? Action;
    public TimeSpan UsedTime;
    [AutoPausedField]
    public TimeSpan ActiveSince;
    [AutoPausedField]
    public TimeSpan DamageAt;
}
