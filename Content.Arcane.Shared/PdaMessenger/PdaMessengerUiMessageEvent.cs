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
public sealed record PdaMessengerSendMessage(string RecipientId, string Text) : IPdaMessengerUiMessagePayload;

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
