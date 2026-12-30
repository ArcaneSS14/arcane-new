using Robust.Shared.Map;

namespace Content.Arcane.Server.Weapons.Ranged.Dragnet;

/// <summary>
/// Marks a single-use temporary net and tracks its short physical deployment.
/// </summary>
[RegisterComponent]
[Access(typeof(DragnetSystem))]
public sealed partial class DragnetTrapComponent : Component
{
    /// <summary>
    /// Last safe grid tile before starting the rebound; null when on the floor.
    /// </summary>
    public EntityCoordinates? ReboundOrigin;

    /// <summary>
    /// Restore the original ground trigger collision layer after the rebound.
    /// </summary>
    public int GroundCollisionLayer;
}
