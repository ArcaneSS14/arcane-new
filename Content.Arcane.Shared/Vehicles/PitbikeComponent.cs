using Content.Shared.FixedPoint;

namespace Content.Arcane.Shared.Vehicles;

/// <summary>Authoritative tuning for a manually ignited welding-fuel vehicle.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PitbikeComponent : Component
{
    [DataField] public string IgnitionSlot = "key_slot";
    [DataField] public FixedPoint2 Reserve = 2;
    [DataField] public FixedPoint2 FuelPerSecond = FixedPoint2.New(0.35);
    [DataField] public FixedPoint2 SpillPerSecond = 2;
    [DataField] public float SpillSpeed = 5f;
    [DataField] public float ExhaustMoles = 0.02f;
    [DataField] public EntProtoId ExhaustEffect = "ArcanePitbikeExhaust";
}
