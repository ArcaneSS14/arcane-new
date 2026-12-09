// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Audio;
using Content.Trauma.Common.CCVar;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;

namespace Content.Trauma.Client.Audio;

public sealed partial class CopyrightedAudioSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityQuery<AudioComponent> _query = default!;

    /// <summary>
    /// Whether streamer mode is enabled.
    /// </summary>
    [ViewVariables]
    public bool StreamerMode;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, TraumaCVars.StreamerMode, x => { StreamerMode = x; UpdateSounds(); }, true);
        InitializeJukeboxMute(); // Arcane
    }

    // total dmca ANNIHILATION
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        UpdateSounds();
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CopyrightedAudioComponent> ent, ref ComponentStartup args)
    {
        SetMuted(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CopyrightedAudioComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetMuted(ent, false);

        _locallyMutedJukeboxes.Remove(ent); // Arcane
    }

    /// <summary>
    /// Updates all existing copyrighted sounds for the current streamer mode setting.
    /// </summary>
    public void UpdateSounds()
    {
        var query = AllEntityQuery<CopyrightedAudioComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            SetMuted(uid);
        }
    }

    public void SetMuted(EntityUid uid, bool muted = true)
    {
        muted &= StreamerMode;
        // Arcane-Edit-Start: Preserve the jukebox's replicated pause/stop state in both streamer modes.
        var audio = _query.Comp(uid);
        if (TryMuteJukebox(uid, audio, muted))
            return;

        var state = muted ? AudioState.Paused : AudioState.Playing;
        // Arcane-Edit-End
        _audio.SetState(uid, state, force: true, component: audio);

        // prevent server state trolling it (jukebox mostly)
#if !USE_ROBUST
        EntityManager.SetComponentNetSync(uid, audio, !muted);
#endif
        audio.NetSyncEnabled = !muted;
    }
}
