using Robust.Shared.Serialization;

namespace Content.Shared.Chat;

/// <summary>
/// Identifies the presentation of a server announcement without changing its chat routing.
/// </summary>
[Serializable, NetSerializable]
public enum AnnouncementKind : byte
{
    Station,
    CentralCommand,
    Event,
    Priority,
    Syndicate,
    Silicon,
    Custom,
    Server,
}

/// <summary>
/// Optional card metadata; the unformatted body and legacy chat text remain on the chat message.
/// </summary>
[Serializable, NetSerializable]
public sealed record ChatAnnouncement(AnnouncementKind Kind, string? Sender = null, LocId? SenderLocId = null);
