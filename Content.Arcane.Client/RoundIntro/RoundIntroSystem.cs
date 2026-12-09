using Content.Arcane.Shared.RoundIntro;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Plays a local, skippable role intro over the usual join flow. The overlay never controls admission to gameplay.
/// </summary>
public sealed partial class RoundIntroSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private const float PortraitTimeout = 2f;
    private const float IntroTime = 0.26f;
    private const float OutroTime = 0.58f;
    private const float HoldTime = 3f;

    private RoundIntroCard? _card;
    private RoundIntroEvent? _pending;
    private EntityUid? _preview;
    private EntityUid? _subject;
    private float _elapsed;
    private float _loadingElapsed;
    private float _hold;
    private bool _skip;
    private bool _reducedMotion;

    public override void Initialize()
    {
        SubscribeNetworkEvent<RoundIntroEvent>(OnRoundIntro);
        SubscribeNetworkEvent<TickerJoinLobbyEvent>(_ => Clear());
        _state.OnStateChanged += OnStateChanged;
    }

    public override void Shutdown()
    {
        _state.OnStateChanged -= OnStateChanged;
        Clear();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (_card == null)
            return;

        if (args.NewState is GameplayState && args.OldState is LobbyState)
            _card.SetPositionInParent(_ui.RootControl.ChildCount - 1);
        else
            Clear();
    }

    private void OnRoundIntro(RoundIntroEvent ev)
    {
        if (_state.CurrentState is not (LobbyState or GameplayState))
            return;

        Clear();
        _pending = ev;
        _reducedMotion = _cfg.GetCVar(CCVars.ReducedMotion);
        _card = new RoundIntroCard();
        _card.SkipRequested += OnSkipRequested;
        _card.SetOpacity(1f, 0f);
        _ui.RootControl.AddChild(_card);
    }

    private void OnSkipRequested()
    {
        _skip = true;
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_card == null)
            return;

        if (_skip)
        {
            Clear();
            return;
        }

        if (_pending is { } data)
        {
            _loadingElapsed += frameTime;
            if (TryGetEntity(data.Entity, out var playerEntity) && _player.LocalEntity == playerEntity)
            {
                _subject = playerEntity;
                EntityUid? portrait = null;
                if (data.Job is { } jobId && _prototypes.TryIndex(jobId, out var job) &&
                    job.JobPreviewEntity is { } preview && _prototypes.HasIndex(preview))
                {
                    _preview = Spawn(preview, MapCoordinates.Nullspace);
                    portrait = _preview;
                }
                else if (HasComp<SpriteComponent>(playerEntity))
                {
                    portrait = playerEntity;
                }

                if (portrait == null && _loadingElapsed < PortraitTimeout)
                    return;

                _card.ShowRole(data, portrait, _prototypes, _sprites);
                _hold = HoldTime + (data.Colleagues.Length > 0 ? 1f : 0f);
                _pending = null;
            }
            else if (_loadingElapsed >= PortraitTimeout)
            {
                Clear();
            }

            return;
        }

        if (_player.LocalEntity != _subject)
        {
            Clear();
            return;
        }

        _elapsed += frameTime;
        var fadeIn = _reducedMotion ? 0f : IntroTime;
        var fadeOut = _reducedMotion ? 0f : OutroTime;
        if (_elapsed >= fadeIn + _hold + fadeOut)
        {
            Clear();
            return;
        }

        var opacity = fadeIn > 0 ? Ease(Math.Clamp(_elapsed / fadeIn, 0f, 1f)) : 1f;
        var background = fadeOut > 0 ? 1f - Ease(Math.Clamp((_elapsed - fadeIn - _hold) / fadeOut, 0f, 1f)) : 1f;
        _card.SetOpacity(background, opacity);
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private void Clear()
    {
        if (_card != null)
        {
            _card.SkipRequested -= OnSkipRequested;
            _card.Orphan();
            _card = null;
        }

        if (_preview is { } preview)
            QueueDel(preview);

        _preview = null;
        _pending = null;
        _subject = null;
        _elapsed = 0f;
        _loadingElapsed = 0f;
        _skip = false;
    }
}
