using System.Text;
using Robust.Client.UserInterface.RichText;

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public sealed partial class CustomOutputPanel
{
    private const int MaxHeaderStripes = 48;
    private readonly Vector2[] _headerStripeVertices = new Vector2[MaxHeaderStripes * 18];

    private int CardInsetX => GetCardInsetX(UIScale);
    private static int GetCardInsetX(float scale) => (int) MathF.Ceiling(9 * scale);
    private static int GetCardInsetY(float scale, bool urgent) => (int) MathF.Ceiling((urgent ? 10 : 8) * scale);
    private int CardGap => (int) MathF.Ceiling(4 * UIScale);
    private float BadgeScale => UIScale * 0.8f;

    /// <summary>
    /// Adds a decorated entry to the same layout, scrollback and selection as ordinary output.
    /// </summary>
    public void AddCard(FormattedMessage message, Color accent, string? rightBadge = null, Control? portrait = null,
        Texture? icon = null, bool emphasizePortrait = false, bool urgent = false, bool frameIcon = true)
    {
        if (portrait != null)
        {
            portrait.Visible = false;
            AddChild(portrait);
        }

        var entry = new CustomRichTextEntry(message, this, _tagManager, _entManager, tagsAllowed: null)
        {
            CardAccent = accent,
            CardRightBadge = rightBadge,
            CardPortrait = portrait,
            CardIcon = icon,
            CardEmphasizePortrait = emphasizePortrait,
            CardUrgent = urgent,
            CardFrameIcon = frameIcon,
        };
        AppendEntry(entry);
    }

    private void MeasureOutputEntry(ref CustomRichTextEntry entry, Font font, float width)
    {
        if (entry.CardAccent == null)
        {
            entry.Update(_tagManager, font, width, UIScale);
            return;
        }

        var portraitSize = width < 165 * UIScale ? 38 : entry.CardEmphasizePortrait ? 58 : 46;
        entry.CardMediaSize = entry.CardPortrait != null && width >= 132 * UIScale
            ? (int) MathF.Ceiling(portraitSize * UIScale)
            : 0;
        var iconSize = entry.CardIcon != null && width >= 108 * UIScale
            ? (int) MathF.Ceiling(22 * UIScale)
            : 0;
        var mediaWidth = entry.CardMediaSize == 0 ? iconSize : entry.CardMediaSize;
        entry.CardMediaIndent = mediaWidth > 0 ? mediaWidth + CardInsetX : 0;
        var textWidth = Math.Max(1f, width - 2 * CardInsetX - entry.CardMediaIndent);

        entry.CardBadgeWidth = 0;
        entry.CardBadgeRowHeight = 0;
        entry.CardHeaderReservation = 0;
        if (entry.CardRightBadge is { } badge)
        {
            foreach (var rune in badge.EnumerateRunes())
            {
                if (font.TryGetCharMetrics(rune, BadgeScale, out var metrics))
                    entry.CardBadgeWidth += metrics.Advance;
            }

            // On narrow layouts put the badge on its own row instead of crushing the title.
            if (textWidth - entry.CardBadgeWidth - CardInsetX < 90 * UIScale)
                entry.CardBadgeRowHeight = font.GetLineHeight(UIScale);
            else
                entry.CardHeaderReservation = entry.CardBadgeWidth + CardInsetX;
        }

        entry.Update(_tagManager, font, textWidth, UIScale);
        var insetY = GetCardInsetY(UIScale, entry.CardUrgent);
        entry.Height += entry.CardBadgeRowHeight + 2 * insetY + CardGap;
        if (entry.CardMediaSize > 0)
        {
            var portraitBottom = GetBandHeight(font, entry) + 2 * insetY + entry.CardMediaSize + CardGap;
            entry.Height = Math.Max(entry.Height, portraitBottom);
        }
    }

    /// <summary>
    /// Resolves the text origin in card space for rendering and selection.
    /// </summary>
    internal static (UIBox2 Box, float Offset) ResolveEntryTextLayout(UIBox2 box, float offset,
        in CustomRichTextEntry entry, float scale)
    {
        if (entry.CardAccent == null)
            return (box, offset);

        var insetX = GetCardInsetX(scale);
        box.Left += insetX + entry.CardMediaIndent;
        box.Right = Math.Max(box.Left, box.Right - insetX);
        return (box, offset + GetCardInsetY(scale, entry.CardUrgent) + entry.CardBadgeRowHeight);
    }

    private int GetBandHeight(Font font, in CustomRichTextEntry entry)
    {
        var heading = entry.CardHeaderHeight > 0 ? entry.CardHeaderHeight : font.GetLineHeight(UIScale);
        return GetCardInsetY(UIScale, entry.CardUrgent) + entry.CardBadgeRowHeight + heading
            + (int) MathF.Ceiling(2 * UIScale);
    }

    private void DrawCard(DrawingHandleScreen handle, Font font, UIBox2 contentBox, float offset,
        in CustomRichTextEntry entry, Color accent)
    {
        var width = Math.Max(0, contentBox.Width);
        if (width <= 0)
            return;

        var box = UIBox2.FromDimensions(contentBox.Left, contentBox.Top + offset, width, Math.Max(0, entry.Height - CardGap));
        var insetY = GetCardInsetY(UIScale, entry.CardUrgent);
        var border = AnnouncementCardStyle.Border(accent, entry.CardUrgent);
        var bandHeight = Math.Min(box.Height, GetBandHeight(font, entry));
        var band = UIBox2.FromDimensions(box.Left, box.Top, box.Width, bandHeight);
        handle.DrawRect(box, AnnouncementCardStyle.Header(accent, entry.CardUrgent));
        DrawHeaderStripes(handle, band, AnnouncementCardStyle.Stripe(accent, entry.CardUrgent));

        // The text sits on a solid inset rather than on the colored pattern.
        var bodyInset = MathF.Ceiling(3 * UIScale);
        if (box.Width > 2 * bodyInset && box.Bottom - band.Bottom > bodyInset)
        {
            var body = new UIBox2(box.Left + bodyInset, band.Bottom, box.Right - bodyInset, box.Bottom - bodyInset);
            handle.DrawRect(body, AnnouncementCardStyle.Background(accent));
        }
        handle.DrawRect(box, border, filled: false);

        if (entry.CardMediaSize == 0 && entry.CardIcon is { } icon && entry.CardMediaIndent > 0)
        {
            var tileSize = entry.CardMediaIndent - CardInsetX;
            var top = box.Top + Math.Max(0, (bandHeight - tileSize) / 2);
            var tile = UIBox2.FromDimensions(box.Left + CardInsetX, top, tileSize, tileSize);
            if (entry.CardFrameIcon)
            {
                handle.DrawRect(tile, AnnouncementCardStyle.IconBackground(accent));
                handle.DrawRect(tile, AnnouncementCardStyle.IconBorder(accent), filled: false);
            }
            var pad = 3 * UIScale;
            var iconBox = new UIBox2(tile.Left + pad, tile.Top + pad, tile.Right - pad, tile.Bottom - pad);
            handle.DrawTextureRect(icon, iconBox);
        }

        if (entry.CardRightBadge is { } badge && entry.CardBadgeWidth > 0)
        {
            var textLeft = ResolveEntryTextLayout(contentBox, offset, entry, UIScale).Box.Left;
            var textRight = contentBox.Right - CardInsetX;
            var baseline = new Vector2(Math.Max(textLeft, textRight - entry.CardBadgeWidth),
                box.Top + insetY + font.GetAscent(BadgeScale));
            var color = AnnouncementCardStyle.Badge(accent);
            foreach (var rune in badge.EnumerateRunes())
            {
                if (!font.TryGetCharMetrics(rune, BadgeScale, out var metrics) || baseline.X + metrics.Advance > textRight)
                    break;
                baseline.X += font.DrawChar(handle, rune, baseline, BadgeScale, color);
            }
        }

        if (entry.CardPortrait is not { } portrait)
            return;

        portrait.Visible = entry.CardMediaSize != 0;
        if (!portrait.Visible)
            return;

        var size = new Vector2(entry.CardMediaSize / UIScale);
        if (!portrait.IsMeasureValid)
            portrait.Measure(size);
        var position = new Vector2((box.Left + CardInsetX) / UIScale, (band.Bottom + insetY) / UIScale);
        portrait.Arrange(UIBox2.FromDimensions(position, size));
    }

    /// <summary>
    /// Draws the diagonal bands in a single batch, clamped to the heading's edges.
    /// </summary>
    private void DrawHeaderStripes(DrawingHandleScreen handle, UIBox2 box, Color color)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return;

        var step = Math.Max(20 * UIScale, (box.Width + box.Height) / (MaxHeaderStripes - 1));
        var half = step * 0.5f;
        var vertices = _headerStripeVertices.AsSpan();
        var count = 0;

        for (var i = 0; i < MaxHeaderStripes; i++)
        {
            var x = box.Left + i * step;
            if (x >= box.Right + box.Height)
                break;

            // Split at the two edge intersections so clipping preserves the diagonal slope.
            var from = Math.Clamp(x - box.Right, 0, box.Height);
            var to = Math.Clamp(x + half - box.Left, 0, box.Height);
            var right = Math.Clamp(x + half - box.Right, from, to);
            var left = Math.Clamp(x - box.Left, from, to);
            var first = Math.Min(right, left);
            var second = Math.Max(right, left);
            AppendStripeSlice(vertices, ref count, box, x, half, from, first);
            AppendStripeSlice(vertices, ref count, box, x, half, first, second);
            AppendStripeSlice(vertices, ref count, box, x, half, second, to);
        }

        if (count > 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, vertices[..count], color);
    }

    private static void AppendStripeSlice(Span<Vector2> vertices, ref int count, UIBox2 box, float x,
        float width, float top, float bottom)
    {
        if (bottom <= top)
            return;

        var a = new Vector2(Math.Clamp(x - top, box.Left, box.Right), box.Top + top);
        var b = new Vector2(Math.Clamp(x + width - top, box.Left, box.Right), box.Top + top);
        var c = new Vector2(Math.Clamp(x + width - bottom, box.Left, box.Right), box.Top + bottom);
        var d = new Vector2(Math.Clamp(x - bottom, box.Left, box.Right), box.Top + bottom);
        vertices[count++] = a;
        vertices[count++] = b;
        vertices[count++] = c;
        vertices[count++] = a;
        vertices[count++] = c;
        vertices[count++] = d;
    }
}
