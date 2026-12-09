// Arcane-Start
using Robust.Client.UserInterface.RichText;

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public sealed partial class CustomOutputPanel
{
    private int CardInsetX => (int) MathF.Ceiling(9 * UIScale);
    private int CardInsetY => (int) MathF.Ceiling(6 * UIScale);
    private int CardGap => (int) MathF.Ceiling(4 * UIScale);

    /// <summary>
    /// Adds a decorated entry to the same layout, scrollback and selection as ordinary output.
    /// </summary>
    public void AddCard(FormattedMessage message, Color accent)
    {
        var entry = new CustomRichTextEntry(message, this, _tagManager, _entManager, tagsAllowed: null)
        {
            CardAccent = accent,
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

        entry.Update(_tagManager, font, Math.Max(1f, width - 2 * CardInsetX), UIScale);
        entry.Height += 2 * CardInsetY + CardGap;
    }

    private UIBox2 CardTextBox(UIBox2 box)
    {
        box.Left += CardInsetX;
        box.Right = Math.Max(box.Left, box.Right - CardInsetX);
        return box;
    }

    private void DrawCardBackdrop(DrawingHandleScreen handle, UIBox2 contentBox, float offset, int height, Color accent)
    {
        var width = Math.Max(0, contentBox.Width);
        if (width <= 0)
            return;

        var box = UIBox2.FromDimensions(contentBox.Left, contentBox.Top + offset, width, Math.Max(0, height - CardGap));
        handle.DrawRect(box, Color.InterpolateBetween(Color.FromHex("#171D29"), accent, 0.13f));
        handle.DrawRect(box, Color.InterpolateBetween(Color.FromHex("#263448"), accent, 0.53f), filled: false);
    }
}
// Arcane-End
