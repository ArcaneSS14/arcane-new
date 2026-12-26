using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Palette;
using Robust.Client.UserInterface;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

/// <summary>
/// Bind the menu controls to the same palettes as the rest of the active UI.
/// </summary>
[CommonSheetlet]
public sealed class GhostWarpPaletteSheetlet : Sheetlet<PalettedStylesheet>
{
    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var palettes = new GhostWarpPalettes(sheet.PrimaryPalette, sheet.SecondaryPalette, sheet.PositivePalette,
            sheet.NegativePalette, sheet.HighlightPalette);
        return
        [
            Element<WarpMenuButton>().Prop(GhostWarpPalettes.StyleProperty, palettes),
            Element<WarpChevron>().Prop(GhostWarpPalettes.StyleProperty, palettes),
            Element<GhostWarpPortraitView>().Prop(GhostWarpPalettes.StyleProperty, palettes),
        ];
    }
}

internal readonly record struct GhostWarpPalettes(
    ColorPalette Primary, ColorPalette Secondary, ColorPalette Positive, ColorPalette Negative, ColorPalette Highlight)
{
    public const string StyleProperty = "ghost-warp-palettes";
    private static readonly GhostWarpPalettes Stock = new(Palettes.Navy, Palettes.Slate, Palettes.Green, Palettes.Red, Palettes.Gold);

    public static GhostWarpPalettes Resolve(Control control) =>
        control.TryGetStyleProperty<GhostWarpPalettes>(StyleProperty, out var palettes) ? palettes : Stock;
}

internal readonly record struct GhostWarpAccent(Color? Department = null, GhostWarpAccentKind Kind = GhostWarpAccentKind.Secondary)
{
    public Color Resolve(GhostWarpPalettes palettes) => Department ?? (Kind switch
    {
        GhostWarpAccentKind.Primary => palettes.Primary.Text,
        GhostWarpAccentKind.Positive => palettes.Positive.Text,
        GhostWarpAccentKind.Negative => palettes.Negative.Text,
        GhostWarpAccentKind.Highlight => palettes.Highlight.Text,
        _ => palettes.Secondary.Text,
    });
}

internal enum GhostWarpAccentKind : byte { Secondary, Primary, Positive, Negative, Highlight }
