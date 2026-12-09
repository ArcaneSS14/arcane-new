using Content.Shared.Audio.Jukebox;
using Robust.Client.GameStates;
using Robust.Shared.Audio.Components;
using Robust.Shared.Timing;

namespace Content.Trauma.Client.Audio;

public sealed partial class CopyrightedAudioSystem
{
    [Dependency] private IGameTiming _jukeboxTiming = default!;
    [Dependency] private IClientGameStateManager _jukeboxGameStates = default!;
    private readonly HashSet<EntityUid> _locallyMutedJukeboxes = new();

    private void InitializeJukeboxMute()
    {
        _jukeboxGameStates.GameStateApplied += OnJukeboxGameStateApplied;
    }

    public override void Shutdown()
    {
        _jukeboxGameStates.GameStateApplied -= OnJukeboxGameStateApplied;
        base.Shutdown();
    }

    private void OnJukeboxGameStateApplied(GameStateAppliedArgs args)
    {
        // The engine reapplies the source's volume and playback on audio deltas.
        // Reapply local suppression before the next frame without replacing the replicated state.
        foreach (var uid in _locallyMutedJukeboxes)
        {
            if (_query.TryComp(uid, out var audio) && audio.State == AudioState.Playing && audio.Playing)
                audio.Pause();
        }
    }

    /// <summary>
    /// Mutes only the local jukebox source without replacing its replicated playback state.
    /// </summary>
    private bool TryMuteJukebox(EntityUid uid, AudioComponent audio, bool muted)
    {
        if (!HasComp<JukeboxComponent>(Transform(uid).ParentUid))
            return false;

        if (muted)
        {
            _locallyMutedJukeboxes.Add(uid);
            if (audio.Playing)
                audio.Pause();
        }
        else if (_locallyMutedJukeboxes.Remove(uid) && audio.State == AudioState.Playing)
        {
            var position = Math.Max(0, (_jukeboxTiming.CurTime - audio.AudioStart).TotalSeconds);
            if (position < _audio.GetAudioLength(audio.FileName).TotalSeconds)
            {
                audio.PlaybackPosition = (float)position;
                audio.StartPlaying();
            }
        }

        return true;
    }
}
