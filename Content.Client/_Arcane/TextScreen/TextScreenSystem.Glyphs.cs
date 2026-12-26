using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.TextScreen;

public sealed partial class TextScreenSystem
{
    private const string CyrillicTextPath = "_Arcane/Effects/text_cyrillic.rsi";
    private static readonly ResPath LatinGlyphPath = new(TextPath);
    private static readonly ResPath CyrillicGlyphPath = new(CyrillicTextPath);
    private static readonly ResPath LatinGlyphResource = new("/Textures/" + TextPath);
    private static readonly ResPath CyrillicGlyphResource = new("/Textures/" + CyrillicTextPath);

    private static bool IsCyrillicGlyph(char glyph) => glyph is >= 'а' and <= 'я' or 'ё';

    private void DrawGlyph(Entity<SpriteComponent?> sprite, string key, string? state)
    {
        if (!SpriteSystem.TryGetLayer(sprite, key, out var layer, false))
            return;

        var cyrillic = state is { Length: 1 } && IsCyrillicGlyph(state[0]);
        var resource = cyrillic ? CyrillicGlyphResource : LatinGlyphResource;
        var glyph = state ?? DefaultState;
        if (layer.ActualRsi?.Path == resource)
            SpriteSystem.LayerSetRsiState(layer, glyph);
        else
            SpriteSystem.LayerSetRsi(layer, cyrillic ? CyrillicGlyphPath : LatinGlyphPath, glyph);
    }
}
