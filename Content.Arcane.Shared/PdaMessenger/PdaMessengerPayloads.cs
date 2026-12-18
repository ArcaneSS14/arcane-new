using Content.Shared.DeviceNetwork;

namespace Content.Arcane.Shared.PdaMessenger;

/// <summary>
/// Sent by a PDA cartridge to register its inserted card with the station's messenger server.
/// </summary>
public partial record struct PdaMessengerRegisterPayload : INetworkPayload
{
    /// <summary>
    /// Identity currently carried on the PDA's ID card.
    /// </summary>
    [DataField]
    public PdaMessengerContact User;

    /// <summary>
    /// Directory version already cached by the PDA, or -1 if uncached.
    /// </summary>
    [DataField]
    public int KnownDirectoryVersion;

    /// <summary>
    /// Whether this ID card should appear in the station messenger directory.
    /// </summary>
    [DataField]
    public bool Listed;
}

/// <summary>
/// Sent by a PDA cartridge when its ID card is ejected or the device leaves play so the server drops its registration immediately.
/// </summary>
public partial record struct PdaMessengerUnregisterPayload : INetworkPayload
{
    /// <summary>
    /// Messenger ID that is no longer mounted at the sending PDA address.
    /// </summary>
    [DataField]
    public string UserId;
}

/// <summary>
/// Server reply to <see cref="PdaMessengerRegisterPayload"/> carrying the latest directory version and changed contact list.
/// </summary>
public partial record struct PdaMessengerContactsPayload : INetworkPayload
{
    /// <summary>
    /// Monotonic version of the server's active contact directory.
    /// </summary>
    [DataField]
    public int DirectoryVersion;

    /// <summary>
    /// Sorted list of registered crew, or <see langword="null"/> when the PDA already holds <see cref="DirectoryVersion"/>.
    /// </summary>
    [DataField]
    public List<PdaMessengerContact>? Contacts;

    /// <summary>
    /// Registered hidden peers of this card's existing conversations, not part of the public directory.
    /// </summary>
    [DataField]
    public HashSet<string> OnlineHiddenPeers;
}

/// <summary>
/// Sent by a PDA cartridge to transmit a direct message to another registered crew member.
/// </summary>
public partial record struct PdaMessengerSendPayload : INetworkPayload
{
    /// <summary>
    /// Registered user ID of the sender.
    /// </summary>
    [DataField]
    public string SenderId;

    /// <summary>
    /// Registered user ID of the recipient.
    /// </summary>
    [DataField]
    public string RecipientId;

    /// <summary>
    /// Unformatted message text.
    /// </summary>
    [DataField]
    public string Text;

    [DataField]
    public Guid? ImageId;

    [DataField]
    public int? ReplyToId;
}

/// <summary>
/// Delivered by the server to both recipient and sender PDAs once a message is accepted and stored.
/// </summary>
public partial record struct PdaMessengerDeliverPayload : INetworkPayload
{
    /// <summary>
    /// Target user ID whose PDA copy should store this message.
    /// </summary>
    [DataField]
    public string RecipientId;

    /// <summary>
    /// Canonical conversation identifier.
    /// </summary>
    [DataField]
    public string ConversationId;

    /// <summary>
    /// Latest participant contact metadata for the thread.
    /// </summary>
    [DataField]
    public List<PdaMessengerContact> Participants;

    /// <summary>
    /// Delivered message payload.
    /// </summary>
    [DataField]
    public PdaMessengerMessage Message;

    [DataField]
    public int Revision;

    [DataField]
    public string? Title;

    [DataField]
    public string? CreatorId;
}

/// <summary>
/// Sent by a PDA cartridge to request missing message deltas for the inserted card.
/// </summary>
public partial record struct PdaMessengerHistoryRequestPayload : INetworkPayload
{
    /// <summary>
    /// Messenger user ID whose missed messages are requested.
    /// </summary>
    [DataField]
    public string UserId;

    /// <summary>
    /// All message IDs already cached locally per conversation ID.
    /// </summary>
    [DataField]
    public Dictionary<string, HashSet<int>> KnownMessageIds;

    [DataField]
    public Dictionary<string, int> Revisions;

    /// <summary>
    /// Whether this delta refreshes a still-inserted ID card rather than loading a different card.
    /// </summary>
    [DataField]
    public bool CountUnread;
}

/// <summary>
/// Server reply to <see cref="PdaMessengerHistoryRequestPayload"/> containing only new messages per conversation.
/// </summary>
public partial record struct PdaMessengerHistoryPayload : INetworkPayload
{
    /// <summary>
    /// Messenger user ID that the history slice belongs to.
    /// </summary>
    [DataField]
    public string UserId;

    /// <summary>
    /// Conversations containing messages newer than those already known by the PDA.
    /// </summary>
    [DataField]
    public List<PdaMessengerConversation> Conversations;

    /// <summary>
    /// Carries the registration refresh policy back to the requesting cartridge.
    /// </summary>
    [DataField]
    public bool CountUnread;
}

/// <summary>
/// A new group is registered only after the station validates all requested participants.
/// </summary>
public partial record struct PdaMessengerGroupPayload : INetworkPayload
{
    [DataField]
    public string SenderId;

    [DataField]
    public string Title;

    [DataField]
    public List<string> Members;
}

/// <summary>
/// A registered creator requests adding current directory members to an existing group.
/// </summary>
public partial record struct PdaMessengerAddGroupMembersPayload : INetworkPayload
{
    [DataField]
    public string SenderId;

    [DataField]
    public string ConversationId;

    [DataField]
    public List<string> Members;
}

/// <summary>
/// Non-append changes need a new revision so offline cards can replace stale entries on reconnect.
/// </summary>
public partial record struct PdaMessengerMutationPayload : INetworkPayload
{
    // Server-issued correlation for an in-process edit dispatch, not a UI token.
    [DataField]
    public Guid? MutationReceiptId;

    [DataField]
    public string SenderId;

    [DataField]
    public string ConversationId;

    [DataField]
    public int MessageId;

    [DataField]
    public PdaMessengerAction Action;

    [DataField]
    public string Text;

    [DataField]
    public bool MarkRead;

    [DataField]
    public List<int>? ReadMessageIds;

    [DataField]
    public PdaMessengerGroupIcon? GroupIcon;

    [DataField]
    public byte Reaction;
}

/// <summary>
/// Sends an authoritative replacement to one member, or revokes the thread on exit.
/// </summary>
public partial record struct PdaMessengerRefreshPayload : INetworkPayload
{
    [DataField]
    public string RecipientId;

    [DataField]
    public string ConversationId;

    [DataField]
    public PdaMessengerConversation? Conversation;

    [DataField]
    public bool Open;
}
