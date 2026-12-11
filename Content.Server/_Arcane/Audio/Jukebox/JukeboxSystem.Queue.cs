using Content.Server.Power.EntitySystems;
using Content.Shared.Audio.Jukebox;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Server.Audio.Jukebox;

public sealed partial class JukeboxSystem
{
    [Dependency] private SharedUserInterfaceSystem _queueUi = default!;

    private const float TrackEndGrace = 0.1f;
    private static readonly TimeSpan QueueInputInterval = TimeSpan.FromSeconds(0.1);
    private readonly Dictionary<EntityUid, QueueData> _queues = new();

    private sealed class QueueData
    {
        public readonly List<JukeboxQueueEntry> Pending = new();
        public readonly List<ProtoId<JukeboxPrototype>> History = new();
        public int LastEntryId;
        public TimeSpan NextInput;
        public TimeSpan NextTransportInput;
        public TimeSpan NextVolumeInput;
    }

    private void InitializeQueue()
    {
        SubscribeLocalEvent<JukeboxComponent, BoundUIOpenedEvent>(OnQueueUiOpened);
        SubscribeLocalEvent<JukeboxComponent, JukeboxQueueMessage>(OnQueueMessage);
        SubscribeLocalEvent<JukeboxTrackAudioComponent, TimedDespawnEvent>(OnTrackElapsed);
    }

    private bool CanControl(Entity<JukeboxComponent> ent, BoundUserInterfaceMessage message)
    {
        return message.UiKey is JukeboxUiKey.Key
            && _queueUi.IsUiOpen(ent.Owner, JukeboxUiKey.Key, message.Actor)
            && this.IsPowered(ent.Owner, EntityManager);
    }

    private bool CanChangeTransport(Entity<JukeboxComponent> ent, BoundUserInterfaceMessage message)
    {
        if (!CanControl(ent, message))
            return false;

        var queue = GetQueue(ent.Owner);
        var now = _timing.CurTime;
        if (queue.NextTransportInput > now)
            return false;

        queue.NextTransportInput = now + QueueInputInterval;
        return true;
    }

    private bool CanChangeVolume(Entity<JukeboxComponent> ent)
    {
        var queue = GetQueue(ent.Owner);
        var now = _timing.CurTime;
        if (queue.NextVolumeInput > now)
            return false;

        queue.NextVolumeInput = now + QueueInputInterval;
        return true;
    }

    private void OnJukeboxSetVolume(Entity<JukeboxComponent> ent, ref JukeboxSetVolumeMessage args)
    {
        if (!float.IsFinite(args.Volume) || args.UiKey is not JukeboxUiKey.Key)
            return;

        var volume = MathF.Round(Math.Clamp(args.Volume, JukeboxComponent.MinSlider, JukeboxComponent.MaxSlider));
        if (!CanControl(ent, args) || (volume != ent.Comp.Volume && !CanChangeVolume(ent)))
        {
            _queueUi.ServerSendUiMessage(ent.Owner, JukeboxUiKey.Key, new JukeboxVolumeRejectedMessage(ent.Comp.Volume), args.Actor);
            return;
        }

        if (volume == ent.Comp.Volume)
            return;

        ent.Comp.Volume = volume;
        Dirty(ent);
        Audio.SetVolume(ent.Comp.AudioStream, SliderToVolume(volume));
    }

    private void OnJukeboxToggleLoop(Entity<JukeboxComponent> ent, ref JukeboxToggleLoopMessage args)
    {
        if (!CanChangeTransport(ent, args))
            return;

        ent.Comp.LoopEnabled = !ent.Comp.LoopEnabled;
        Dirty(ent);
    }

    private QueueData GetQueue(EntityUid uid)
    {
        if (!_queues.TryGetValue(uid, out var queue))
        {
            queue = new QueueData();
            _queues.Add(uid, queue);
        }

        return queue;
    }

    private void OnQueueUiOpened(Entity<JukeboxComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is JukeboxUiKey.Key)
            PublishQueue(ent, _queues.GetValueOrDefault(ent.Owner));
    }

    private void OnQueueMessage(Entity<JukeboxComponent> ent, ref JukeboxQueueMessage args)
    {
        if (!CanControl(ent, args))
            return;

        var queue = GetQueue(ent.Owner);
        var now = _timing.CurTime;
        if (queue.NextInput > now)
        {
            if (args.Operation is JukeboxQueueOperation.MoveUp or JukeboxQueueOperation.MoveDown)
                _queueUi.ServerSendUiMessage(ent.Owner, JukeboxUiKey.Key, new JukeboxQueueMoveRejectedMessage(), args.Actor);
            return;
        }

        queue.NextInput = now + QueueInputInterval;
        switch (args.Operation)
        {
            case JukeboxQueueOperation.Add:
                if (queue.Pending.Count >= JukeboxQueueState.MaxEntries
                    || args.SongId is not { } songId
                    || !ProtoMan.TryIndex(songId, out _))
                    return;

                queue.Pending.Add(new JukeboxQueueEntry(++queue.LastEntryId, songId));
                break;
            case JukeboxQueueOperation.Remove:
            case JukeboxQueueOperation.MoveUp:
            case JukeboxQueueOperation.MoveDown:
                if (!EditQueue(queue, args.Operation, args.EntryId))
                    return;
                break;
            case JukeboxQueueOperation.Next:
                AdvanceQueue(ent, queue);
                return;
            case JukeboxQueueOperation.Previous:
                if (!CanGoPrevious(ent, queue))
                    return;

                var previous = queue.History[^1];
                queue.History.RemoveAt(queue.History.Count - 1);
                if (ProtoMan.TryIndex(previous, out _))
                {
                    if (ent.Comp.SelectedSongId is { } current)
                        queue.Pending.Insert(0, new JukeboxQueueEntry(++queue.LastEntryId, current));

                    StartQueuedSong(ent, previous);
                }
                break;
            default:
                return;
        }

        PublishQueue(ent, queue);
    }

    private static bool EditQueue(QueueData queue, JukeboxQueueOperation operation, int entryId)
    {
        // Queue length is bounded; a linear lookup avoids an additional index to maintain after each reorder.
        var index = -1;
        for (var i = 0; i < queue.Pending.Count; i++)
        {
            if (queue.Pending[i].Id != entryId)
                continue;

            index = i;
            break;
        }

        if (index < 0)
            return false;

        if (operation == JukeboxQueueOperation.Remove)
        {
            queue.Pending.RemoveAt(index);
            return true;
        }

        var target = index + (operation == JukeboxQueueOperation.MoveUp ? -1 : 1);
        if ((uint) target >= (uint) queue.Pending.Count)
            return false;

        (queue.Pending[index], queue.Pending[target]) = (queue.Pending[target], queue.Pending[index]);
        return true;
    }

    private void PublishQueue(Entity<JukeboxComponent> ent, QueueData? queue)
    {
        if (!_queueUi.IsUiOpen(ent.Owner, JukeboxUiKey.Key))
            return;

        var entries = queue is { Pending.Count: > 0 } ? queue.Pending.ToArray() : Array.Empty<JukeboxQueueEntry>();
        _queueUi.SetUiState(ent.Owner, JukeboxUiKey.Key, new JukeboxQueueState(entries, queue != null && CanGoPrevious(ent, queue)));
    }

    private static bool CanGoPrevious(Entity<JukeboxComponent> ent, QueueData queue)
    {
        return queue.History.Count != 0
            && (ent.Comp.SelectedSongId == null || queue.Pending.Count < JukeboxQueueState.MaxEntries);
    }

    private void AdvanceQueue(Entity<JukeboxComponent> ent, QueueData queue)
    {
        if (queue.Pending.Count == 0)
            return;

        while (queue.Pending.Count > 0)
        {
            var next = queue.Pending[0].SongId;
            queue.Pending.RemoveAt(0);
            if (!ProtoMan.TryIndex(next, out _))
                continue;

            if (ent.Comp.SelectedSongId is { } current)
            {
                if (queue.History.Count >= JukeboxQueueState.MaxEntries)
                    queue.History.RemoveAt(0);

                queue.History.Add(current);
            }

            StartQueuedSong(ent, next);
            break;
        }

        PublishQueue(ent, queue);
    }

    private void StartQueuedSong(Entity<JukeboxComponent> ent, ProtoId<JukeboxPrototype> song)
    {
        // Stop the previous emitter immediately even though entity deletion is queued.
        if (TryComp<AudioComponent>(ent.Comp.AudioStream, out var oldAudio))
            Audio.SetState(ent.Comp.AudioStream, AudioState.Stopped, component: oldAudio);

        ent.Comp.AudioStream = Audio.Stop(ent.Comp.AudioStream);
        SetSelectedTrack(ent.AsNullable(), song);
        TryPlay(ent.AsNullable());
    }

    private void OnTrackElapsed(Entity<JukeboxTrackAudioComponent> audio, ref TimedDespawnEvent args)
    {
        var owner = Transform(audio).ParentUid;
        if (TerminatingOrDeleted(owner)
            || !TryComp<JukeboxComponent>(owner, out var jukebox)
            || jukebox.AudioStream != audio.Owner
            || !TryComp<AudioComponent>(audio, out var stream)
            || stream.State != AudioState.Playing
            || !this.IsPowered(owner, EntityManager))
            return;

        var ent = new Entity<JukeboxComponent>(owner, jukebox);
        if (jukebox.LoopEnabled && jukebox.SelectedSongId is { } song && ProtoMan.TryIndex(song, out _))
            StartQueuedSong(ent, song);
        else if (_queues.TryGetValue(owner, out var queue))
            AdvanceQueue(ent, queue);
    }

    private void SyncTrackExpiry(EntityUid? audio)
    {
        if (!TryComp<AudioComponent>(audio, out var stream)
            || !TryComp<TimedDespawnComponent>(audio, out var despawn))
            return;

        // Resuming an audio source recreates its lifetime using the full track length.
        // Set the remaining time instead; the engine's seek code adjusts the lifetime thereafter.
        var duration = Audio.GetAudioLength(stream.FileName);
        var elapsed = _timing.CurTime - stream.AudioStart;
        despawn.Lifetime = Math.Max(0f, (float) (duration - elapsed).TotalSeconds) + TrackEndGrace;
    }
}
