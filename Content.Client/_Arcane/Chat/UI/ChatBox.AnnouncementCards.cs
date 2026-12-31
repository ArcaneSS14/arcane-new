using System.Globalization;
using Content.Arcane.Common.CCVar;
using Content.Client._Arcane.Chat.UI;
using Content.Client.Localizations;
using Content.Client.Roles;
using Content.Shared.Chat;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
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
        _controller.UpdateSelectedChannel(this);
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
            if (urgent || announcement.Kind is AnnouncementKind.Custom or AnnouncementKind.Server
                or AnnouncementKind.Station or AnnouncementKind.Event)
                accent = configuredColor.WithAlpha(1f);
            else if (announcement.Kind == AnnouncementKind.Priority)
                accent = Color.InterpolateBetween(accent, configuredColor.WithAlpha(1f), 0.45f);
        }

        var badgeText = preset == null ? string.Empty : Loc.GetString(preset.Badge);
        var sender = announcement.Sender;
        if (announcement.AlertHeading is { } alert && _announcementPrototypes.TryIndex(alert.Level, out var level))
            sender = Loc.GetString("arcane-chat-station-alert-heading", ("station", alert.StationName), ("level", level.LocalizedName));
        else if (announcement.SenderLocId is { } sourceKey && Loc.TryGetString(sourceKey, out var translatedSource))
            sender = translatedSource;
        else if (sender == null && announcement.Kind == AnnouncementKind.CentralCommand)
            sender = Loc.GetString("chat-manager-sender-announcement");

        JobIconPrototype? arrivalIcon = null;
        if (announcement.ArrivalPortrait is { } arrival && _announcementPrototypes.TryIndex(arrival.Job, out var job))
        {
            var department = ResolveArrivalDepartment(job);
            var isCaptain = arrival.Job.Id == "Captain";
            if (department != null)
            {
                badgeText = Loc.GetString(department.Name);
                if (!isCaptain && announcement.AccentOverride == null)
                    accent = department.ID == "Silicon" ? SiliconArrivalAccent : department.Color.WithAlpha(1f);
            }

            var jobName = arrival.AlternateTitle is { } titleId
                          && job.AlternateTitles.Contains(titleId)
                          && _announcementPrototypes.TryIndex(titleId, out var title)
                ? title.LocalizedName(arrival.Gender)
                : job.LocalizedName;
            sender = isCaptain
                ? Loc.GetString("arcane-chat-announcement-captain-arrival")
                : Loc.GetString("arcane-chat-announcement-role-arrival", ("job", jobName));
            _announcementPrototypes.TryIndex(job.Icon, out arrivalIcon);
        }

        var badge = AnnouncementCardPresentation.SingleLine(announcement.BadgeOverride ?? badgeText.ToUpperInvariant());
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
        var frameIcon = announcement.FrameIcon ?? _cfg.GetCVar(ArcaneCVars.AnnouncementIconFrames);
        var allowBoth = announcement.IconMode == AnnouncementIconMode.Independent;
        var picked = announcement.IconMode != AnnouncementIconMode.None ? ResolveIcon(announcement.Thumbnail) : null;
        var stock = announcement.IconMode != AnnouncementIconMode.None && !allowBoth
            ? AnnouncementCardPresentation.GetIcon(_announcementResources, preset?.ID ?? id.Id)
            : null;

        var (thumbnail, icon, large) = allowBoth
            ? (picked == null ? null : AnnouncementCardPresentation.CreateThumbnail(picked, accent, frameIcon),
                ResolveIcon(announcement.SmallThumbnail), true)
            : AnnouncementCardPresentation.ResolveMedia(announcement.IconMode, picked, stock, accent, frameIcon);

        if (announcement.IconMode == AnnouncementIconMode.Default && picked == null && announcement.ArrivalPortrait is { } snapshot)
        {
            thumbnail = ArrivalPortraitFactory?.Invoke(snapshot, accent, frameIcon);
            icon = ResolveIcon(arrivalIcon?.Icon) ?? stock;
            allowBoth = true;
            large = true;
        }

        Contents.AddCard(formatted, accent, hasHeading && !urgent ? badge : null, thumbnail, icon, large, urgent, frameIcon, allowBoth);

        Robust.Client.Graphics.Texture? ResolveIcon(SpriteSpecifier? sprite) =>
            sprite == null ? null : _entManager.System<SpriteSystem>().Frame0(sprite);

        static FormattedMessage? GetFollowLink(string wrapped)
        {
            var end = wrapped.IndexOf("/]", StringComparison.Ordinal);
            return end >= 0 && FormattedMessage.TryFromMarkup(wrapped[..(end + 2)], out var link) ? link : null;
        }
    }

    private static readonly Color SiliconArrivalAccent = Color.FromHex("#587D9D");

    /// <summary>
    /// Uses the duty department when a role also belongs to Command or another secondary group.
    /// </summary>
    private DepartmentPrototype? ResolveArrivalDepartment(JobPrototype job)
    {
        if (!_entManager.TrySystem<JobSystem>(out var jobs))
            return null;

        if (jobs.TryGetPrimaryDepartment(job.ID, out var department))
            return department;

        jobs.TryGetLowestWeightDepartment(job.ID, out department);
        return department;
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
