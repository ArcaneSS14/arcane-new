using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <inheritdoc />
    public override void DispatchGlobalAnnouncement(
        string message,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        // Arcane-Edit-Start: Keep announcement routing, with card metadata.
        var kind = sender == null ? AnnouncementKind.CentralCommand : AnnouncementKind.Station;
        DispatchGlobalAnnouncement(new ChatAnnouncement(kind, sender, AccentOverride: colorOverride),
            message, playSound, announcementSound, colorOverride);
        // Arcane-Edit-End
    }

    /// <inheritdoc />
    public override void DispatchFilteredAnnouncement(
        Filter filter,
        string message,
        EntityUid? source = null,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        // Arcane-Edit-Start: Keep announcement routing, with card metadata.
        DispatchFilteredAnnouncement(source, sender == null ? AnnouncementKind.CentralCommand : AnnouncementKind.Station,
            filter, message, sender, playSound, announcementSound, colorOverride, accentOverride: colorOverride);
        // Arcane-Edit-End
    }

    /// <inheritdoc />
    public override void DispatchStationAnnouncement(
        EntityUid source,
        string message,
        string? sender = null,
        bool playDefaultSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        // Arcane-Edit-Start: Keep announcement routing, with card metadata.
        DispatchStationAnnouncement(source, AnnouncementKind.Station, message, sender, playDefaultSound, announcementSound,
            colorOverride);
        // Arcane-Edit-End
    }
}
