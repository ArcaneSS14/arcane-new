using Robust.Shared.Serialization;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;

namespace Content.Shared.Chat.TypingIndicator;

/// <summary>
///     Networked event from client.
///     Send to server when client started/stopped typing in chat input field.
/// </summary>
[Serializable, NetSerializable]
public sealed class TypingChangedEvent : EntityEventArgs
{
    public readonly TypingIndicatorState State;

    // Arcane-Start
    public readonly NetEntity Source;
    public readonly ChatSelectChannel Channel;
    public readonly char Prefix;
    public readonly char PrefixKey;
    // Arcane-End

    // Arcane-Edit-Start: Send the candidate channel and fixed-size prefix, never the draft.
    public TypingChangedEvent(NetEntity source, TypingIndicatorState state, ChatSelectChannel channel, char prefix, char prefixKey)
    {
        Source = source;
        State = state;
        Channel = channel;
        Prefix = prefix;
        PrefixKey = prefixKey;
    }
    // Arcane-Edit-End
}

/// <summary>
///     This event will be broadcast right before displaying an entities typing indicator.
///     If _overrideIndicator is not null after the event is finished it will be used.
/// </summary>
[Serializable, NetSerializable]
public sealed class BeforeShowTypingIndicatorEvent : IInventoryRelayEvent
{
    public SlotFlags TargetSlots { get; } = SlotFlags.WITHOUT_POCKET;

    private ProtoId<TypingIndicatorPrototype>? _overrideIndicator = null;
    private TimeSpan? _latestEquipTime = null;
    public BeforeShowTypingIndicatorEvent()
    {
        _overrideIndicator = null;
        _latestEquipTime = null;
    }
    /// <summary>
    ///     Will only update the time and indicator if the given time is more recent than
    ///     the stored time or if the stored time is null.
    /// </summary>
    ///  <returns>
    ///     True if the given time is more recent than the stored time, and false otherwise.
    ///  </returns>
    public bool TryUpdateTimeAndIndicator(ProtoId<TypingIndicatorPrototype>? indicator, TimeSpan? equipTime)
    {
        if (equipTime != null && (_latestEquipTime == null || _latestEquipTime < equipTime))
        {
            _latestEquipTime = equipTime;
            _overrideIndicator = indicator;
            return true;
        }
        return false;
    }
    public ProtoId<TypingIndicatorPrototype>? GetMostRecentIndicator()
    {
        return _overrideIndicator;
    }
}

// Arcane-Start
/// <summary>
/// A server-validated typing state that may be forwarded only for ordinary speech.
/// </summary>
[ByRefEvent]
public readonly record struct TypingIndicatorUpdatedEvent(TypingIndicatorState RelayState);

[ByRefEvent]
public readonly record struct TypingIndicatorRefreshEvent(bool ForceRelay = false);

[ByRefEvent]
public readonly record struct TypingIndicatorRelayChangedEvent(EntityUid Source, TypingIndicatorState State);
// Arcane-End
