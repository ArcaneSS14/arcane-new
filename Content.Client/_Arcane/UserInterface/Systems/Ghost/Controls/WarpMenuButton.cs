using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

/// <summary>
/// Uses the active theme for selection and pointer feedback without changing the card layout.
/// </summary>
internal sealed class WarpMenuButton : ContainerButton
{
    private readonly GhostWarpAccent _accent;
    private readonly StyleBoxFlat _panel = new()
    {
        ContentMarginLeftOverride = 9,
        ContentMarginRightOverride = 9,
        ContentMarginTopOverride = 4,
        ContentMarginBottomOverride = 4,
    };
    private bool _selected;

    public WarpMenuButton(GhostWarpAccent accent)
    {
        _accent = accent;
        StyleBoxOverride = _panel;
        UpdateColors();
    }

    /// <summary>
    /// Keeps the active category highlighted independently of the pointer state.
    /// </summary>
    public void SetSelected(bool selected)
    {
        _selected = selected;
        UpdateColors();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (StyleBoxOverride == _panel && _panel != null)
            UpdateColors();
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();
        if (StyleBoxOverride == _panel && _panel != null)
            UpdateColors();
    }

    private void UpdateColors()
    {
        var palettes = GhostWarpPalettes.Resolve(this);
        var accent = _accent.Resolve(palettes);
        var blend = DrawMode switch
        {
            DrawModeEnum.Pressed => 0.46f,
            DrawModeEnum.Hover => 0.34f,
            DrawModeEnum.Disabled => 0f,
            _ => _selected ? 0.37f : 0.14f,
        };
        _panel.BackgroundColor = Color.InterpolateBetween(palettes.Primary.BackgroundDark, accent, blend);
        _panel.BorderColor = _selected ? accent : Color.InterpolateBetween(palettes.Primary.Element, accent, 0.32f);
        _panel.BorderThickness = new Thickness(2, 1, 1, 1);
    }
}

/// <summary>
/// Theme-tinted disclosure arrow, without needing a font glyph or a raster icon.
/// </summary>
internal sealed class WarpChevron : Control
{
    public bool Expanded { get; set; }

    public WarpChevron()
    {
        MinSize = new Vector2(12);
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var points = Expanded
            ? (new Vector2(2, 4), new Vector2(6, 8), new Vector2(10, 4))
            : (new Vector2(4, 2), new Vector2(8, 6), new Vector2(4, 10));
        var color = GhostWarpPalettes.Resolve(this).Highlight.Text;
        handle.DrawLine(points.Item1 * UIScale, points.Item2 * UIScale, color);
        handle.DrawLine(points.Item2 * UIScale, points.Item3 * UIScale, color);
    }
}
