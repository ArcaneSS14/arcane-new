using System.Globalization;
using Content.Arcane.Common.CCVar;
using Content.Client._Arcane.Chat.UI;
using Content.Client.Localizations;
using Content.Shared.Chat;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

public partial class ChatBox
{
    public static Func<ArrivalPortraitSnapshot, Color, bool, Control>? ArrivalPortraitFactory { get; set; }

    private readonly IPrototypeManager _announcementPrototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IResourceCache _announcementResources = IoCManager.Resolve<IResourceCache>();
    private readonly DynamicLocalizationManager _announcementLocale = IoCManager.Resolve<DynamicLocalizationManager>();

    private void OnAnnouncementCultureChanged(CultureInfo previous, CultureInfo current)
    {
        Repopulate();
    }

    private void AddAnnouncementCard(ChatMessage message, ChatAnnouncement announcement)
    {
        var urgent = announcement.Kind is AnnouncementKind.StationAlert or AnnouncementKind.Evacuation;
        var id = announcement.Preset ?? AnnouncementPresetPrototype.DefaultFor(announcement.Kind);
        _announcementPrototypes.TryIndex(id, out var preset);
        var accent = announcement.AccentOverride ?? preset?.Accent ?? Color.White;
        if (announcement.AccentOverride == null && message.MessageColorOverride is { } configuredColor)
        {
            if (urgent || announcement.Kind is AnnouncementKind.Custom or AnnouncementKind.Server or AnnouncementKind.Station)
                accent = configuredColor.WithAlpha(1f);
            else if (announcement.Kind == AnnouncementKind.Priority)
                accent = Color.InterpolateBetween(accent, configuredColor.WithAlpha(1f), 0.45f);
        }

        var badge = AnnouncementCardPresentation.SingleLine(announcement.BadgeOverride ??
            (preset == null ? string.Empty : Loc.GetString(preset.Badge).ToUpperInvariant()));
        var isCaptainArrival = announcement.ArrivalPortrait is { } arrival && arrival.Job.Id == "Captain";
        var sender = announcement.Sender;
        if (announcement.SenderLocId is { } sourceKey && Loc.TryGetString(sourceKey, out var translatedSource))
            sender = translatedSource;
        else if (sender == null && announcement.Kind == AnnouncementKind.CentralCommand)
            sender = Loc.GetString("chat-manager-sender-announcement");

        if (isCaptainArrival)
            sender = Loc.GetString("arcane-chat-announcement-captain-arrival");

        var formatted = new FormattedMessage();
        // Keep the existing per-recipient staff follow link, if the chat manager supplied one.
        if (message.WrappedMessage.StartsWith("[cmdlink=", StringComparison.Ordinal)
            && GetFollowLink(message.WrappedMessage) is { } follow)
        {
            formatted.AddMessage(follow);
            formatted.AddText(" ");
        }

        var hasHeading = !string.IsNullOrWhiteSpace(sender);
        AnnouncementCardPresentation.AddHeading(formatted, hasHeading ? sender! : badge, accent, urgent);
        formatted.PushColor(AnnouncementCardPresentation.BodyColor);
        AddAnnouncementBody(formatted, message);
        formatted.Pop();
        ResetCoalescing();
        var picked = announcement.IconMode != AnnouncementIconMode.None && announcement.Thumbnail is { } sprite
            ? _entManager.System<SpriteSystem>().Frame0(sprite)
            : null;
        var stock = announcement.IconMode != AnnouncementIconMode.None
            ? AnnouncementCardPresentation.GetIcon(_announcementResources, preset?.ID ?? id.Id)
            : null;
        var frameIcon = announcement.FrameIcon ?? _cfg.GetCVar(ArcaneCVars.AnnouncementIconFrames);
        var (thumbnail, icon, large) = AnnouncementCardPresentation.ResolveMedia(announcement.IconMode, picked, stock, accent, frameIcon);
        if (announcement.IconMode == AnnouncementIconMode.Default && picked == null && announcement.ArrivalPortrait is { } snapshot)
        {
            thumbnail = ArrivalPortraitFactory?.Invoke(snapshot, accent, frameIcon);
            large = isCaptainArrival;
        }

        Contents.AddCard(formatted, accent, hasHeading && !urgent ? badge : null, thumbnail, icon, large, urgent, frameIcon);

        static FormattedMessage? GetFollowLink(string wrapped)
        {
            var end = wrapped.IndexOf("/]", StringComparison.Ordinal);
            return end >= 0 && FormattedMessage.TryFromMarkup(wrapped[..(end + 2)], out var link) ? link : null;
        }
    }

    /// <summary>
    /// Copies the processed body text and its highlight colors, without the legacy heading or markup actions.
    /// </summary>
    private static void AddAnnouncementBody(FormattedMessage target, ChatMessage message)
    {
        if (!message.WrappedMessage.Contains("[color=", StringComparison.Ordinal)
            || !FormattedMessage.TryFromMarkup(message.WrappedMessage, out var wrapped))
        {
            target.AddText(message.Message);
            return;
        }

        // Match the exact body at the end of the wrapper, regardless of the localized heading.
        var visible = wrapped.ToString();
        if (!visible.EndsWith(message.Message, StringComparison.Ordinal))
        {
            target.AddText(message.Message);
            return;
        }

        var prefixLength = visible.Length - message.Message.Length;
        var colors = new Stack<Color?>();
        foreach (var node in wrapped)
        {
            if (node.Name == "color")
            {
                if (node.Closing)
                    colors.TryPop(out _);
                else
                    colors.Push(node.Value.ColorValue);

                continue;
            }

            if (node.Name != null || !node.Value.TryGetString(out var text))
                continue;

            if (prefixLength >= text.Length)
            {
                prefixLength -= text.Length;
                continue;
            }

            var color = colors.TryPeek(out var activeColor) ? activeColor : null;
            if (color is { } highlight)
                target.PushColor(highlight);

            target.AddText(text[prefixLength..]);
            prefixLength = 0;

            if (color != null)
                target.Pop();
        }
    }
}
