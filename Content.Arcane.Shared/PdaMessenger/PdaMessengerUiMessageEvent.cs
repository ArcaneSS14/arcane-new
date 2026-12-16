using Content.Shared.CartridgeLoader;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.PdaMessenger;

/// <summary>
/// Marker interface for UI actions dispatched by the Arcane PDA messenger client fragment.
/// </summary>
public interface IPdaMessengerUiMessagePayload;

/// <summary>
/// Client UI request to send a message to a selected recipient user ID.
/// </summary>
[Serializable, NetSerializable]
public sealed record PdaMessengerSendMessage(string RecipientId, string Text,
    Guid? ImageId = null, int? ReplyToId = null) : IPdaMessengerUiMessagePayload;

/// <summary>
/// Client UI notification that a conversation was opened (marking it read) or closed when <see langword="null"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed record PdaMessengerOpenConversation(string? ConversationId) : IPdaMessengerUiMessagePayload;

/// <summary>
/// Cartridge loader message envelope carrying a <see cref="IPdaMessengerUiMessagePayload"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class PdaMessengerUiMessageEvent(IPdaMessengerUiMessagePayload payload) : CartridgeMessageEvent
{
    /// <summary>
    /// Payload dispatched by the messenger fragment.
    /// </summary>
    public readonly IPdaMessengerUiMessagePayload Payload = payload;
}

[Serializable, NetSerializable]
public enum PdaMessengerPresence : byte
{
    Active,
    Inactive,
    DoNotDisturb,
}

[Serializable, NetSerializable]
public enum PdaMessengerAction : byte
{
    Mute,
    Unmute,
    Leave,
    Edit,
    Delete,
    Pin,
    Unpin,
    React,
    Forward,
    SaveImage,
    SetGroupIcon,
    EditGroup,
}

[Serializable, NetSerializable]
public sealed record PdaMessengerSetGroupIcon(string ConversationId, PdaMessengerGroupIcon? Icon) : IPdaMessengerUiMessagePayload;

/// <summary>Atomically updates the title and icon of a group owned by the active card.</summary>
[Serializable, NetSerializable]
public sealed record PdaMessengerEditGroup(string ConversationId, string Title, PdaMessengerGroupIcon? Icon) : IPdaMessengerUiMessagePayload;

/// <summary>Requests adding existing directory contacts to a group owned by the active card.</summary>
[Serializable, NetSerializable]
public sealed record PdaMessengerAddGroupMembers(string ConversationId, List<string> Members) : IPdaMessengerUiMessagePayload;

[Serializable, NetSerializable]
public sealed record PdaMessengerCreateGroup(string Title, List<string> Members) : IPdaMessengerUiMessagePayload;

[Serializable, NetSerializable]
public sealed record PdaMessengerSetPresence(PdaMessengerPresence Presence) : IPdaMessengerUiMessagePayload;

[Serializable, NetSerializable]
public sealed record PdaMessengerSetBlocked(string UserId, bool Blocked) : IPdaMessengerUiMessagePayload;

[Serializable, NetSerializable]
public sealed record PdaMessengerCommand(PdaMessengerAction Action, string ConversationId,
    int MessageId = -1, string Text = "", byte Reaction = 0) : IPdaMessengerUiMessagePayload;
