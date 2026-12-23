namespace Content.Arcane.Server.Weapons.Ranged.Dragnet;

/// <summary>
/// Converts a spent or expired net projectile into one temporary snare.
/// </summary>
[RegisterComponent]
[Access(typeof(DragnetSystem))]
public sealed partial class DragnetProjectileComponent : Component
{
    /// <summary>
    /// Net deployed when this projectile stops.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Trap;

    /// <summary>
    /// Prevents collision and expiration callbacks from deploying the same net twice.
    /// </summary>
    public bool Deployed;
}
