namespace Content.Arcane.Common.Humanoid;

/// <summary>
/// Raised after the body renderer assigns a customizable marking layer its base color and shader.
/// </summary>
[ByRefEvent]
public readonly record struct MarkingLayerAppliedEvent(string LayerId, SpriteSpecifier.Rsi Rsi,
    bool UseGradient = true, string? PixelPaint = null);
