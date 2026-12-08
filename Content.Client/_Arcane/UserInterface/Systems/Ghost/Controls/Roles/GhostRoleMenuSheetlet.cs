using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Palette;
using Content.Shared.Ghost.Roles;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.UserInterface.Systems.Ghost.Controls.Roles;

/// <summary>
/// Supplies the active UI palettes to the ghost role controls.
/// </summary>
[CommonSheetlet]
public sealed class GhostRoleMenuSheetlet : Sheetlet<PalettedStylesheet>
{
    internal const string InsetOutline = "GhostRoleInsetOutline";

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var palettes = new GhostRoleMenuPalettes(sheet.PrimaryPalette, sheet.SecondaryPalette, sheet.PositivePalette,
            sheet.NegativePalette, sheet.HighlightPalette);

        var inset = new StyleBoxFlat
        {
            BackgroundColor = sheet.SecondaryPalette.BackgroundDark,
            BorderColor = Color.InterpolateBetween(sheet.SecondaryPalette.Element, sheet.SecondaryPalette.TextDark, 0.40f),
            BorderThickness = new Thickness(1),
        };

        return
        [
            E<GhostRoleMenuButton>().Prop(GhostRoleMenuPalettes.StyleProperty, palettes),
            E<GhostRoleActionButton>().Prop(GhostRoleMenuPalettes.StyleProperty, palettes),
            E<GhostRoleCardPanel>().Prop(GhostRoleMenuPalettes.StyleProperty, palettes),
            E<PanelContainer>().Class(InsetOutline).Panel(inset),
        ];
    }
}

internal readonly record struct GhostRoleMenuPalettes(
    ColorPalette Primary,
    ColorPalette Secondary,
    ColorPalette Positive,
    ColorPalette Negative,
    ColorPalette Highlight)
{
    internal const string StyleProperty = "ghost-role-menu-palettes";
    private static readonly GhostRoleMenuPalettes Stock =
        new(Palettes.Navy, Palettes.Slate, Palettes.Green, Palettes.Red, Palettes.Gold);

    internal static GhostRoleMenuPalettes Resolve(Control control)
    {
        return control.TryGetStyleProperty<GhostRoleMenuPalettes>(StyleProperty, out var palettes) ? palettes : Stock;
    }

    internal (Color Fill, Color Outline) ButtonColors(
        GhostRoleMenuCategory? category,
        BaseButton.DrawModeEnum mode,
        bool selected,
        bool continuousOutline = false)
    {
        var accent = Accent(category);
        var blend = mode switch
        {
            BaseButton.DrawModeEnum.Disabled => 0.06f,
            BaseButton.DrawModeEnum.Pressed => selected ? 0.32f : 0.40f,
            BaseButton.DrawModeEnum.Hover => 0.22f,
            _ => selected ? 0.32f : 0.10f,
        };
        return (Color.InterpolateBetween(Primary.BackgroundDark, accent, blend),
            selected && !continuousOutline ? accent : Color.InterpolateBetween(Primary.Element, accent, 0.60f));
    }

    internal Color Accent(GhostRoleMenuCategory? category)
    {
        return category switch
        {
            null => Highlight.Text,
            GhostRoleMenuCategory.Animals => Positive.Text,
            GhostRoleMenuCategory.Antagonists => Negative.Text,
            GhostRoleMenuCategory.Silicon => Primary.Text,
            GhostRoleMenuCategory.Independent => Highlight.Text,
            _ => Secondary.Text,
        };
    }
}

/// <summary>
/// Paints hover, pressed and selected states on the same style box so the control never changes size.
/// </summary>
internal sealed class GhostRoleMenuButton : Button
{
    private readonly GhostRoleMenuCategory? _category;
    private readonly StyleBoxFlat _box = new()
    {
        ContentMarginLeftOverride = 10,
        ContentMarginRightOverride = 10,
        ContentMarginTopOverride = 4,
        ContentMarginBottomOverride = 4,
        BorderThickness = new Thickness(1),
    };

    public GhostRoleMenuButton(GhostRoleMenuCategory? category)
    {
        _category = category;
        StyleBoxOverride = _box;
        ModulateSelfOverride = Color.White;
        UpdateColors();
    }

    /// <summary>
    /// Updates the selected state even when the pointer is already over the button.
    /// </summary>
    public void SetSelected(bool selected)
    {
        Pressed = selected;
        UpdateColors();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        UpdateColors();
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();
        UpdateColors();
    }

    private void UpdateColors()
    {
        if (_box == null || StyleBoxOverride != _box)
            return;

        var palettes = GhostRoleMenuPalettes.Resolve(this);
        (_box.BackgroundColor, _box.BorderColor) = palettes.ButtonColors(_category, DrawMode, Pressed);
    }
}

/// <summary>
/// Outlines the role card with its category accent in the active theme.
/// </summary>
internal sealed class GhostRoleCardPanel : PanelContainer
{
    private readonly GhostRoleMenuCategory _category;
    private readonly StyleBoxFlat _box = new() { BorderThickness = new Thickness(1) };

    public GhostRoleCardPanel(GhostRoleMenuCategory category)
    {
        _category = category;
        PanelOverride = _box;
        UpdateColors();
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();
        UpdateColors();
    }

    private void UpdateColors()
    {
        if (_box == null)
            return;

        var palettes = GhostRoleMenuPalettes.Resolve(this);
        var accent = palettes.Accent(_category);
        _box.BackgroundColor = Color.InterpolateBetween(palettes.Secondary.BackgroundDark, accent, 0.07f);
        _box.BorderColor = Color.InterpolateBetween(palettes.Secondary.Element, accent, 0.65f);
    }
}
