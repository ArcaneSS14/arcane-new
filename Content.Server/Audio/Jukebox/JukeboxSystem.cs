// <Trauma>
using Content.Trauma.Common.Audio;
// </Trauma>
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Audio.Jukebox;
using Content.Shared.Power;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing; // Arcane

namespace Content.Server.Audio.Jukebox;

public sealed partial class JukeboxSystem : SharedJukeboxSystem
{
    [Dependency] private AppearanceSystem _appearanceSystem = default!;
    [Dependency] private IGameTiming _timing = default!; // Arcane

    public override void Initialize()
    {
        base.Initialize();
        InitializeQueue(); // Arcane
        SubscribeLocalEvent<JukeboxComponent, JukeboxSelectedMessage>(OnJukeboxSelected);
        SubscribeLocalEvent<JukeboxComponent, JukeboxPlayingMessage>(OnJukeboxPlay);
        SubscribeLocalEvent<JukeboxComponent, JukeboxPauseMessage>(OnJukeboxPause);
        SubscribeLocalEvent<JukeboxComponent, JukeboxStopMessage>(OnJukeboxStop);
        SubscribeLocalEvent<JukeboxComponent, JukeboxSetTimeMessage>(OnJukeboxSetTime);
        // Arcane-Start
        SubscribeLocalEvent<JukeboxComponent, JukeboxSetVolumeMessage>(OnJukeboxSetVolume);
        SubscribeLocalEvent<JukeboxComponent, JukeboxToggleLoopMessage>(OnJukeboxToggleLoop);
        // Arcane-End
        SubscribeLocalEvent<JukeboxComponent, ComponentInit>(OnComponentInit);
        SubscribeLocalEvent<JukeboxComponent, ComponentShutdown>(OnComponentShutdown);
        // Arcane-Start
        SubscribeLocalEvent<AudioComponent, EntityTerminatingEvent>(OnAudioTerminating);
        SubscribeLocalEvent<AudioComponent, ComponentShutdown>(OnAudioShutdown);
        // Arcane-End

        SubscribeLocalEvent<JukeboxComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnComponentInit(Entity<JukeboxComponent> ent, ref ComponentInit args)
    {
        if (HasComp<ApcPowerReceiverComponent>(ent))
        {
            TryUpdateVisualState(ent.AsNullable());
        }
    }

    private void OnJukeboxPlay(Entity<JukeboxComponent> ent, ref JukeboxPlayingMessage args)
    {
        // Arcane-Edit-Start: Validate transport and start a pending track when no track is loaded.
        if (!CanChangeTransport(ent, args))
            return;

        if (ent.Comp.SelectedSongId == null && _queues.TryGetValue(ent.Owner, out var queue))
            AdvanceQueue(ent, queue);
        else
            TryPlay(ent.AsNullable());
        // Arcane-Edit-End
    }

    private void OnJukeboxPause(Entity<JukeboxComponent> ent, ref JukeboxPauseMessage args)
    {
        // Arcane-Edit-Start: Only a listener with this interface open can pause active playback.
        if (CanChangeTransport(ent, args) && Audio.IsPlaying(ent.Comp.AudioStream))
            Pause(ent.AsNullable());
        // Arcane-Edit-End
    }

    private void OnJukeboxSetTime(Entity<JukeboxComponent> ent, ref JukeboxSetTimeMessage args)
    {
        // Arcane-Edit-Start: Reject invalid seek values and seeks on stopped streams.
        if (float.IsFinite(args.SongTime)
            && TryComp<AudioComponent>(ent.Comp.AudioStream, out var audio)
            && audio.State != AudioState.Stopped
            && CanChangeTransport(ent, args)
            && TryComp(args.Actor, out ActorComponent? actorComp))
        // Arcane-Edit-End
        {
            var offset = actorComp.PlayerSession.Channel.Ping * 1.5f / 1000f;
            SetTime(ent.AsNullable(), args.SongTime + offset);
        }
    }

    // Arcane-Start
    private void OnJukeboxSetVolume(Entity<JukeboxComponent> ent, ref JukeboxSetVolumeMessage args)
    {
        // Arcane-Edit-Start: Reject malformed volume and avoid dirtying unchanged endpoints.
        if (!float.IsFinite(args.Volume) || !CanControl(ent, args))
            return;

        var volume = MathF.Round(Math.Clamp(args.Volume, JukeboxComponent.MinSlider, JukeboxComponent.MaxSlider));
        if (volume == ent.Comp.Volume || !CanChangeVolume(ent))
            return;

        ent.Comp.Volume = volume;
        // Arcane-Edit-End
        Dirty(ent);

        Audio.SetVolume(ent.Comp.AudioStream, SliderToVolume(ent.Comp.Volume));
    }

    private void OnJukeboxToggleLoop(Entity<JukeboxComponent> ent, ref JukeboxToggleLoopMessage args)
    {
        // Arcane-Start
        if (!CanChangeTransport(ent, args))
            return;
        // Arcane-End

        ent.Comp.LoopEnabled = !ent.Comp.LoopEnabled;
        Dirty(ent);
    }
    // Arcane-End

    private void OnPowerChanged(Entity<JukeboxComponent> entity, ref PowerChangedEvent args)
    {
        TryUpdateVisualState(entity.AsNullable());

        if (!this.IsPowered(entity.Owner, EntityManager))
        {
            Stop(entity.AsNullable());
        }
    }

    private void OnJukeboxStop(Entity<JukeboxComponent> entity, ref JukeboxStopMessage args)
    {
        // Arcane-Edit-Start: Validate stop requests for the jukebox interface.
        if (CanChangeTransport(entity, args))
            Stop(entity.AsNullable());
        // Arcane-Edit-End
    }

    private void OnJukeboxSelected(EntityUid uid, JukeboxComponent component, JukeboxSelectedMessage args)
    {
        // Arcane-Edit-Start: Guard direct track selection against stale or malformed song IDs.
        if (component.SelectedSongId != args.SongId
            && CanChangeTransport((uid, component), args)
            && ProtoMan.TryIndex(args.SongId, out _))
            SetSelectedTrack((uid, component), args.SongId);
        // Arcane-Edit-End
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<JukeboxComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Selecting)
            {
                comp.SelectAccumulator += frameTime;
                if (comp.SelectAccumulator >= 0.5f)
                {
                    comp.SelectAccumulator = 0f;
                    comp.Selecting = false;

                    TryUpdateVisualState((uid, comp));
                }
            }
        }
    }

    private void OnComponentShutdown(Entity<JukeboxComponent> ent, ref ComponentShutdown args)
    {
        _queues.Remove(ent.Owner); // Arcane
        ent.Comp.AudioStream = Audio.Stop(ent.Comp.AudioStream);
    }

    // Arcane-Start: clear the jukebox reference on audio entity deletion or component removal
    private void OnAudioTerminating(Entity<AudioComponent> ent, ref EntityTerminatingEvent args)
    {
        ClearAudioReference(ent.Owner);
    }

    private void OnAudioShutdown(Entity<AudioComponent> ent, ref ComponentShutdown args)
    {
        ClearAudioReference(ent.Owner);
    }

    private void ClearAudioReference(EntityUid audio)
    {
        var jukeboxUid = Transform(audio).ParentUid;
        if (TerminatingOrDeleted(jukeboxUid) ||
            !TryComp<JukeboxComponent>(jukeboxUid, out var jukebox) ||
            jukebox.AudioStream != audio)
            return;

        jukebox.AudioStream = null;
        Dirty(jukeboxUid, jukebox);
    }
    // Arcane-End

    private void DirectSetVisualState(EntityUid uid, JukeboxVisualState state)
    {
        _appearanceSystem.SetData(uid, JukeboxVisuals.VisualState, state);
    }

    private void TryUpdateVisualState(Entity<JukeboxComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        var finalState = JukeboxVisualState.On;

        if (!this.IsPowered(ent, EntityManager))
        {
            finalState = JukeboxVisualState.Off;
        }

        _appearanceSystem.SetData(ent, JukeboxVisuals.VisualState, finalState);
    }

    /// <summary>
    /// Set the selected track of the jukebox to the specified prototype.
    /// </summary>
    public void SetSelectedTrack(Entity<JukeboxComponent?> ent, ProtoId<JukeboxPrototype> track)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        if (!Audio.IsPlaying(ent.Comp.AudioStream))
        {
            ent.Comp.SelectedSongId = track;
            DirectSetVisualState(ent, JukeboxVisualState.Select);
            ent.Comp.Selecting = true;
            ent.Comp.AudioStream = Audio.Stop(ent.Comp.AudioStream);
            Dirty(ent);
        }
    }

    /// <summary>
    /// Attempts to play the jukebox's current selected track.
    /// </summary>
    /// <returns>false if no track is selected or the track prototype cannot be found, otherwise true.</returns>
    public bool TryPlay(Entity<JukeboxComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        // Arcane-Edit-Start: Avoid touching an already playing track or its finish time.
        if (TryComp<AudioComponent>(ent.Comp.AudioStream, out var stream))
        {
            if (stream.State == AudioState.Playing)
                return true;

            Audio.SetState(ent.Comp.AudioStream, AudioState.Playing, component: stream);
        // Arcane-Edit-End
        }
        else
        {
            if (string.IsNullOrEmpty(ent.Comp.SelectedSongId) ||
                !ProtoMan.Resolve(ent.Comp.SelectedSongId, out var jukeboxProto))
            {
                return false;
            }

            ent.Comp.AudioStream = Audio.PlayPvs(jukeboxProto.Path, ent, AudioParams.Default.WithMaxDistance(10f).WithVolume(SliderToVolume(ent.Comp.Volume)))?.Entity; // Arcane-Edit: volume slider
            Dirty(ent);
            // Arcane-Start
            if (ent.Comp.AudioStream is { } trackAudio)
                EnsureComp<JukeboxTrackAudioComponent>(trackAudio);
            // Arcane-End
            // <Trauma>
            if (ent.Comp.AudioStream is {} audio)
                EnsureComp<CopyrightedAudioComponent>(audio);
            // </Trauma>
        }
        SyncTrackExpiry(ent.Comp.AudioStream); // Arcane
        return ent.Comp.AudioStream != null; // Arcane-Edit: true > report a failed playback spawn
    }

    /// <summary>
    /// Stops any track that may currently be playing.
    /// </summary>
    public void Stop(Entity<JukeboxComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp, logMissing: false))
            return;

        Audio.SetState(entity.Comp.AudioStream, AudioState.Stopped);
    }

    /// <summary>
    /// Pauses any track that may currently be playing.
    /// </summary>
    public void Pause(Entity<JukeboxComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp, logMissing: false))
            return;

        Audio.SetState(entity.Comp.AudioStream, AudioState.Paused);
    }

    /// <summary>
    /// Sets the playback position within the current audio track.
    /// </summary>
    /// <remarks>
    /// If setting based on user input, you may need to compensate for the player's ping.
    /// </remarks>
    public void SetTime(Entity<JukeboxComponent?> entity, float songTime)
    {
        if (!Resolve(entity, ref entity.Comp))
            return;

        Audio.SetPlaybackPosition(entity.Comp.AudioStream, songTime);
    }
}
