using Robust.Client.GameObjects;

namespace Content.Client.Sprites;

/// <summary>
/// Raised on a source entity after copying its layers into a separate sprite for the specified view.
/// </summary>
[ByRefEvent]
public readonly record struct DirectionalSpriteCopiedEvent(Entity<SpriteComponent> Copy, Direction Direction);
