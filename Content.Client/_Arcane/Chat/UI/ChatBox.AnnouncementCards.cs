using System.Globalization;
using Content.Client._Arcane.Chat.UI;
using Content.Client.Localizations;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

public partial class ChatBox
{
    private readonly DynamicLocalizationManager _announcementLocale = IoCManager.Resolve<DynamicLocalizationManager>();

    private void OnAnnouncementCultureChanged(CultureInfo previous, CultureInfo current)
    {
        Repopulate();
    }

    private void AddAnnouncementCard(ChatMessage message, ChatAnnouncement announcement)
    {
        var (category, hex) = announcement.Kind switch
        {
            AnnouncementKind.CentralCommand => ("centcom", "#E0C06F"),
            AnnouncementKind.Event => ("event", "#94CF94"),
            AnnouncementKind.Priority => ("priority", "#FFA088"),
            AnnouncementKind.Syndicate => ("syndicate", "#F28C96"),
            AnnouncementKind.Silicon => ("silicon", "#83D7CF"),
            AnnouncementKind.Custom => ("custom", "#CAA8EF"),
            AnnouncementKind.Server => ("server", "#A9BBEC"),
            _ => ("station", "#8CB9FA"),
        };

        var accent = Color.FromHex(hex);
        if (message.MessageColorOverride is { } configuredColor)
        {
            if (announcement.Kind is AnnouncementKind.Custom or AnnouncementKind.Server)
                accent = configuredColor.WithAlpha(1);
            else if (announcement.Kind == AnnouncementKind.Priority)
                accent = Color.InterpolateBetween(accent, configuredColor.WithAlpha(1), 0.45f);
        }
        var badge = Loc.GetString($"arcane-chat-announcement-{category}");
        var sender = announcement.Sender;
        if (announcement.SenderLocId is { } sourceKey && Loc.TryGetString(sourceKey, out var translatedSource))
            sender = translatedSource;
        else if (sender == null && announcement.Kind == AnnouncementKind.CentralCommand)
            sender = Loc.GetString("chat-manager-sender-announcement");

        var formatted = new FormattedMessage();
        // Keep the existing per-recipient staff follow link, if the chat manager supplied one.
        if (message.WrappedMessage.StartsWith("[cmdlink=", StringComparison.Ordinal)
            && GetFollowLink(message.WrappedMessage) is { } follow)
        {
            formatted.AddMessage(follow);
            formatted.AddText(" ");
        }

        var hasHeading = !string.IsNullOrWhiteSpace(sender) && !string.Equals(sender, badge, StringComparison.OrdinalIgnoreCase);
        var badgeText = badge.ToUpperInvariant();
        if (hasHeading)
        {
            formatted.PushColor(Color.FromHex("#F2F5FB"));
            formatted.AddMarkupOrThrow($"[bold]{FormattedMessage.EscapeText(sender!)}[/bold]");
            formatted.Pop();
        }
        else
        {
            formatted.PushColor(Color.InterpolateBetween(accent, Color.White, 0.42f));
            formatted.AddMarkupOrThrow($"[font size=10][bold]{FormattedMessage.EscapeText(badgeText)}[/bold][/font]");
            formatted.Pop();
        }

        formatted.AddText("\n");
        formatted.PushColor(Color.FromHex("#E1E9F5"));
        formatted.AddText(message.Message);
        formatted.Pop();
        ResetCoalescing();
        var portrait = announcement.ArrivalPortrait is { } arrival
            ? new ArrivalAnnouncementPortrait(arrival, accent)
            : null;
        Contents.AddCard(formatted, accent, hasHeading ? badgeText : null, portrait);

        static FormattedMessage? GetFollowLink(string wrapped)
        {
            var end = wrapped.IndexOf("/]", StringComparison.Ordinal);
            return end >= 0 && FormattedMessage.TryFromMarkup(wrapped[..(end + 2)], out var link) ? link : null;
        }
    }
}
