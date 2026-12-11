namespace Content.Arcane.Server.Mech;

/// <summary>
/// Requires a pilot to pass the mech's access reader before the normal entry action completes.
/// </summary>
[RegisterComponent]
public sealed partial class MechPilotAccessComponent : Component;
