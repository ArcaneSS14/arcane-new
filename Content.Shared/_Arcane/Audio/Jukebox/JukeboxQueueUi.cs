using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Audio.Jukebox;

[Serializable, NetSerializable]
public enum JukeboxQueueOperation : byte
{
    Add,
    Remove,
    MoveUp,
    MoveDown,
    Next,
    Previous,
}

[Serializable, NetSerializable]
public sealed class JukeboxQueueMessage(
    JukeboxQueueOperation operation,
    int entryId = 0,
    ProtoId<JukeboxPrototype>? songId = null) : BoundUserInterfaceMessage
{
    public JukeboxQueueOperation Operation { get; } = operation;
    public int EntryId { get; } = entryId;
    public ProtoId<JukeboxPrototype>? SongId { get; } = songId;
}

[Serializable, NetSerializable]
public sealed class JukeboxQueueMoveRejectedMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class JukeboxVolumeRejectedMessage(float volume) : BoundUserInterfaceMessage
{
    public float Volume { get; } = volume;
}

/// <summary>
/// A pending song; its identifier is stable when it is reordered and is distinct from its song ID.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct JukeboxQueueEntry(int Id, ProtoId<JukeboxPrototype> SongId);

[Serializable, NetSerializable]
public sealed class JukeboxQueueState(JukeboxQueueEntry[] entries, bool canGoPrevious) : BoundUserInterfaceState
{
    public const int MaxEntries = 24;
    public JukeboxQueueEntry[] Entries { get; } = entries;
    public bool CanGoPrevious { get; } = canGoPrevious;
}
