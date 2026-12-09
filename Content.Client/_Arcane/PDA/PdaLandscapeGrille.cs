using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client._Arcane.PDA;

/// <summary>
/// Draws the perforated speaker inset in the handset bezel without adding a separate texture.
/// </summary>
public sealed class PdaLandscapeGrille : Control
{
    private static readonly Color Inset = Color.FromHex("#16191E");
    private static readonly Color Lip = new(1f, 1f, 1f, 0.21f);

    public PdaLandscapeGrille()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = UIScale;
        for (var y = 0; y < 5; y++)
        {
            var top = (5 + y * 6) * scale;
            var slot = new UIBox2(2 * scale, top, PixelWidth - 2 * scale, top + 3 * scale);
            handle.DrawRect(slot, Inset);
            handle.DrawRect(new UIBox2(slot.Left, slot.Bottom, slot.Right, slot.Bottom + scale), Lip);
        }
    }
}
