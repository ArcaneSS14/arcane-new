using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.PDA;

/// <summary>
/// Renders the PDA shell's themed patch upright or rotated without transforming its interactive controls.
/// </summary>
public sealed class PdaCasePanel : PanelContainer
{
    internal bool QuarterTurn { get; set; }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (!QuarterTurn)
        {
            base.Draw(handle);
            return;
        }

        var style = GetStyleBox();
        if (style == null)
            return;

        var original = handle.GetTransform();
        var rotate = new Matrix3x2(0, -1, 1, 0, 0, PixelHeight);
        handle.SetTransform(rotate * original);
        try
        {
            style.Draw(handle, new UIBox2(0, 0, PixelHeight, PixelWidth), UIScale);
        }
        finally
        {
            handle.SetTransform(original);
        }
    }
}
