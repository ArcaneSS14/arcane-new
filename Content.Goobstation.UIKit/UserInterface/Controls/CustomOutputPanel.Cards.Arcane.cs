// Arcane-Start
using System.Text;
using Robust.Client.UserInterface.RichText;

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public sealed partial class CustomOutputPanel
{
    private int CardInsetX => GetCardInsetX(UIScale);
    private static int GetCardInsetX(float scale) => (int) MathF.Ceiling(9 * scale);
    private int CardInsetY => GetCardInsetY(UIScale);
    private static int GetCardInsetY(float scale) => (int) MathF.Ceiling(6 * scale);
    private int CardGap => (int) MathF.Ceiling(4 * UIScale);
    private int PortraitSize => (int) MathF.Ceiling(46 * UIScale);
    private float BadgeScale => UIScale * 0.8f;

    /// <summary>
    /// Adds a decorated entry to the same layout, scrollback and selection as ordinary output.
    /// </summary>
    public void AddCard(FormattedMessage message, Color accent, string? rightBadge = null, Control? portrait = null)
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

        entry.CardPortraitIndent = entry.CardPortrait != null && width >= 145 * UIScale
            ? PortraitSize + CardInsetX
            : 0;
        var textWidth = Math.Max(1f, width - 2 * CardInsetX - entry.CardPortraitIndent);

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
        entry.Height = Math.Max(entry.Height + entry.CardBadgeRowHeight, entry.CardPortraitIndent == 0 ? 0 : PortraitSize)
            + 2 * CardInsetY + CardGap;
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
        box.Left += insetX + entry.CardPortraitIndent;
        box.Right = Math.Max(box.Left, box.Right - insetX);
        return (box, offset + GetCardInsetY(scale) + entry.CardBadgeRowHeight);
    }

    private void DrawCard(DrawingHandleScreen handle, Font font, UIBox2 contentBox, float offset,
        in CustomRichTextEntry entry, Color accent)
    {
        var width = Math.Max(0, contentBox.Width);
        if (width <= 0)
            return;

        var box = UIBox2.FromDimensions(contentBox.Left, contentBox.Top + offset, width, Math.Max(0, entry.Height - CardGap));
        handle.DrawRect(box, AnnouncementCardStyle.Background(accent));
        handle.DrawRect(box, AnnouncementCardStyle.Border(accent), filled: false);

        if (entry.CardRightBadge is { } badge && entry.CardBadgeWidth > 0)
        {
            var textLeft = ResolveEntryTextLayout(contentBox, offset, entry, UIScale).Box.Left;
            var textRight = contentBox.Right - CardInsetX;
            var baseline = new Vector2(Math.Max(textLeft, textRight - entry.CardBadgeWidth),
                box.Top + CardInsetY + font.GetAscent(BadgeScale));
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

        portrait.Visible = entry.CardPortraitIndent != 0;
        if (!portrait.Visible)
            return;

        var size = new Vector2(PortraitSize / UIScale);
        if (!portrait.IsMeasureValid)
            portrait.Measure(size);
        var position = new Vector2((box.Left + CardInsetX) / UIScale, (box.Top + CardInsetY) / UIScale);
        portrait.Arrange(UIBox2.FromDimensions(position, size));
    }
}
// Arcane-End
