using System.Numerics;
using Content.Client.CrewManifest.UI;
using Content.Client.PDA;
using Content.Client.UserInterface.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.PDA;

/// <summary>
/// Derived interior color palette for a PDA or health analyzer CRT screen.
/// </summary>
public readonly record struct PdaInteriorPalette(
    Color ScanLight,
    Color ScanDark,
    Color Chrome,
    Color NavInactive,
    Color NavActive,
    Color NavBorder,
    Color Fg,
    Color FgMuted,
    Color ItemBg,
    Color ItemHover,
    Color Divider,
    Color FooterFg,
    Color FooterStripe,
    Color PanelBg,
    Color ButtonBorder);

/// <summary>
/// Implemented by cartridge or embedded PDA controls that manage their own CRT styling from the active palette.
/// </summary>
public interface IPdaThemeable
{
    /// <summary>
    /// Applies <paramref name="palette"/> to this control without relying on recursive generic restyling.
    /// </summary>
    void ApplyPdaTheme(in PdaInteriorPalette palette);
}

/// <summary>
/// Cached <see cref="StyleBoxFlat"/> instances reused when applying a <see cref="PdaInteriorPalette"/>.
/// </summary>
public sealed class PdaInteriorThemeBoxes
{
    internal PdaInteriorThemeBoxes(
        StyleBoxFlat panelBg,
        StyleBoxFlat panelAlt,
        StyleBoxFlat button,
        StyleBoxFlat negativeButton,
        StyleBoxFlat lineEdit)
    {
        PanelBg = panelBg;
        PanelAlt = panelAlt;
        Button = button;
        NegativeButton = negativeButton;
        LineEdit = lineEdit;
    }

    internal StyleBoxFlat PanelBg { get; }
    internal StyleBoxFlat PanelAlt { get; }
    internal StyleBoxFlat Button { get; }
    internal StyleBoxFlat NegativeButton { get; }
    internal StyleBoxFlat LineEdit { get; }
}

/// <summary>
/// Derives and applies CRT color palettes from PDA border and interface color overrides.
/// </summary>
public static class PdaInteriorTheme
{
    /// <summary>
    /// Style class opting a control and its descendants out of recursive generic PDA theming.
    /// </summary>
    public const string SkipAutoThemeClass = "PdaSkipAutoTheme";

    /// <summary>
    /// Default teal CRT theme color used by standalone health analyzers.
    /// </summary>
    public static readonly Color DefaultScannerSecondary = Color.FromHex("#447987");

    private static readonly Color DefaultSecondary = Color.FromHex("#B0B0B8");

    /// <summary>
    /// Resolves the active interior palette and optional explicit home-text color from <paramref name="border"/>.
    /// </summary>
    public static (PdaInteriorPalette Palette, Color? ExplicitText) ResolveTheme(PdaBorderColorComponent? border)
    {
        var secondary = ResolveSecondaryColor(border);
        var explicitText = ResolveTextColor(border);
        var literal = explicitText is null
                      && !string.IsNullOrWhiteSpace(border?.InterfaceColor)
                      && IsLiteralHsv(Color.ToHsv(secondary));

        return (FromSecondary(secondary, literal, explicitText), explicitText);
    }

    /// <summary>
    /// Builds a CRT palette from <paramref name="secondary"/>, optional literal vivid mode, or explicit <paramref name="text"/> ink.
    /// </summary>
    public static PdaInteriorPalette FromSecondary(Color secondary, bool literal = false, Color? text = null)
    {
        if (text is { } ink)
            return Terminal(secondary, ink);

        var hsv = Color.ToHsv(secondary);
        var h = hsv.X;
        var s = Math.Clamp(Math.Max(hsv.Y, 0.12f), 0.12f, 0.90f);

        // An explicit bright saturated or pale interface color is painted as written in the prototype.
        if (literal && IsLiteralHsv(hsv))
            return Vivid(secondary, h, hsv.Y, hsv.Z);

        const float scanDarkV = 0.10f;
        const float scanLightV = 0.16f;

        return new PdaInteriorPalette(
            ScanLight: Color.FromHsv(new Vector4(h, s * 0.50f, scanLightV, 1f)),
            ScanDark: Color.FromHsv(new Vector4(h, s * 0.55f, scanDarkV, 1f)),
            Chrome: Color.FromHsv(new Vector4(h, s * 0.25f, 0.55f, 1f)),
            NavInactive: Color.FromHsv(new Vector4(h, s * 0.40f, 0.22f, 1f)),
            NavActive: Color.FromHsv(new Vector4(h, s * 0.40f, 0.30f, 1f)),
            NavBorder: Color.FromHsv(new Vector4(h, Math.Clamp(s * 0.55f, 0.25f, 0.70f), 0.72f, 1f)),
            Fg: Color.FromHsv(new Vector4(h, s * 0.15f, 0.95f, 1f)),
            FgMuted: Color.FromHsv(new Vector4(h, s * 0.20f, 0.55f, 1f)),
            ItemBg: Color.FromHsv(new Vector4(h, Math.Clamp(s * 0.45f, 0.18f, 0.65f), 0.28f, 1f)),
            ItemHover: Color.FromHsv(new Vector4(h, Math.Clamp(s * 0.75f, 0.35f, 0.85f), 0.48f, 1f)),
            Divider: Color.FromHsv(new Vector4(h, s * 0.40f, 0.30f, 1f)),
            FooterFg: Color.FromHsv(new Vector4(h, s * 0.15f, 0.96f, 1f)),
            FooterStripe: Color.FromHsv(new Vector4(h, Math.Clamp(s * 0.35f, 0.08f, 0.40f), 0.96f, 1f)),
            PanelBg: Color.FromHsv(new Vector4(h, s * 0.40f, 0.14f, 0.90f)),
            ButtonBorder: Color.FromHsv(new Vector4(h, Math.Clamp(s * 0.55f, 0.25f, 0.70f), 0.72f, 1f))
        );
    }

    /// <summary>
    /// Updates colors and active tab border of a <see cref="PdaNavigationButton"/> while preserving its active state.
    /// </summary>
    public static void ApplyNavButton(PdaNavigationButton nav, in PdaInteriorPalette palette, string? activeFgOverride = null)
    {
        var wasCurrent = nav.IsCurrent;
        var wasActive = nav.IsActive;
        nav.InactiveBgColor = palette.NavInactive.ToHex();
        nav.ActiveBgColor = palette.NavActive.ToHex();
        nav.InactiveFgColor = palette.FgMuted.ToHex();
        nav.ActiveFgColor = activeFgOverride ?? palette.Fg.ToHex();
        nav.IsCurrent = wasCurrent;
        nav.IsActive = wasActive;
        nav.SetBorderColor(palette.NavBorder);
    }

    /// <summary>
    /// Builds a flat bordered button style matching <paramref name="palette"/>.
    /// </summary>
    public static StyleBoxFlat CreateButtonStyleBox(
        in PdaInteriorPalette palette,
        float horizontalMargin = 8f,
        float verticalMargin = 4f)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = palette.ItemBg,
            BorderColor = palette.ButtonBorder,
            BorderThickness = new Thickness(1),
        };
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, horizontalMargin);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, verticalMargin);
        return box;
    }

    /// <summary>
    /// Computes a high-contrast dark card or container fill from <paramref name="palette"/>.
    /// </summary>
    public static Color GetSurfaceColor(in PdaInteriorPalette palette, float blend = 0.45f, float alpha = 1f)
    {
        var baseColor = IsDark(palette.Fg)
            ? palette.ItemBg
            : Color.InterpolateBetween(palette.ScanDark, palette.ItemBg, blend);
        return baseColor.WithAlpha(alpha);
    }

    /// <summary>
    /// Creates reusable cached <see cref="PdaInteriorThemeBoxes"/> for <paramref name="palette"/>.
    /// </summary>
    public static PdaInteriorThemeBoxes CreateBoxes(in PdaInteriorPalette palette)
    {
        var lineEditBg = IsDark(palette.Fg)
            ? palette.ScanLight
            : Color.InterpolateBetween(palette.ScanDark, palette.ItemBg, 0.50f).WithAlpha(1f);
        var lineEditBox = new StyleBoxFlat
        {
            BackgroundColor = lineEditBg,
            BorderColor = palette.ButtonBorder,
            BorderThickness = new Thickness(1),
        };
        lineEditBox.SetContentMarginOverride(StyleBox.Margin.All, 4);

        var button = CreateButtonStyleBox(palette);
        var negativeButton = new StyleBoxFlat(button)
        {
            BackgroundColor = IsDark(palette.Fg)
                ? Color.FromHex("#F2C4C4")
                : Color.InterpolateBetween(palette.ScanDark, Color.FromHex("#7A1F28"), 0.55f),
            BorderColor = IsDark(palette.Fg)
                ? Color.FromHex("#9B2C2C")
                : Color.FromHex("#D95360"),
        };

        return new PdaInteriorThemeBoxes(
            panelBg: new StyleBoxFlat(palette.PanelBg),
            panelAlt: new StyleBoxFlat(palette.ItemBg),
            button: button,
            negativeButton: negativeButton,
            lineEdit: lineEditBox);
    }

    /// <summary>
    /// Recursively styles <paramref name="root"/> and its descendants with <paramref name="palette"/>.
    /// </summary>
    public static void ApplyTo(Control root, in PdaInteriorPalette palette)
    {
        ApplyTo(root, palette, CreateBoxes(palette));
    }

    /// <summary>
    /// Recursively styles <paramref name="root"/> and its descendants using cached <paramref name="boxes"/>.
    /// </summary>
    public static void ApplyTo(Control root, in PdaInteriorPalette palette, PdaInteriorThemeBoxes boxes)
    {
        ApplyRecursive(root, palette, boxes);
    }

    /// <summary>
    /// Walks ancestors from <paramref name="control"/> to locate an owning <see cref="PdaMenu"/> and re-theme <paramref name="control"/>.
    /// </summary>
    public static void ReapplyFromAncestor(Control control)
    {
        for (var current = control.Parent; current != null; current = current.Parent)
        {
            if (current is PdaMenu menu)
            {
                menu.ApplyThemeTo(control);
                return;
            }
        }
    }

    /// <summary>
    /// Walks ancestors from <paramref name="control"/> to locate an owning <see cref="PdaMenu"/> and retrieve its active palette.
    /// </summary>
    public static bool TryGetAncestorPalette(Control control, out PdaInteriorPalette palette)
    {
        for (var current = control.Parent; current != null; current = current.Parent)
        {
            if (current is PdaMenu { InteriorPalette: { } active })
            {
                palette = active;
                return true;
            }
        }

        palette = default;
        return false;
    }

    private static Color? ResolveTextColor(PdaBorderColorComponent? border)
    {
        if (string.IsNullOrWhiteSpace(border?.TextColor))
            return null;

        return Color.FromHex(border.TextColor, Color.White);
    }

    private static bool IsLiteralHsv(Vector4 hsv)
    {
        return hsv.Z >= 0.50f && (hsv.Y >= 0.75f || hsv.Y <= 0.36f);
    }

    private static Color ResolveSecondaryColor(PdaBorderColorComponent? border)
    {
        if (!string.IsNullOrWhiteSpace(border?.InterfaceColor))
            return Color.FromHex(border.InterfaceColor, DefaultSecondary);

        var hex = FirstSaturated(border?.AccentVColor, border?.AccentHColor)
                  ?? border?.BorderColor;

        return string.IsNullOrWhiteSpace(hex)
            ? DefaultSecondary
            : Color.FromHex(hex, DefaultSecondary);
    }

    private static string? FirstSaturated(string? first, string? second)
    {
        if (!string.IsNullOrWhiteSpace(first) && Color.ToHsv(Color.FromHex(first, DefaultSecondary)).Y >= 0.2f)
            return first;

        if (!string.IsNullOrWhiteSpace(second) && Color.ToHsv(Color.FromHex(second, DefaultSecondary)).Y >= 0.2f)
            return second;

        return null;
    }

    private static PdaInteriorPalette Vivid(Color source, float h, float s, float v)
    {
        var ink = Color.FromHex("#10140A");
        var scanDark = Color.FromHsv(new Vector4(h, s, v * 0.86f, 1f));
        var line = Color.FromHsv(new Vector4(h, s, Math.Clamp(v * 0.55f, 0.28f, 0.70f), 1f));

        return new PdaInteriorPalette(
            ScanLight: source,
            ScanDark: scanDark,
            Chrome: source,
            NavInactive: scanDark,
            NavActive: source,
            NavBorder: line,
            Fg: ink,
            FgMuted: Color.FromHsv(new Vector4(h, s, 0.28f, 1f)),
            ItemBg: scanDark,
            ItemHover: source,
            Divider: line,
            FooterFg: ink,
            FooterStripe: source,
            PanelBg: source.WithAlpha(0.92f),
            ButtonBorder: line);
    }

    private static PdaInteriorPalette Terminal(Color screen, Color ink)
    {
        var bg = Color.ToHsv(screen);
        var fg = Color.ToHsv(ink);
        var scanLight = Color.FromHsv(new Vector4(bg.X, bg.Y, Math.Clamp(bg.Z + 0.045f, 0.06f, 0.22f), 1f));
        var nav = Color.FromHsv(new Vector4(bg.X, bg.Y, Math.Clamp(bg.Z + 0.03f, 0.05f, 0.18f), 1f));
        var muted = Color.FromHsv(new Vector4(fg.X, fg.Y, Math.Clamp(fg.Z * 0.55f, 0.35f, 0.75f), 1f));
        var line = Color.FromHsv(new Vector4(fg.X, Math.Clamp(fg.Y, 0.45f, 0.95f), Math.Clamp(fg.Z * 0.32f, 0.20f, 0.42f), 1f));

        return new PdaInteriorPalette(
            ScanLight: scanLight,
            ScanDark: screen,
            Chrome: line,
            NavInactive: screen,
            NavActive: nav,
            NavBorder: line,
            Fg: ink,
            FgMuted: muted,
            ItemBg: screen,
            ItemHover: nav,
            Divider: line,
            FooterFg: ink,
            FooterStripe: line,
            PanelBg: screen.WithAlpha(0.94f),
            ButtonBorder: line);
    }

    private static void ApplyRecursive(Control control, in PdaInteriorPalette palette, PdaInteriorThemeBoxes boxes)
    {
        if (control.HasStyleClass(SkipAutoThemeClass))
            return;

        if (control is IPdaThemeable themeable)
        {
            themeable.ApplyPdaTheme(palette);
            return;
        }

        switch (control)
        {
            case PanelContainer panel:
                ThemePanel(panel, palette, boxes);
                break;
            case Label label:
                ThemeLabel(label, palette);
                break;
            case RichTextLabel rich:
                if (rich.ModulateSelfOverride is { } mod && IsDark(mod))
                    rich.ModulateSelfOverride = null;
                break;
            case Button button:
                ThemeButton(button, palette, boxes);
                break;
            case LineEdit lineEdit:
                lineEdit.StyleBoxOverride = boxes.LineEdit;
                break;
            case StripeBack stripe:
                stripe.ModulateSelfOverride = palette.FooterStripe;
                break;
            case TextureButton textureButton:
                textureButton.ModulateSelfOverride = palette.Fg;
                break;
            case CrewManifestSection manifestSection:
                manifestSection.RefreshCopyVisuals();
                break;
        }

        foreach (var child in control.Children)
        {
            ApplyRecursive(child, palette, boxes);
        }
    }

    private static void ThemePanel(PanelContainer panel, in PdaInteriorPalette palette, PdaInteriorThemeBoxes boxes)
    {
        if (panel.HasStyleClass("BackgroundDark")
            || panel.HasStyleClass("PanelBackgroundBaseDark")
            || panel.HasStyleClass("PanelInsetDark"))
        {
            panel.PanelOverride = boxes.PanelBg;
            return;
        }

        if (panel.HasStyleClass("PanelBackgroundLight"))
        {
            panel.PanelOverride = boxes.PanelAlt;
            return;
        }

        if (panel.PanelOverride is not StyleBoxFlat flat || flat.BackgroundColor.A <= 0.2f)
            return;

        var hsv = Color.ToHsv(flat.BackgroundColor);
        // Preserve colored priority/department bars and colored chat message bubbles.
        if (hsv.Y > 0.55f && flat.BackgroundColor.A > 0.9f && !float.IsNaN(panel.SetWidth) && panel.SetWidth <= 12)
            return;

        if (hsv.Y >= 0.35f && flat.BackgroundColor.A > 0.5f)
            return;

        if (!IsDark(flat.BackgroundColor) && !IsLight(flat.BackgroundColor))
            return;

        var panelColor = GetSurfaceColor(palette, 0.45f, flat.BackgroundColor.A);
        var borderColor = flat.BorderColor.A > 0 ? palette.ButtonBorder : Color.Transparent;
        if (flat.BackgroundColor == panelColor && flat.BorderColor == borderColor)
            return;

        panel.PanelOverride = new StyleBoxFlat(flat)
        {
            BackgroundColor = panelColor,
            BorderColor = borderColor,
        };
    }

    private static void ThemeLabel(Label label, in PdaInteriorPalette palette)
    {
        if (label.FontColorOverride is not { } current
            || IsDark(current)
            || current == Color.Black
            || (IsDark(palette.Fg) && current == Color.White))
        {
            label.FontColorOverride = palette.Fg;
        }
        else if (IsDarkGray(current))
        {
            label.FontColorOverride = palette.FgMuted;
        }
    }

    private static void ThemeButton(Button button, in PdaInteriorPalette palette, PdaInteriorThemeBoxes boxes)
    {
        button.StyleBoxOverride = button.HasStyleClass("negative") ? boxes.NegativeButton : boxes.Button;

        foreach (var child in button.Children)
        {
            if (child is Label label)
                label.FontColorOverride = palette.Fg;
        }
    }

    private static bool IsLight(Color color)
    {
        return Color.ToHsv(color).Z >= 0.75f;
    }

    /// <summary>
    /// Returns whether <paramref name="color"/> has low value/brightness (&lt;= 0.35 in HSV), e.g. dark ink on vivid light CRT backgrounds.
    /// </summary>
    public static bool IsDark(Color color)
    {
        return Color.ToHsv(color).Z <= 0.35f;
    }

    private static bool IsDarkGray(Color color)
    {
        var hsv = Color.ToHsv(color);
        return hsv.Z is >= 0.25f and <= 0.55f && hsv.Y < 0.25f;
    }
}
