using Robust.Shared.Utility;

namespace Content.Shared.Chat;

/// <summary>
/// Formats a plain chat announcement with independent heading and body colors.
/// </summary>
public static class CompactAnnouncementText
{
    public static string Format(string? heading, string body, Color headingColor, Color bodyColor)
    {
        var text = $"[color={bodyColor.WithAlpha(1f).ToHex()}]{FormattedMessage.EscapeText(body)}[/color]";
        if (string.IsNullOrWhiteSpace(heading))
            return text;

        var title = FormattedMessage.EscapeText(heading.Replace('\r', ' ').Replace('\n', ' '));
        return $"[color={headingColor.WithAlpha(1f).ToHex()}][font size=14][bold]{title}[/bold][/font][/color]\n{text}";
    }
}
