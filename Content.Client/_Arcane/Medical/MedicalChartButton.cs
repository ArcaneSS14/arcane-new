using Content.Client._Arcane.PDA;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Medical;

/// <summary>
/// Applies the medical chart or PDA interior colors without changing native button input or focus behavior.
/// </summary>
public sealed class MedicalChartButton : Button
{
    private StyleBoxFlat? _chartStyle;
    private Color _bg = MedicalChartPalette.Button;
    private Color _bgHover = MedicalChartPalette.ButtonHover;
    private Color _bgSelected = MedicalChartPalette.ButtonSelected;
    private Color _bgDisabled = MedicalChartPalette.Panel;
    private Color _border = MedicalChartPalette.Divider;
    private Color _borderActive = MedicalChartPalette.Outline;
    private Color _fg = MedicalChartPalette.Text;
    private Color _fgActive = MedicalChartPalette.Accent;
    private Color _fgMuted = MedicalChartPalette.Muted;

    /// <summary>
    /// Configures this button with the fixed <see cref="MedicalChartPalette"/> dark medical chart colors.
    /// </summary>
    public void UseMedicalChartStyle()
    {
        _bg = MedicalChartPalette.Button;
        _bgHover = MedicalChartPalette.ButtonHover;
        _bgSelected = MedicalChartPalette.ButtonSelected;
        _bgDisabled = MedicalChartPalette.Panel;
        _border = MedicalChartPalette.Divider;
        _borderActive = MedicalChartPalette.Outline;
        _fg = MedicalChartPalette.Text;
        _fgActive = MedicalChartPalette.Accent;
        _fgMuted = MedicalChartPalette.Muted;

        EnsureStyleBox();
        DrawModeChanged();
    }

    /// <summary>
    /// Configures this button to match the active CRT PDA interior <paramref name="palette"/>.
    /// </summary>
    public void UsePdaPalette(in PdaInteriorPalette palette)
    {
        _bg = PdaInteriorTheme.GetSurfaceColor(palette, 0.55f);
        _bgHover = Color.InterpolateBetween(_bg, palette.Fg, 0.20f);
        _bgSelected = palette.NavActive;
        _bgDisabled = palette.PanelBg;
        _border = palette.ButtonBorder;
        _borderActive = palette.Fg;
        _fg = palette.Fg;
        _fgActive = palette.Fg;
        _fgMuted = palette.FgMuted;

        EnsureStyleBox();
        DrawModeChanged();
    }

    private void EnsureStyleBox()
    {
        if (_chartStyle != null)
            return;

        _chartStyle = new StyleBoxFlat();
        _chartStyle.SetContentMarginOverride(StyleBox.Margin.Horizontal, 12);
        _chartStyle.SetContentMarginOverride(StyleBox.Margin.Vertical, 4);
        StyleBoxOverride = _chartStyle;
        ModulateSelfOverride = Color.White;
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (_chartStyle is not { } style)
            return;

        var disabled = DrawMode == DrawModeEnum.Disabled;
        var active = !disabled && ToggleMode && Pressed;
        style.BackgroundColor = DrawMode switch
        {
            DrawModeEnum.Disabled => _bgDisabled,
            DrawModeEnum.Hover => _bgHover,
            _ when active => _bgSelected,
            _ => _bg,
        };
        style.BorderColor = active ? _borderActive : _border;
        style.BorderThickness = new Thickness(0, 0, 0, 2);
        Label.FontColorOverride = disabled
            ? _fgMuted
            : active ? _fgActive : _fg;
    }
}
