using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Shows a consistent sample of a reagent in the game's small beaker sprite.
/// </summary>
internal sealed class NanoChemBeakerPreview(Texture glass, Color reagentColor) : Control
{
    // Center the visible sprite, not the transparent margins in its 32×32 frame.
    private static readonly Vector2 GlassCenter = new(15.5f, 17f);
    private readonly Color _liquid = Color.InterpolateBetween(reagentColor.WithAlpha(1f), Color.White, 0.16f);
    private readonly Color _meniscus = Color.InterpolateBetween(reagentColor.WithAlpha(1f), Color.White, 0.44f);
    private readonly Color _bottom = Color.InterpolateBetween(reagentColor.WithAlpha(1f), Color.Black, 0.16f);

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var scale = MathF.Min(PixelSize.X, PixelSize.Y) / 18f;
        var origin = PixelSize / 2f - GlassCenter * scale;
        handle.DrawTextureRect(glass, UIBox2.FromDimensions(origin, new Vector2(32f * scale)));

        // Paint the liquid inside the walls. The game's translucent fill overlay blends into the
        // blue glass on small icons, making solutions difficult to distinguish in a dense list.
        handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(11, 16) * scale, new Vector2(9, 1) * scale), _meniscus);
        handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(11, 17) * scale, new Vector2(9, 6) * scale), _liquid);
        handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(12, 23) * scale, new Vector2(6, 1) * scale), _bottom);
    }
}
