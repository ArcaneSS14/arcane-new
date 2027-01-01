using Robust.Shared.GameStates;

namespace Content.Arcane.Shared.Flight;

/// <summary>
/// Marks a Milira body as compatible with clothing tailored for its wings.
/// Belongs to the body, not the character's mind, profile, or transplantable wings.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MiliraFlightClothingFitComponent : Component;
