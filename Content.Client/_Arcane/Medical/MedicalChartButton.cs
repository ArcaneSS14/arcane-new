using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Medical;

/// <summary>
/// Applies the medical chart colors without changing native button input or focus behavior.
/// </summary>
public sealed class MedicalChartButton : Button
{
    private StyleBoxFlat? _chartStyle;

    public void UseMedicalChartStyle()
    {
        _chartStyle = new StyleBoxFlat();
        _chartStyle.SetContentMarginOverride(StyleBox.Margin.Horizontal, 12);
        _chartStyle.SetContentMarginOverride(StyleBox.Margin.Vertical, 4);
        StyleBoxOverride = _chartStyle;
        ModulateSelfOverride = Color.White;
        DrawModeChanged();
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
            DrawModeEnum.Disabled => MedicalChartPalette.Panel,
            DrawModeEnum.Hover => MedicalChartPalette.ButtonHover,
            _ when active => MedicalChartPalette.ButtonSelected,
            _ => MedicalChartPalette.Button,
        };
        style.BorderColor = active ? MedicalChartPalette.Outline : MedicalChartPalette.Divider;
        style.BorderThickness = new Thickness(0, 0, 0, 2);
        Label.FontColorOverride = disabled
            ? MedicalChartPalette.Muted
            : active ? MedicalChartPalette.Accent : MedicalChartPalette.Text;
    }
}
