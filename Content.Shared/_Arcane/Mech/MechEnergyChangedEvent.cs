using Content.Shared.FixedPoint;

namespace Content.Shared._Arcane.Mech;

/// <summary>Raised after a mech has synchronized the charge of its installed power cell.</summary>
[ByRefEvent]
public readonly record struct MechEnergyChangedEvent(FixedPoint2 Energy);
