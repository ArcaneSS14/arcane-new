using Content.Shared.DeviceNetwork;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.PdaMessenger;

/// <summary>Confirms a forward from the sender's readable history to a real conversation.</summary>
[Serializable, NetSerializable]
public sealed record PdaMessengerForwardMessage(Guid RequestId, string SourceConversation, int MessageId,
    string Recipient, string Comment, bool HideAuthor, int SourceContentRevision) : IPdaMessengerUiMessagePayload;

/// <summary>Reports whether the forward (including its optional separate comment) was accepted.</summary>
[Serializable, NetSerializable]
public sealed class PdaMessengerForwardResult(Guid requestId, bool accepted) : BoundUserInterfaceMessage
{
    public readonly Guid RequestId = requestId;
    public readonly bool Accepted = accepted;
}

public partial record struct PdaMessengerMessage
{
    public bool Forwarded { get; init; }
    public string? ForwardedAuthor { get; init; }

    /// <summary>Changes only when the content of this message is edited.</summary>
    public int ContentRevision { get; init; }

    /// <summary>Historical display name for a former group member; not a contact or membership record.</summary>
    public string? FormerSenderName { get; init; }

    /// <summary>
    /// The relay's in-game calendar day of delivery; absent for earlier history.
    /// </summary>
    public DateTime? SentOn { get; init; }
}

/// <summary>Station-local relay request; contains only references rather than client-supplied original content.</summary>
public partial record struct PdaMessengerForwardPayload : INetworkPayload
{
    [DataField] public Guid? ReceiptId;
    [DataField] public string SenderId;
    [DataField] public string SourceConversation;
    [DataField] public int MessageId;
    [DataField] public string Recipient;
    [DataField] public string Comment;
    [DataField] public bool HideAuthor;
    [DataField] public int SourceContentRevision;
}
