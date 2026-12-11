using Robust.Shared.GameStates;

namespace Content.Shared._Arcane.Mech;

/// <summary>Allows the seated pilot to interact with a compartment physically mounted in the same chassis.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MechCockpitCompartmentComponent : Component;
