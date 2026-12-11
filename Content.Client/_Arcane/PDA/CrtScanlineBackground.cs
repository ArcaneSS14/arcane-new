using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Arcane.PDA;

/// <summary>
/// CRT-style alternating horizontal scanlines (one pixel light, one pixel dark).
/// </summary>
public sealed class CrtScanlineBackground : Control
{
    /// <summary>
    /// Color used for even scanline rows.
    /// </summary>
    public Color LightLine { get; set; } = Color.FromHex("#2E2E34");

    /// <summary>
    /// Base background fill color and odd scanline row color.
    /// </summary>
    public Color DarkLine { get; set; } = Color.FromHex("#1A1A1E");

    /// <summary>
    /// Initializes a non-interactive scanline background control.
    /// </summary>
    public CrtScanlineBackground()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (PixelWidth <= 0 || PixelHeight <= 0)
            return;

        // Fill once with the dark line color, then draw even scanline stripes at step 2 to halve draw calls.
        handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), DarkLine);

        for (var y = 0; y < PixelHeight; y += 2)
        {
            handle.DrawRect(new UIBox2(0, y, PixelWidth, y + 1), LightLine);
        }
    }
}
