using System.Globalization;
using Content.Client.Localizations;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Chat;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

public partial class ChatBox
{
    public static Func<ArrivalPortraitSnapshot, Color, Control>? ArrivalPortraitFactory { get; set; }

    private readonly IPrototypeManager _announcementPrototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IResourceCache _announcementResources = IoCManager.Resolve<IResourceCache>();
    private readonly DynamicLocalizationManager _announcementLocale = IoCManager.Resolve<DynamicLocalizationManager>();

    private void OnAnnouncementCultureChanged(CultureInfo previous, CultureInfo current)
    {
        Repopulate();
    }

    private void AddAnnouncementCard(ChatMessage message, ChatAnnouncement announcement)
    {
        var id = announcement.Preset ?? AnnouncementPresetPrototype.DefaultFor(announcement.Kind);
        _announcementPrototypes.TryIndex(id, out var preset);
        var accent = announcement.AccentOverride ?? preset?.Accent ?? Color.White;
        if (announcement.AccentOverride == null && message.MessageColorOverride is { } configuredColor)
        {
            if (announcement.Kind is AnnouncementKind.Custom or AnnouncementKind.Server or AnnouncementKind.Station)
                accent = configuredColor.WithAlpha(1f);
            else if (announcement.Kind == AnnouncementKind.Priority)
                accent = Color.InterpolateBetween(accent, configuredColor.WithAlpha(1f), 0.45f);
        }

        var badge = SingleLine(announcement.BadgeOverride ??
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
        formatted.PushColor(AnnouncementCardStyle.Badge(accent));
        var heading = hasHeading ? SingleLine(sender!) : badge;
        formatted.AddMarkupOrThrow($"[bold]{FormattedMessage.EscapeText(heading)}[/bold]");
        formatted.Pop();

        formatted.AddText("\n");
        formatted.PushColor(Color.FromHex("#E1E9F5"));
        AddAnnouncementBody(formatted, message);
        formatted.Pop();
        ResetCoalescing();
        Control? thumbnail = announcement.Thumbnail is { } sprite
            ? CreateAnnouncementThumbnail(sprite, accent)
            : announcement.ArrivalPortrait is { } snapshot ? ArrivalPortraitFactory?.Invoke(snapshot, accent) : null;
        var icon = GetAnnouncementIcon(preset?.ID ?? id.Id);
        Contents.AddCard(formatted, accent, hasHeading ? badge : null, thumbnail, icon, isCaptainArrival);

        static string SingleLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ');

        static FormattedMessage? GetFollowLink(string wrapped)
        {
            var end = wrapped.IndexOf("/]", StringComparison.Ordinal);
            return end >= 0 && FormattedMessage.TryFromMarkup(wrapped[..(end + 2)], out var link) ? link : null;
        }
    }

    /// <summary>
    /// Resolves the selected preset's emblem from bundled game assets, without sending it over the network.
    /// </summary>
    private Texture? GetAnnouncementIcon(string preset)
    {
        var path = preset switch
        {
            "Station" => "/Textures/Interface/VerbIcons/signal.svg.192dpi.png",
            "CentralCommand" => "/Textures/Interface/examine-star.png",
            "Event" => "/Textures/Interface/VerbIcons/clock.svg.192dpi.png",
            "Priority" => "/Textures/Interface/VerbIcons/smite.svg.192dpi.png",
            "Syndicate" => "/Textures/Interface/Misc/job_icons.rsi/Syndicate.png",
            "Silicon" => "/Textures/Interface/Misc/job_icons.rsi/StationAi.png",
            "Server" => "/Textures/Interface/VerbIcons/debug.svg.192dpi.png",
            _ => "/Textures/_Arcane/Interface/AdminMenu/announcement.png",
        };

        return _announcementResources.TryGetResource<TextureResource>(new ResPath(path), out var resource)
            ? resource.Texture
            : null;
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

    private PanelContainer CreateAnnouncementThumbnail(SpriteSpecifier sprite, Color accent)
    {
        var tile = new PanelContainer
        {
            MouseFilter = MouseFilterMode.Ignore,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.InterpolateBetween(Color.FromHex("#121823"), accent, 0.1f),
                BorderColor = Color.InterpolateBetween(Color.FromHex("#263448"), accent, 0.4f),
                BorderThickness = new Thickness(1),
            },
        };
        tile.AddChild(new TextureRect
        {
            Texture = _entManager.System<SpriteSystem>().Frame0(sprite),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(4),
            MouseFilter = MouseFilterMode.Ignore,
        });
        return tile;
    }

}
