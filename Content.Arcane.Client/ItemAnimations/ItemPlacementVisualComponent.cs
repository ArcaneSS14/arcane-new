namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Stores the sprite values to restore when the placement animation ends or is cancelled.
/// </summary>
[RegisterComponent]
public sealed partial class ItemPlacementVisualComponent : Component
{
    public bool Active;
    public Vector2 Offset;
    public Vector2 Scale;
    public Angle Rotation;
    public Color Color;
}
