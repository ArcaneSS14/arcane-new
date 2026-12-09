using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.PdaMessenger;

/// <summary>
/// A registered messenger user: the messenger ID assigned to their ID card, plus current card name and job title.
/// </summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct PdaMessengerContact(string UserId, string Name, string JobTitle)
{
    /// <summary>
    /// Resolves a stored localization key or returns literal custom job text as-is.
    /// </summary>
    public static string FormatJobTitle(string? jobTitle)
    {
        if (string.IsNullOrWhiteSpace(jobTitle))
            return string.Empty;

        return Loc.TryGetString(jobTitle, out var localized) ? localized : jobTitle;
    }
}

/// <summary>
/// A single delivered PDA message stamped with round duration at send time.
/// </summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct PdaMessengerMessage(int Id, string SenderId, string Text, TimeSpan SentAt);

/// <summary>
/// Compact sidebar summary for one direct conversation without sending its full message history.
/// </summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct PdaMessengerConversationSummary(
    string ConversationId,
    PdaMessengerContact Peer,
    string LastMessagePreview,
    TimeSpan LastMessageAt,
    int LastMessageId,
    int UnreadCount,
    bool Online);

/// <summary>
/// Direct two-party conversation history cached on both the server and participating PDAs.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class PdaMessengerConversation
{
    /// <summary>
    /// Canonical conversation identifier returned by <see cref="GetId"/>.
    /// </summary>
    [DataField]
    public string Id = string.Empty;

    /// <summary>
    /// Cached participant contact metadata from the latest exchange.
    /// </summary>
    [DataField]
    public List<PdaMessengerContact> Participants = new();

    /// <summary>
    /// Chronologically ordered messages stored for this conversation.
    /// </summary>
    [DataField]
    public List<PdaMessengerMessage> Messages = new();

    /// <summary>
    /// Appends a single message if it is not already stored and enforces <paramref name="cap"/>.
    /// </summary>
    public bool AddMessage(PdaMessengerMessage message, int cap)
    {
        if (cap <= 0)
        {
            Messages.Clear();
            return false;
        }

        if (Messages.Count == 0 || message.Id > Messages[^1].Id)
        {
            Messages.Add(message);
            TrimTo(cap);
            return true;
        }

        // Reject duplicates or out-of-order replays using binary search on sorted IDs.
        if (ContainsId(message.Id))
            return false;

        Messages.Add(message);
        Messages.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        TrimTo(cap);
        return true;
    }

    /// <summary>
    /// Merges a batch of incoming messages without duplicating existing entries and enforces <paramref name="cap"/>.
    /// </summary>
    public void MergeMessages(IReadOnlyList<PdaMessengerMessage> incoming, int cap)
    {
        if (incoming.Count == 0)
            return;

        if (cap <= 0)
        {
            Messages.Clear();
            return;
        }

        var lastId = Messages.Count > 0 ? Messages[^1].Id : -1;
        var fastPath = true;
        var prevId = lastId;
        for (var i = 0; i < incoming.Count; i++)
        {
            var id = incoming[i].Id;
            if (id <= prevId)
            {
                fastPath = false;
                break;
            }

            prevId = id;
        }

        if (fastPath)
        {
            for (var i = 0; i < incoming.Count; i++)
                Messages.Add(incoming[i]);
            TrimTo(cap);
            return;
        }

        var known = new HashSet<int>(Messages.Count);
        for (var i = 0; i < Messages.Count; i++)
            known.Add(Messages[i].Id);

        var added = false;
        for (var i = 0; i < incoming.Count; i++)
        {
            var msg = incoming[i];
            if (known.Add(msg.Id))
            {
                Messages.Add(msg);
                added = true;
            }
        }

        if (added)
            Messages.Sort(static (a, b) => a.Id.CompareTo(b.Id));

        TrimTo(cap);
    }

    /// <summary>
    /// Drops the oldest messages when count exceeds <paramref name="cap"/>.
    /// </summary>
    public void TrimTo(int cap)
    {
        if (cap <= 0)
        {
            Messages.Clear();
            return;
        }

        if (Messages.Count > cap)
            Messages.RemoveRange(0, Messages.Count - cap);
    }

    /// <summary>
    /// Builds the deterministic conversation identifier shared by both participants.
    /// </summary>
    public static string GetId(string userA, string userB)
    {
        return string.CompareOrdinal(userA, userB) < 0 ? $"{userA}:{userB}" : $"{userB}:{userA}";
    }

    private bool ContainsId(int id)
    {
        var lo = 0;
        var hi = Messages.Count - 1;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            var cur = Messages[mid].Id;
            if (cur == id)
                return true;
            if (cur < id)
                lo = mid + 1;
            else
                hi = mid - 1;
        }

        return false;
    }
}
