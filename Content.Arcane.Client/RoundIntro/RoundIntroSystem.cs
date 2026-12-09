using Content.Arcane.Shared.RoundIntro;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Map;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Plays a local, skippable role intro over the usual join flow. The overlay never controls admission to gameplay.
/// </summary>
public sealed partial class RoundIntroSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private const float PortraitTimeout = 2f;
    private const float HoldTime = 3f;

    private RoundIntroCard? _card;
    private RoundIntroEvent? _pending;
    private EntityUid? _preview;
    private EntityUid? _subject;
    private float _loadingElapsed;
    private float _hold;
    private bool _skip;
    private bool _closing;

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
        _card = new RoundIntroCard();
        _card.SkipRequested += OnSkipRequested;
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
            if (_state.CurrentState is GameplayState &&
                TryGetEntity(data.Entity, out var resolved) && resolved is { } playerEntity &&
                _player.LocalEntity == playerEntity)
            {
                _subject = playerEntity;
                EntityUid? portrait = null;
                if (data.Job is { } jobId && _prototypes.TryIndex(jobId, out var job) &&
                    job.JobPreviewEntity is { } preview && _prototypes.HasIndex(preview))
                {
                    _preview = Spawn(preview, MapCoordinates.Nullspace);
                    portrait = _preview;
                }
                else if (PortraitReady(playerEntity))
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

        if (_closing)
        {
            if (_card.AdvanceExit(frameTime))
                Clear();

            return;
        }

        // Reading time starts only once every element is fully visible.
        if (!_card.AdvanceEntrance(frameTime))
            return;

        _hold -= Math.Min(frameTime, RoundIntroCard.MaxEntranceFrameTime);
        if (_hold > 0)
            return;

        _closing = true;
        if (_card.BeginExit())
            Clear();
    }

    private bool PortraitReady(EntityUid entity)
    {
        if (!TryComp<SpriteComponent>(entity, out var sprite) ||
            _sprites.GetLocalBounds((entity, sprite)).Size == Vector2.Zero)
            return false;

        // During the initial state transfer, the body can exist before its organ visuals.
        // Equipment alone must not start the reveal while the humanoid torso is still blank.
        return !_sprites.TryGetLayer((entity, sprite), HumanoidVisualLayers.Chest, out var chest, false) ||
            !chest.Blank;
    }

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
        _loadingElapsed = 0f;
        _skip = false;
        _closing = false;
    }
}
