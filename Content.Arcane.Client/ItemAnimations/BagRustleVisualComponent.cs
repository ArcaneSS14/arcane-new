namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Tracks a bag's sprite deformation on the client between render frames.
/// </summary>
[RegisterComponent]
public sealed partial class BagRustleVisualComponent : Component
{
    // Presentation time advances with rendered frames, independently of simulation rollback.
    public float Elapsed = float.PositiveInfinity;
    public Vector2 Scale = Vector2.One;
    public Vector2 StartScale = Vector2.One;
    public bool Removing;
    public float OpeningElapsed = float.PositiveInfinity;
    public Angle OpeningRotation;
    public Angle OpeningStart;
    public Angle OpeningTarget;
    public EntityUid? LayerOwner;
    public readonly List<(string Key, SpriteComponent.Layer Layer)> Layers = [];
}
