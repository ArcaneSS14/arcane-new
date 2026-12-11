using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.RoundIntro;
using Content.Client.Gameplay;
using Content.Client.LateJoin;
using Content.Client.Lobby;
using Content.Client.UserInterface.Controls;
using Content.Client.Viewport;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Robust.Client;
using Robust.Client.Audio;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using ClientGameTicker = Content.Client.GameTicking.ClientGameTicker;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Plays a local, skippable Among Us-style role intro across lobby exit, reveal, and gameplay fade-out.
/// </summary>
public sealed partial class RoundIntroUIController : UIController, IOnSystemChanged<RoundIntroSystem>
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IStateManager _state = default!;
    [UISystemDependency] private readonly AudioSystem? _audio = default!;
    [UISystemDependency] private readonly ClientGameTicker? _ticker = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprites = default!;

    internal const float PreFadeDuration = 0.50f;
    internal const float AbruptFadeDuration = 0.20f;
    internal const float LobbyRollbackDuration = 0.50f;
    internal const float LobbyWaitTimeout = 2.80f;
    internal const float RevealBeatDelay = 0.65f;
    internal const float RoundStartShowDuration = 4.00f;
    internal const float LateJoinShowDuration = 2.00f;
    internal const float PortraitFallbackDelay = 1.50f;
    internal const float HardTimeout = 10.00f;
    private const float AudioDuckDuration = 0.08f;

    private static readonly SoundPathSpecifier CrewIntroSound = new("/Audio/_Arcane/Effects/round_intro_crew.ogg");

    private enum IntroPhase : byte
    {
        Idle,
        PreFading,
        Rising,
        Revealed,
        RollingBack,
        Exiting,
    }

    private RoundIntroCard? _card;
    private RoundIntroEvent? _data;
    private EntityUid? _subject;
    private EntityUid? _rampAudio;
    private EntityUid? _revealAudio;
    private NetEntity? _dismissedEntity;
    private ScalingViewport? _pausedViewport;
    private TimeSpan _preFadeStartTime;
    private TimeSpan _rolledBackStartTime;
    private IntroPhase _phase = IntroPhase.Idle;

    private float _totalElapsed;
    private float _preFadeWaitElapsed;
    private float _showElapsed;
    private float _duckElapsed;
    private float _rampInitialGain = 1f;
    private bool _portraitAttached;
    private bool _revealTriggered;
    private bool _duckingRamp;
    private bool _isLateJoinPreFade;
    private bool _immediateViewportPause;
    private bool _resumeViewportBeforeExit;

    internal bool IsIntroActive => _card != null && _phase != IntroPhase.Idle;
    internal bool IsRevealed => _revealTriggered;

    public void OnSystemLoaded(RoundIntroSystem system)
    {
        system.IntroReceived += OnRoundIntro;
        system.LobbyJoined += OnLobbyJoined;
        system.LobbyStatusReceived += OnLobbyStatus;
        system.LobbyCountdownReceived += OnLobbyCountdown;
        LateJoinGui.AnyJobSelected += OnLateJoinJobSelected;
        _state.OnStateChanged += OnStateChanged;
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public void OnSystemUnloaded(RoundIntroSystem system)
    {
        system.IntroReceived -= OnRoundIntro;
        system.LobbyJoined -= OnLobbyJoined;
        system.LobbyStatusReceived -= OnLobbyStatus;
        system.LobbyCountdownReceived -= OnLobbyCountdown;
        LateJoinGui.AnyJobSelected -= OnLateJoinJobSelected;
        _state.OnStateChanged -= OnStateChanged;
        _client.RunLevelChanged -= OnRunLevelChanged;
        _dismissedEntity = null;
        _rolledBackStartTime = TimeSpan.Zero;
        Clear(preserveDismissed: false);
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel != ClientRunLevel.InGame)
        {
            _dismissedEntity = null;
            _rolledBackStartTime = TimeSpan.Zero;
            Clear(preserveDismissed: false);
        }
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (_card == null)
            return;

        if (args.NewState is GameplayState && args.OldState is LobbyState)
        {
            _card.SetPositionInParent(UIManager.RootControl.ChildCount - 1);
            if ((_card.BackdropAlpha >= 1f || _immediateViewportPause) && !_resumeViewportBeforeExit)
                SetViewportRenderPaused(true);
            return;
        }

        if (args.NewState is LobbyState)
        {
            if (_phase != IntroPhase.Idle && _phase != IntroPhase.RollingBack)
                BeginRollback();
            return;
        }

        Clear(preserveDismissed: false);
    }

    private void OnLobbyJoined()
    {
        _dismissedEntity = null;
        if (_card != null && _phase != IntroPhase.Idle && _phase != IntroPhase.RollingBack)
            BeginRollback();
    }

    private void OnLobbyStatus(TickerLobbyStatusEvent ev)
    {
        if (!ev.Paused && ev.YouAreReady)
            _rolledBackStartTime = TimeSpan.Zero;

        if (_phase == IntroPhase.PreFading && !ev.IsRoundStarted && (_isLateJoinPreFade || !ev.YouAreReady || ev.Paused))
            BeginRollback();
    }

    private void OnLobbyCountdown(TickerLobbyCountdownEvent ev)
    {
        if (!ev.Paused && ev.StartTime != _rolledBackStartTime)
            _rolledBackStartTime = TimeSpan.Zero;

        if (_phase == IntroPhase.PreFading && !_isLateJoinPreFade &&
            (ev.Paused || ev.StartTime > _timing.CurTime + TimeSpan.FromSeconds(PreFadeDuration + 0.25f)))
            BeginRollback();
    }

    private void OnLateJoinJobSelected((NetEntity Station, string JobId) selection)
    {
        if (!_configuration.GetCVar(ArcaneCVars.RoundIntro))
            return;

        if (_state.CurrentState is not LobbyState || _phase != IntroPhase.Idle)
            return;

        string? stationName = null;
        _ticker?.StationNames.TryGetValue(selection.Station, out stationName);

        BeginPreFade(
            PreFadeDuration,
            _preferences.Preferences?.SelectedCharacter.Name,
            stationName,
            lateJoin: true,
            startTime: TimeSpan.Zero);
    }

    private void OnRoundIntro(RoundIntroEvent ev)
    {
        if (_state.CurrentState is not (LobbyState or GameplayState))
            return;

        if (_dismissedEntity == ev.Entity)
            return;

        var reuseExistingCard = _card != null && _phase == IntroPhase.PreFading;
        if (!reuseExistingCard)
        {
            Clear(preserveDismissed: false);
            _card = CreateCard();
            _immediateViewportPause = true;
            _card.StartPreFade(AbruptFadeDuration);
        }

        _data = ev;
        _subject = null;
        _portraitAttached = false;
        _revealTriggered = false;
        _showElapsed = 0f;
        _isLateJoinPreFade = ev.LateJoin;
        _resumeViewportBeforeExit = false;

        _card!.ApplyRoleData(ev, _prototypes, _sprites);
        TryAttachPlayerPortrait(forceIfEntityExists: false);

        if (_state.CurrentState is GameplayState && (_card.BackdropAlpha >= 1f || _immediateViewportPause))
            SetViewportRenderPaused(true);

        if (!_card.MotionEnabled())
        {
            TriggerRevealBeat(immediateReducedMotion: true);
        }
        else
        {
            StartRampAudio();
            _phase = IntroPhase.Rising;
        }
    }

    private void StartRampAudio()
    {
        _rampAudio = _audio?.PlayGlobal(CrewIntroSound, Filter.Local(), false)?.Entity;
        if (_rampAudio is { } ramp && EntityManager.TryGetComponent<Robust.Shared.Audio.Components.AudioComponent>(ramp, out var audioComp))
            _rampInitialGain = audioComp.Gain;
        else
            _rampInitialGain = 1f;
    }

    private void TriggerRevealBeat(bool immediateReducedMotion = false)
    {
        if (_revealTriggered || _card == null)
            return;

        _revealTriggered = true;
        _phase = IntroPhase.Revealed;
        _card.TriggerReveal();

        if (_data?.RevealSound is { } revealSound)
        {
            _revealAudio = _audio?.PlayGlobal(revealSound, Filter.Local(), false)?.Entity;
            if (_rampAudio != null)
                StartRampDucking();
        }
        else if (immediateReducedMotion)
        {
            StartRampAudio();
        }
    }

    private RoundIntroCard CreateCard()
    {
        var card = new RoundIntroCard();
        card.SkipRequested += OnSkipRequested;
        UIManager.RootControl.AddChild(card);
        LayoutContainer.SetAnchorPreset(card, LayoutContainer.LayoutPreset.Wide);
        _totalElapsed = 0f;
        return card;
    }

    private void BeginPreFade(
        float duration,
        string? previewName,
        string? previewStation,
        bool lateJoin,
        TimeSpan startTime)
    {
        Clear(preserveDismissed: false);
        _card = CreateCard();
        _card.StartPreFade(duration);
        _card.ShowPreviewIdentity(previewName, previewStation);
        _preFadeStartTime = startTime;
        _preFadeWaitElapsed = 0f;
        _isLateJoinPreFade = lateJoin;
        _immediateViewportPause = false;
        _phase = IntroPhase.PreFading;
    }

    private void BeginRollback()
    {
        if (_card == null || _phase == IntroPhase.RollingBack)
            return;

        if (!_isLateJoinPreFade && _preFadeStartTime > TimeSpan.Zero)
            _rolledBackStartTime = _preFadeStartTime;

        StopRampAudio();
        StopRevealAudio();
        _data = null;
        _subject = null;
        _portraitAttached = false;
        _revealTriggered = false;
        _resumeViewportBeforeExit = false;
        _immediateViewportPause = false;
        SetViewportRenderPaused(false);

        _card.StartRollback(LobbyRollbackDuration);
        _phase = IntroPhase.RollingBack;
    }

    private void OnSkipRequested()
    {
        if (_card == null)
            return;

        if (_phase is IntroPhase.RollingBack or IntroPhase.Exiting)
            return;

        if (!_revealTriggered)
            StopRampAudio();

        if (_data != null)
            _dismissedEntity = _data.Entity;

        if (_phase == IntroPhase.PreFading && _state.CurrentState is LobbyState)
        {
            BeginRollback();
            return;
        }

        RequestExit();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var rawDt = Math.Max(0f, args.DeltaSeconds);
        if (_card == null || _phase == IntroPhase.Idle)
        {
            TryStartLobbyPreFade();
            return;
        }

        _totalElapsed += rawDt;
        if (_totalElapsed >= HardTimeout)
        {
            _dismissedEntity = _data?.Entity ?? _dismissedEntity;
            SetViewportRenderPaused(false);
            Clear(preserveDismissed: true);
            return;
        }

        if (_duckingRamp)
            AdvanceAudioDucking(rawDt);

        if (_resumeViewportBeforeExit)
        {
            _resumeViewportBeforeExit = false;
            _phase = IntroPhase.Exiting;
            if (_card.BeginExit())
                Clear(preserveDismissed: true, stopAudio: !_revealTriggered);
            return;
        }

        switch (_phase)
        {
            case IntroPhase.PreFading:
                UpdatePreFading(rawDt);
                break;

            case IntroPhase.Rising:
            case IntroPhase.Revealed:
                UpdateShow(rawDt);
                break;

            case IntroPhase.RollingBack:
                if (_card.AdvanceBackdrop(rawDt))
                    Clear(preserveDismissed: true);
                break;

            case IntroPhase.Exiting:
                if (_card.AdvanceExit(rawDt))
                    Clear(preserveDismissed: true, stopAudio: !_revealTriggered);
                break;
        }
    }

    private void TryStartLobbyPreFade()
    {
        if (!_configuration.GetCVar(ArcaneCVars.RoundIntro))
            return;

        if (_state.CurrentState is not LobbyState || _ticker == null)
            return;

        if (_ticker.IsGameStarted || !_ticker.AreWeReady || _ticker.Paused || _ticker.StartTime <= TimeSpan.Zero)
        {
            _rolledBackStartTime = TimeSpan.Zero;
            return;
        }

        if (_ticker.StartTime == _rolledBackStartTime)
            return;

        var remaining = (_ticker.StartTime - _timing.CurTime).TotalSeconds;
        if (remaining > PreFadeDuration || remaining < -1.0)
            return;

        BeginPreFade(
            PreFadeDuration,
            _preferences.Preferences?.SelectedCharacter.Name,
            null,
            lateJoin: false,
            startTime: _ticker.StartTime);
    }

    private void UpdatePreFading(float dt)
    {
        _card!.AdvanceBackdrop(dt);
        _preFadeWaitElapsed += dt;

        if (_state.CurrentState is GameplayState && _card.BackdropAlpha >= 1f)
            SetViewportRenderPaused(true);

        if (!_isLateJoinPreFade && _ticker != null && (!_ticker.AreWeReady || _ticker.Paused))
        {
            BeginRollback();
            return;
        }

        if (_preFadeWaitElapsed >= LobbyWaitTimeout && _state.CurrentState is LobbyState)
            BeginRollback();
    }

    private void UpdateShow(float dt)
    {
        if (_subject is { } currentSubject && _player.LocalEntity != currentSubject)
        {
            Clear(preserveDismissed: true);
            return;
        }

        var card = _card!;
        card.AdvanceBackdrop(dt);

        if (_state.CurrentState is GameplayState && (card.BackdropAlpha >= 1f || _immediateViewportPause))
            SetViewportRenderPaused(true);

        var clampedDt = Math.Min(dt, RoundIntroCard.MaxAnimationFrameTime);
        _showElapsed += clampedDt;
        card.AdvanceTimeline(clampedDt);

        if (!_portraitAttached)
            TryAttachPlayerPortrait(_showElapsed >= PortraitFallbackDelay);

        if (!_revealTriggered && _showElapsed >= RevealBeatDelay)
            TriggerRevealBeat();

        var requiredHold = _data?.LateJoin == true ? LateJoinShowDuration : RoundStartShowDuration;
        if (_revealTriggered
            && _showElapsed >= requiredHold
            && _state.CurrentState is GameplayState
            && _subject is { } subject
            && _player.LocalEntity == subject)
        {
            _dismissedEntity = _data?.Entity ?? _dismissedEntity;
            RequestExit();
        }
    }

    private void TryAttachPlayerPortrait(bool forceIfEntityExists)
    {
        if (_data == null || _card == null)
            return;

        if (!EntityManager.TryGetEntity(_data.Entity, out var resolved) || resolved is not { } playerEntity)
            return;

        if (_player.LocalEntity != playerEntity)
            return;

        _subject = playerEntity;
        if (forceIfEntityExists || PortraitReady(playerEntity))
        {
            _card.SetPortrait(playerEntity);
            _portraitAttached = true;
        }
    }

    private bool PortraitReady(EntityUid entity)
    {
        if (_sprites == null)
            return true;

        if (!EntityManager.TryGetComponent<SpriteComponent>(entity, out var sprite) ||
            _sprites.GetLocalBounds((entity, sprite)).Size == Vector2.Zero)
            return false;

        return !_sprites.TryGetLayer((entity, sprite), HumanoidVisualLayers.Chest, out var chest, false) ||
               !chest.Blank;
    }

    private void RequestExit()
    {
        if (_card == null)
            return;

        SetViewportRenderPaused(false);
        if (!_card.CanAnimateExit())
        {
            Clear(preserveDismissed: true, stopAudio: !_revealTriggered);
            return;
        }

        // Wait one frame after resuming viewport rendering so the world target is fresh before dissolving.
        _resumeViewportBeforeExit = true;
    }

    private void SetViewportRenderPaused(bool paused)
    {
        if (!paused)
        {
            if (_pausedViewport != null)
            {
                _pausedViewport.RenderPaused = false;
                _pausedViewport = null;
            }

            if (UIManager.ActiveScreen?.GetWidget<MainViewport>()?.Viewport is { } activeViewport)
                activeViewport.RenderPaused = false;
            return;
        }

        if (_pausedViewport != null)
        {
            _pausedViewport.RenderPaused = true;
            return;
        }

        var viewport = UIManager.ActiveScreen?.GetWidget<MainViewport>()?.Viewport;
        if (viewport == null)
            return;

        viewport.RenderPaused = true;
        _pausedViewport = viewport;
    }

    private void StartRampDucking()
    {
        if (_rampAudio == null || _audio == null)
            return;

        _duckingRamp = true;
        _duckElapsed = 0f;
    }

    private void AdvanceAudioDucking(float dt)
    {
        if (_rampAudio is not { } ramp || _audio == null ||
            !EntityManager.TryGetComponent<Robust.Shared.Audio.Components.AudioComponent>(ramp, out var comp))
        {
            _duckingRamp = false;
            _rampAudio = null;
            return;
        }

        _duckElapsed += dt;
        var ratio = Math.Clamp(1f - _duckElapsed / AudioDuckDuration, 0f, 1f);
        _audio.SetGain(ramp, _rampInitialGain * ratio, comp);

        if (ratio <= 0f)
        {
            _audio.Stop(ramp, comp);
            _rampAudio = null;
            _duckingRamp = false;
        }
    }

    private void StopRampAudio()
    {
        _duckingRamp = false;
        if (_rampAudio is { } ramp && _audio != null)
            _audio.Stop(ramp);
        _rampAudio = null;
    }

    private void StopRevealAudio()
    {
        if (_revealAudio is { } reveal && _audio != null)
            _audio.Stop(reveal);
        _revealAudio = null;
    }

    private void Clear(bool preserveDismissed, bool stopAudio = true)
    {
        SetViewportRenderPaused(false);
        if (stopAudio)
        {
            StopRampAudio();
            StopRevealAudio();
        }
        else
        {
            _duckingRamp = false;
            _rampAudio = null;
            _revealAudio = null;
        }

        if (_card != null)
        {
            _card.SkipRequested -= OnSkipRequested;
            _card.DisposeResources();
            _card.Orphan();
            _card = null;
        }

        _data = null;
        _subject = null;
        _phase = IntroPhase.Idle;
        _totalElapsed = 0f;
        _preFadeWaitElapsed = 0f;
        _showElapsed = 0f;
        _duckElapsed = 0f;
        _portraitAttached = false;
        _revealTriggered = false;
        _duckingRamp = false;
        _isLateJoinPreFade = false;
        _immediateViewportPause = false;
        _resumeViewportBeforeExit = false;

        if (!preserveDismissed)
            _dismissedEntity = null;
    }
}
