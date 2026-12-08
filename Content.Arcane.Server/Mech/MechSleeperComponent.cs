using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Mech;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MechSleeperComponent : Component
{
    [DataField]
    public TimeSpan LoadingDelay = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan TreatmentInterval = TimeSpan.FromSeconds(1);

    [DataField]
    public FixedPoint2 TreatmentEnergy = 2;

    [DataField(required: true)]
    public DamageSpecifier Treatment = new();

    public ContainerSlot Patient = default!;

    [AutoPausedField]
    public TimeSpan NextTreatment;
}

[RegisterComponent]
public sealed partial class MechSleeperHostComponent : Component;
