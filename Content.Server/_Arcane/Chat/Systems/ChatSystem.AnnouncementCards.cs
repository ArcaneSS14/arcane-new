using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Broadcasts an announcement card without changing the radio channel or replay behavior.
    /// </summary>
    public void DispatchGlobalAnnouncement(
        AnnouncementKind kind,
        string message,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null,
        LocId? senderLocId = null)
        => DispatchGlobalAnnouncement(new ChatAnnouncement(kind, sender, senderLocId), message, playSound,
            announcementSound, colorOverride);

    /// <summary>
    /// Broadcasts an already assembled card on the station announcement channel.
    /// </summary>
    public void DispatchGlobalAnnouncement(
        ChatAnnouncement announcement,
        string message,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        var sender = announcement.Sender ?? Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", FormattedMessage.EscapeText(sender)), ("message", FormattedMessage.EscapeText(message)));
        _chatManager.ChatMessageToAll(announcement, ChatChannel.Radio, message, wrappedMessage, default, false, true, colorOverride);
        if (playSound)
        {
            _audio.PlayGlobal(announcementSound ?? DefaultAnnouncementSound, Filter.Broadcast(), true, AudioParams.Default.WithVolume(-2f));
        }
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Global station announcement from {sender}: {message}");
    }

    /// <summary>
    /// Delivers an announcement card to the existing filtered audience.
    /// </summary>
    public void DispatchFilteredAnnouncement(
        AnnouncementKind kind,
        Filter filter,
        string message,
        EntityUid? source = null,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null,
        LocId? senderLocId = null)
    {
        var announcement = new ChatAnnouncement(kind, sender, senderLocId);
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", FormattedMessage.EscapeText(sender)), ("message", FormattedMessage.EscapeText(message)));
        _chatManager.ChatMessageToManyFiltered(announcement, filter, ChatChannel.Radio, message, wrappedMessage, source ?? default, false, true, colorOverride);
        if (playSound)
        {
            _audio.PlayGlobal(announcementSound ?? DefaultAnnouncementSound, filter, true, AudioParams.Default.WithVolume(-2f));
        }
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement from {sender}: {message}");
    }

    /// <inheritdoc />
    public override void DispatchStationAnnouncement(
        EntityUid source,
        AnnouncementKind kind,
        string message,
        string? sender = null,
        bool playDefaultSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null,
        LocId? senderLocId = null,
        ArrivalPortraitSnapshot? arrivalPortrait = null)
    {
        var announcement = new ChatAnnouncement(kind, sender, senderLocId, arrivalPortrait);
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", FormattedMessage.EscapeText(sender)), ("message", FormattedMessage.EscapeText(message)));
        var station = _stationSystem.GetOwningStation(source);

        if (station == null)
        {
            // you can't make a station announcement without a station
            return;
        }

        if (!TryComp<StationDataComponent>(station, out var stationDataComp)) return;

        var filter = _stationSystem.GetInStation(stationDataComp);

        _chatManager.ChatMessageToManyFiltered(announcement, filter, ChatChannel.Radio, message, wrappedMessage, source, false, true, colorOverride);

        if (playDefaultSound)
        {
            _audio.PlayGlobal(announcementSound ?? DefaultAnnouncementSound, filter, true, AudioParams.Default.WithVolume(-2f));
        }

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement on {station} from {sender}: {message}");
    }
}
