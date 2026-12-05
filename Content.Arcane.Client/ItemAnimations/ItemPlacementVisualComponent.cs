namespace Content.Arcane.Client.ItemAnimations;

/// <summary>Original sprite values for cancellation; removed when the effect ends.</summary>
[RegisterComponent]
public sealed partial class ItemPlacementVisualComponent : Component
{
    public bool Active;
    public Vector2 Offset;
    public Vector2 Scale;
    public Angle Rotation;
    public Color Color;
}
