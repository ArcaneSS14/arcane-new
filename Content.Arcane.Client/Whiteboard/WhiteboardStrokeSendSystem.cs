using Content.Arcane.Shared.Whiteboard;

namespace Content.Arcane.Client.Whiteboard;

/// <summary>
/// Shares the send budget across all open boards, matching the server's per-player limit.
/// </summary>
public sealed partial class WhiteboardStrokeSendSystem : EntitySystem
{
    // Leave room for ordinary frame and network timing jitter at the server's rate boundary.
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1d / WhiteboardRules.MessagesPerSecond)
                                                + TimeSpan.FromMilliseconds(12);
    private TimeSpan _nextSend;

    public bool TrySend(
        Queue<WhiteboardStrokeMessage> pending,
        TimeSpan now,
        Action<WhiteboardStrokeMessage> send)
    {
        if (now < _nextSend || !pending.TryPeek(out var packet))
            return false;

        send(packet);
        pending.Dequeue();
        _nextSend = now + Interval;
        return true;
    }
}
