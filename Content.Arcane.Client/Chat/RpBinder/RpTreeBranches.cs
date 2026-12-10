using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Chat.RpBinder;

/// <summary>
/// Draws tree connectors without relying on glyph coverage in the HUD font.
/// </summary>
internal sealed class RpTreeBranches : Control
{
    private const float Step = 13;
    private static readonly Color Ink = new(0.42f, 0.46f, 0.60f);
    private readonly string _segments;

    public RpTreeBranches(string segments)
    {
        _segments = segments;
        SetWidth = Step * segments.Length;
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var step = Step * UIScale;
        var center = PixelHeight / 2f;
        for (var i = 0; i < _segments.Length; i++)
        {
            var segment = _segments[i];
            if (segment == ' ')
                continue;

            var column = MathF.Floor(step * (i + 0.5f));
            var bottom = segment == 'L' ? center : PixelHeight;
            handle.DrawLine(new Vector2(column, 0), new Vector2(column, bottom), Ink);
            if (segment is 'L' or 'T')
                handle.DrawLine(new Vector2(column, center), new Vector2(step * (i + 1), center), Ink);
        }
    }
}
