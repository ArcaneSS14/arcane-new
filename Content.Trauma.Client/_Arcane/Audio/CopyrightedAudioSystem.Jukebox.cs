using Content.Shared.Audio.Jukebox;
using Robust.Shared.Audio.Components;
using Robust.Shared.Timing;

namespace Content.Trauma.Client.Audio;

public sealed partial class CopyrightedAudioSystem
{
    [Dependency] private IGameTiming _jukeboxTiming = default!;
    private readonly HashSet<EntityUid> _locallyMutedJukeboxes = new();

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
