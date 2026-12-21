namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Provides the wielded M82 scope. The server owns the association with its current viewer.
/// </summary>
[RegisterComponent]
public sealed partial class ArcaneAimComponent : Component
{
    /// <summary>
    /// How far ahead of the viewer to move the camera, in world units.
    /// </summary>
    [DataField(required: true)]
    public float Offset;

    /// <summary>
    /// How much to add to the viewer's PVS scale while aiming.
    /// </summary>
    [DataField]
    public float PvsIncrease;

    [ViewVariables]
    public EntityUid? Viewer;
}
