using System.Numerics;
using Content.Client.Stylesheets.Palette;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

internal sealed class WarpMenuButton : ContainerButton
{
    private readonly Color _accent;
    private readonly StyleBoxFlat _panel = new()
    {
        ContentMarginLeftOverride = 9,
        ContentMarginRightOverride = 9,
        ContentMarginTopOverride = 4,
        ContentMarginBottomOverride = 4,
    };
    private bool _selected;

    public WarpMenuButton(Color accent)
    {
        _accent = accent;
        StyleBoxOverride = _panel;
        UpdateColors();
    }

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

    private void UpdateColors()
    {
        var blend = DrawMode switch
        {
            DrawModeEnum.Pressed => 0.46f,
            DrawModeEnum.Hover => 0.34f,
            DrawModeEnum.Disabled => 0f,
            _ => _selected ? 0.37f : 0.14f,
        };
        _panel.BackgroundColor = Color.InterpolateBetween(Palettes.Navy.BackgroundDark, _accent, blend);
        _panel.BorderColor = _selected ? _accent : Color.InterpolateBetween(Palettes.Navy.Element, _accent, 0.32f);
        _panel.BorderThickness = new Thickness(2, 1, 1, 1);
    }
}

/// <summary>Theme-tinted disclosure arrow, without needing a font glyph or a raster icon.</summary>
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
        handle.DrawLine(points.Item1 * UIScale, points.Item2 * UIScale, Palettes.Gold.Text);
        handle.DrawLine(points.Item2 * UIScale, points.Item3 * UIScale, Palettes.Gold.Text);
    }
}
