using Content.Arcane.Shared.RoundIntro;
using Content.Client.UserInterface.Motion;
using Content.Shared.Body;
using Content.Shared.CCVar;
using Content.Shared.Clothing;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Among Us-style full-screen round introduction overlay with GLSL lighting beam,
///     background antagonist emblem, client-local colleague lineup, and input containment.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class RoundIntroCard : Control
{
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceCache _resources = default!;

    internal const float MaxAnimationFrameTime = 1f / 30f;

    private const float BeamExpandDuration = 0.50f;
    private const float TitleRevealDuration = 0.32f;
    private const float EmblemRevealDuration = 0.36f;
    private const float PortraitZoomDuration = 0.48f;
    private const float ColleagueWaveStep = 0.036f;
    private const float ColleagueWaveDuration = 0.28f;
    private const float TargetEmblemAlpha = 0.24f;
    private const float ExitDurationSeconds = 1.00f;

    private static readonly Vector2[] GlowOffsets =
    [
        new(-2f, 0f),
        new(2f, 0f),
        new(0f, -2f),
        new(0f, 2f),
    ];

    private sealed class TitleTextControl : Control
    {
        private readonly Label[] _glows = new Label[4];
        private readonly Label _shadow;
        private readonly Label _main;

        public string Text
        {
            get => _main.Text ?? string.Empty;
            set
            {
                _main.Text = value;
                _shadow.Text = value;
                foreach (var glow in _glows)
                    glow.Text = value;
                InvalidateMeasure();
            }
        }

        public TitleTextControl()
        {
            MouseFilter = MouseFilterMode.Ignore;
            for (var i = 0; i < _glows.Length; i++)
            {
                _glows[i] = new Label { MouseFilter = MouseFilterMode.Ignore, Align = Label.AlignMode.Center };
                AddChild(_glows[i]);
            }

            _shadow = new Label { MouseFilter = MouseFilterMode.Ignore, Align = Label.AlignMode.Center };
            AddChild(_shadow);

            _main = new Label { MouseFilter = MouseFilterMode.Ignore, Align = Label.AlignMode.Center };
            AddChild(_main);
        }

        public void SetFont(Font font)
        {
            _main.FontOverride = font;
            _shadow.FontOverride = font;
            foreach (var glow in _glows)
                glow.FontOverride = font;
            InvalidateMeasure();
        }

        public void SetColors(Color titleColor, Color glowColor, float alpha)
        {
            var clamped = Math.Clamp(alpha, 0f, 1f);
            _main.FontColorOverride = titleColor.WithAlpha(clamped);
            _shadow.FontColorOverride = Color.Black.WithAlpha(clamped * 0.78f);
            var glowWithAlpha = glowColor.WithAlpha(clamped * 0.38f);
            foreach (var glow in _glows)
                glow.FontColorOverride = glowWithAlpha;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            _main.Measure(availableSize);
            return _main.DesiredSize + new Vector2(6f, 6f);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            for (var i = 0; i < _glows.Length; i++)
                _glows[i].Arrange(UIBox2.FromDimensions(GlowOffsets[i], finalSize));

            _shadow.Arrange(UIBox2.FromDimensions(new Vector2(0f, 3f), finalSize));
            _main.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
            return finalSize;
        }
    }

    private sealed class ColleagueSlot
    {
        public required SpriteView Sprite;
        public required int PairIndex;
        public required float SideSign;
        public float WaveProgress;
    }

    private readonly UiMotionTransition _backdropTransition;
    private readonly UiMotionTransition _exitTransition;
    private readonly List<ColleagueSlot> _colleagueSlots = new();
    private readonly List<EntityUid> _colleagueDummies = new();
    private readonly float[] _rawOffsets = new float[10];
    private readonly TitleTextControl _titleText;

    private RoundIntroRoleVisual _theme = RoundIntroTheme.Crew;
    private FontResource? _boldFont;
    private FontResource? _regularFont;
    private bool _compactFontsLoaded;
    private bool _compactMode;
    private float _backdropAlpha;
    private float _exitAlpha = 1f;
    private float _timelineTime;
    private float _revealElapsed;
    private float _emblemScale = 1f;
    private float _titleOffsetY;
    private bool _roleApplied;
    private bool _revealed;
    private bool _skipOnce;
    private string _pendingTitle = string.Empty;

    public event Action? SkipRequested;

    public float BackdropAlpha => _backdropAlpha;
    public bool IsBackdropFinished => _backdropTransition.Finished;
    public bool IsRevealed => _revealed;

    internal IReadOnlyList<EntityUid> ColleagueDummies => _colleagueDummies;
    internal EntityUid? PortraitEntity => Portrait.Entity?.Owner;
    internal string CurrentTitleText => _titleText.Text;
    internal bool IsTitleVisible => TitleLayer.Visible;
    internal bool HasEmblemTexture => AntagEmblem.Texture != null && AntagEmblem.Visible;
    internal Color CurrentBeamColor => _theme.BeamColor;

    internal bool DispatchTestKeyBindDown(GUIBoundKeyEventArgs args)
    {
        KeyBindDown(args);
        return args.Handled;
    }

    public RoundIntroCard()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);

        _backdropTransition = new UiMotionTransition(_configuration);
        _exitTransition = new UiMotionTransition(_configuration);

        _titleText = new TitleTextControl();
        TitleLayer.AddChild(_titleText);
        TitleLayer.Visible = false;

        Skip.OnPressed += _ => RequestSkipOnce();
        LoadFontsIfAvailable();
        ApplyResponsiveTypography(compact: false, compactTitle: false, force: true);
    }

    private void LoadFontsIfAvailable()
    {
        if (_resources.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf", out var bold))
            _boldFont = bold;
        if (_resources.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf", out var regular))
            _regularFont = regular;
    }

    public bool MotionEnabled()
    {
        return UiMotionSettings.IsEnabled(_configuration, UiMotionSettings.Windows)
               && !_configuration.GetCVar(CCVars.ReducedMotion);
    }

    public bool CanAnimateExit()
    {
        return MotionEnabled() && _configuration.GetCVar(UiMotionSettings.AnimateClosing);
    }

    public void StartPreFade(float durationSeconds)
    {
        _skipOnce = false;
        _exitAlpha = 1f;
        var profile = UiMotionProfile.Standard with
        {
            EnterDuration = TimeSpan.FromSeconds(Math.Max(0f, durationSeconds)),
            EnterEffectDuration = TimeSpan.FromSeconds(Math.Max(0f, durationSeconds)),
            Sequence = false,
        };
        _backdropTransition.Start(profile, true, _backdropAlpha, 0f);
        if (!MotionEnabled())
            _backdropTransition.Finish();

        ApplyBackdropState();
    }

    public void StartRollback(float durationSeconds)
    {
        ClearColleagues();
        Portrait.SetEntity(null);
        Portrait.Visible = false;
        TitleLayer.Visible = false;
        _titleText.Text = string.Empty;
        _pendingTitle = string.Empty;
        AntagEmblem.Visible = false;
        IdentityStack.Visible = false;
        _revealed = false;
        _roleApplied = false;

        var profile = UiMotionProfile.Standard with
        {
            ExitDuration = TimeSpan.FromSeconds(Math.Max(0f, durationSeconds)),
            ExitEffectDuration = TimeSpan.FromSeconds(Math.Max(0f, durationSeconds)),
            Sequence = false,
        };
        _backdropTransition.Start(profile, false, _backdropAlpha, 0f);
        if (!MotionEnabled())
            _backdropTransition.Finish();

        ApplyBackdropState();
    }

    public bool AdvanceBackdrop(float frameTime)
    {
        if (_backdropTransition.Finished)
            return true;

        if (!MotionEnabled())
            _backdropTransition.Finish();
        else
            _backdropTransition.Advance(frameTime);

        ApplyBackdropState();
        return _backdropTransition.Finished;
    }

    public void ShowPreviewIdentity(string? characterName, string? stationName)
    {
        if (_roleApplied)
            return;

        CharacterName.Text = characterName ?? string.Empty;
        CharacterName.Visible = !string.IsNullOrEmpty(characterName);
        StationName.Text = stationName ?? string.Empty;
        StationName.Visible = !string.IsNullOrEmpty(stationName);
        RoleRow.Visible = false;
        IdentityStack.Visible = CharacterName.Visible || StationName.Visible;
        UpdateVisualState();
    }

    public void ApplyRoleData(RoundIntroEvent data, IPrototypeManager prototypes, SpriteSystem? sprites)
    {
        ClearColleagues();

        _roleApplied = true;
        _revealed = false;
        _timelineTime = 0f;
        _revealElapsed = 0f;
        _emblemScale = 0.92f;
        _titleOffsetY = 0f;

        _theme = RoundIntroTheme.Resolve(data.Antagonist);
        BeamBackdrop.BeamColor = _theme.BeamColor;

        // Keep title hidden and blank until TriggerReveal fires on the impact beat.
        TitleLayer.Visible = false;
        _titleText.Text = string.Empty;
        _pendingTitle = ResolveTitleText(data, prototypes);

        var emblemTexture = data.Antagonist != null
            ? RoundIntroTheme.ResolveEmblemTexture(_theme, _resources, prototypes, sprites)
            : null;
        AntagEmblem.Texture = emblemTexture;
        AntagEmblem.Visible = false;

        CharacterName.Text = data.Name;
        CharacterName.Visible = !string.IsNullOrEmpty(data.Name);
        StationName.Text = data.Station ?? string.Empty;
        StationName.Visible = !string.IsNullOrEmpty(data.Station);

        if (data.Job is { } jobId && prototypes.TryIndex(jobId, out var job))
        {
            RoleName.Text = data.AlternateTitle is { } titleId && prototypes.TryIndex(titleId, out var title)
                ? title.LocalizedName(data.TitleGender)
                : job.LocalizedName;

            if (sprites != null && prototypes.TryIndex(job.Icon, out var icon))
            {
                RoleIcon.Texture = sprites.Frame0(icon.Icon);
                RoleIcon.Visible = true;
            }
            else
            {
                RoleIcon.Visible = false;
            }

            RoleRow.Visible = true;
        }
        else
        {
            RoleRow.Visible = false;
        }

        IdentityStack.Visible = true;

        if (!data.LateJoin && data.Colleagues.Length > 0)
            SpawnColleagues(data.Colleagues, data.ExtraColleagueCount, prototypes);
        else
            OverflowLabel.Visible = false;

        if (!MotionEnabled())
            TriggerReveal();

        UpdateVisualState();
        InvalidateArrange();
    }

    public void SetPortrait(EntityUid? entity)
    {
        Portrait.SetEntity(entity);
        Portrait.Visible = entity != null;
        UpdateVisualState();
        InvalidateArrange();
    }

    public void AdvanceTimeline(float frameTime)
    {
        var dt = Math.Clamp(frameTime, 0f, MaxAnimationFrameTime);
        if (!MotionEnabled())
        {
            if (!_revealed && _roleApplied)
                TriggerReveal();

            _timelineTime = 2f;
            _revealElapsed = 1f;
            UpdateVisualState();
            return;
        }

        _timelineTime += dt;
        if (_revealed)
            _revealElapsed += dt;

        UpdateVisualState();
    }

    public void TriggerReveal()
    {
        if (_revealed)
            return;

        _revealed = true;
        _revealElapsed = MotionEnabled() ? 0f : 1f;
        _titleText.Text = _pendingTitle;
        TitleLayer.Visible = !string.IsNullOrEmpty(_pendingTitle);
        AntagEmblem.Visible = AntagEmblem.Texture != null;
        UpdateVisualState();
        InvalidateArrange();
    }

    public bool BeginExit()
    {
        var profile = UiMotionProfile.Standard with
        {
            ExitDuration = TimeSpan.FromSeconds(ExitDurationSeconds),
            ExitEffectDuration = TimeSpan.FromSeconds(ExitDurationSeconds),
            Sequence = false,
        };
        _exitTransition.Start(profile, false, 1f, 0f);
        return AdvanceExit(0f);
    }

    public bool AdvanceExit(float frameTime)
    {
        if (!CanAnimateExit())
            _exitTransition.Finish();
        else
            _exitTransition.Advance(Math.Max(0f, frameTime));

        _exitAlpha = Math.Clamp(_exitTransition.Opacity, 0f, 1f);
        _backdropAlpha = _exitAlpha;
        ApplyBackdropState();
        UpdateVisualState();
        return _exitTransition.Finished;
    }

    public void DisposeResources()
    {
        Portrait.SetEntity(null);
        ClearColleagues();
        VignetteBackdrop.DisposeShader();
        BeamBackdrop.DisposeShader();
    }

    [Obsolete("Use DisposeResources")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            DisposeResources();

        base.Dispose(disposing);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.Use)
        {
            RequestSkipOnce();
            args.Handle();
        }
        else if (IsPointerBind(args.Function))
        {
            args.Handle();
        }
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (IsPointerBind(args.Function))
            args.Handle();
    }

    private void RequestSkipOnce()
    {
        if (_skipOnce)
            return;

        _skipOnce = true;
        SkipRequested?.Invoke();
    }

    private static bool IsPointerBind(BoundKeyFunction function)
    {
        return function == EngineKeyFunctions.UIClick
               || function == EngineKeyFunctions.UIRightClick
               || function == EngineKeyFunctions.Use
               || function == EngineKeyFunctions.UseSecondary;
    }

    private string ResolveTitleText(RoundIntroEvent data, IPrototypeManager prototypes)
    {
        if (data.Antagonist is { } antagId && prototypes.TryIndex(antagId, out var antag))
            return Loc.GetString(antag.Name).ToUpperInvariant();

        if (data.Antagonist is { } rawId)
            return rawId.Id.ToUpperInvariant();

        return Loc.GetString("arcane-round-intro-crew").ToUpperInvariant();
    }

    private void SpawnColleagues(
        RoundIntroColleague[] colleagues,
        int extraColleagueCount,
        IPrototypeManager prototypes)
    {
        var count = Math.Min(colleagues.Length, 20);
        var visualBody = _entities.System<SharedVisualBodySystem>();
        var humanoidProfile = _entities.System<HumanoidProfileSystem>();
        var stationSpawning = _entities.System<StationSpawningSystem>();

        // Add back-to-front so inner pairs overlap outer shoulders cleanly.
        for (var i = count - 1; i >= 0; i--)
        {
            var colleague = colleagues[i];
            var pair = i / 2;
            var sideSign = (i % 2 == 0) ? -1f : 1f;

            var dummy = CreateColleagueDummy(colleague, prototypes, visualBody, humanoidProfile, stationSpawning);
            if (dummy == null)
                continue;

            var view = new SpriteView
            {
                OverrideDirection = Direction.South,
                Stretch = SpriteView.StretchMode.Fit,
                MouseFilter = MouseFilterMode.Ignore,
            };
            view.SetEntity(dummy);

            LineupStage.AddChild(view);
            _colleagueDummies.Add(dummy.Value);
            _colleagueSlots.Add(new ColleagueSlot
            {
                Sprite = view,
                PairIndex = pair,
                SideSign = sideSign,
                WaveProgress = MotionEnabled() ? 0f : 1f,
            });
        }

        // Keep OverflowLabel and central Portrait above every colleague layer.
        OverflowLabel.SetPositionInParent(LineupStage.ChildCount - 1);
        Portrait.SetPositionInParent(LineupStage.ChildCount - 1);

        if (extraColleagueCount > 0)
        {
            OverflowLabel.Text = Loc.GetString("arcane-round-intro-more", ("count", extraColleagueCount));
            OverflowLabel.Visible = true;
        }
        else
        {
            OverflowLabel.Visible = false;
        }
    }

    private EntityUid? CreateColleagueDummy(
        RoundIntroColleague colleague,
        IPrototypeManager prototypes,
        SharedVisualBodySystem visualBody,
        HumanoidProfileSystem humanoidProfile,
        StationSpawningSystem stationSpawning)
    {
        prototypes.TryIndex(colleague.Job, out var job);

        EntityUid dummy;
        HumanoidCharacterProfile? visualProfile = null;
        var specialEntity = job?.JobPreviewEntity ?? (EntProtoId?) job?.JobEntity;
        if (specialEntity is { } protoId && prototypes.HasIndex(protoId))
        {
            dummy = _entities.SpawnEntity(protoId, MapCoordinates.Nullspace);
        }
        else
        {
            var species = prototypes.TryIndex(colleague.Appearance.Species, out var speciesProto)
                ? speciesProto
                : prototypes.Index(HumanoidCharacterProfile.DefaultSpecies);
            dummy = _entities.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);

            visualProfile = new HumanoidCharacterProfile()
                .WithSpecies(species.ID)
                .WithSex(colleague.Appearance.Sex)
                .WithScale(colleague.Appearance.Scale)
                .WithCharacterAppearance(colleague.Appearance.Appearance);
            visualBody.ApplyProfileTo(dummy, visualProfile);

            if (_entities.HasComponent<VisualBodyComponent>(dummy))
                humanoidProfile.SetGrowthVisualScale(dummy, new Vector2(colleague.Appearance.Scale, colleague.Appearance.Scale));

            if (_entities.TryGetComponent<HumanoidProfileComponent>(dummy, out var profileComp))
                profileComp.Customization = colleague.Appearance.Customization;
        }

        if (job != null && visualProfile != null)
        {
            var roleLoadoutId = LoadoutSystem.GetJobPrototype(job.ID);
            if (prototypes.TryIndex<RoleLoadoutPrototype>(roleLoadoutId, out var roleLoadoutProto))
            {
                var loadout = visualProfile.GetLoadoutOrDefault(roleLoadoutId, null, visualProfile.Species, _entities, prototypes);
                stationSpawning.EquipRoleLoadout(dummy, loadout, roleLoadoutProto);
            }
        }

        if (job?.StartingGear != null)
            stationSpawning.EquipStartingGear(dummy, job.StartingGear, raiseEvent: false);

        return dummy;
    }

    private void ClearColleagues()
    {
        foreach (var slot in _colleagueSlots)
        {
            slot.Sprite.SetEntity(null);
            slot.Sprite.Orphan();
        }
        _colleagueSlots.Clear();

        foreach (var dummy in _colleagueDummies)
        {
            if (_entities.EntityExists(dummy))
                _entities.DeleteEntity(dummy);
        }
        _colleagueDummies.Clear();

        OverflowLabel.Visible = false;
    }

    private void ApplyBackdropState()
    {
        var alpha = _exitAlpha < 1f ? _exitAlpha : Math.Clamp(_backdropTransition.Opacity, 0f, 1f);
        _backdropAlpha = alpha;
        VignetteBackdrop.BackdropAlpha = alpha;
        BeamBackdrop.BackdropAlpha = alpha;
        Skip.Modulate = Color.White.WithAlpha(alpha);
    }

    private void UpdateVisualState()
    {
        var motion = MotionEnabled();
        var baseScale = Height < 440f ? 3.2f : 5.0f;

        if (!_roleApplied)
        {
            var identityFade = _backdropAlpha;
            CharacterName.Modulate = Color.White.WithAlpha(identityFade);
            StationName.Modulate = Color.White.WithAlpha(identityFade);
            BeamBackdrop.BeamExpand = 0f;
            BeamBackdrop.BeamIntensity = 0f;
            return;
        }

        // Portrait zoom-in (4.4 -> 5.0) and fade during initial build-up.
        var portraitProgress = motion ? EaseOutCubic(Math.Clamp(_timelineTime / PortraitZoomDuration, 0f, 1f)) : 1f;
        var portraitFactor = 0.88f + 0.12f * portraitProgress;
        Portrait.Scale = new Vector2(baseScale * portraitFactor);
        Portrait.Modulate = Color.White.WithAlpha(portraitProgress * _exitAlpha);

        // Identity text & role row fade-in cleanly without waiting for portrait bounds.
        var nameFade = motion ? EaseOutCubic(Math.Clamp(_timelineTime / 0.25f, 0f, 1f)) : 1f;
        var roleFade = motion ? EaseOutCubic(Math.Clamp((_timelineTime - 0.12f) / 0.28f, 0f, 1f)) : 1f;
        CharacterName.Modulate = Color.White.WithAlpha(nameFade * _exitAlpha);
        StationName.Modulate = Color.White.WithAlpha(nameFade * _exitAlpha);
        RoleName.Modulate = Color.White.WithAlpha(roleFade * _exitAlpha);
        RoleIcon.Modulate = Color.White.WithAlpha(roleFade * _exitAlpha);

        // Colleague outward wave from center.
        var maxWave = 0f;
        var waveChanged = false;
        foreach (var slot in _colleagueSlots)
        {
            var waveP = motion
                ? EaseOutCubic(Math.Clamp((_timelineTime - slot.PairIndex * ColleagueWaveStep) / ColleagueWaveDuration, 0f, 1f))
                : 1f;
            if (MathF.Abs(slot.WaveProgress - waveP) > 0.0005f)
            {
                slot.WaveProgress = waveP;
                waveChanged = true;
            }

            maxWave = MathF.Max(maxWave, waveP);
            var brightness = 0.28f + 0.57f * MathF.Pow(0.77f, slot.PairIndex);
            slot.Sprite.Modulate = new Color(brightness, brightness, brightness, waveP * _exitAlpha);
        }

        if (OverflowLabel.Visible)
        {
            var overflowAlpha = _colleagueSlots.Count > 0 ? maxWave : 1f;
            OverflowLabel.Modulate = Color.White.WithAlpha(overflowAlpha * _exitAlpha);
        }

        // Reveal beat: beam sweep, ±15% breathing, CAPS title, and background antagonist emblem.
        if (_revealed)
        {
            var beamExpand = motion ? EaseOutQuint(Math.Clamp(_revealElapsed / BeamExpandDuration, 0f, 1f)) : 1f;
            var revealFade = motion ? EaseOutCubic(Math.Clamp(_revealElapsed / TitleRevealDuration, 0f, 1f)) : 1f;
            var breath = motion ? 1f + 0.15f * MathF.Sin(_revealElapsed * 2.4f) : 1f;

            BeamBackdrop.BeamExpand = beamExpand;
            BeamBackdrop.BeamIntensity = revealFade * breath;

            _titleText.SetColors(_theme.TitleColor, _theme.GlowColor, revealFade * _exitAlpha);
            var nextTitleOffsetY = motion ? -8f * (1f - revealFade) : 0f;
            if (MathF.Abs(_titleOffsetY - nextTitleOffsetY) > 0.05f)
            {
                _titleOffsetY = nextTitleOffsetY;
                waveChanged = true;
            }

            if (AntagEmblem.Visible)
            {
                var emblemP = motion ? EaseOutCubic(Math.Clamp(_revealElapsed / EmblemRevealDuration, 0f, 1f)) : 1f;
                var nextScale = 0.92f + 0.08f * emblemP;
                if (MathF.Abs(_emblemScale - nextScale) > 0.0005f)
                {
                    _emblemScale = nextScale;
                    waveChanged = true;
                }

                var tint = Color.InterpolateBetween(Color.White, _theme.BeamColor, 0.45f);
                AntagEmblem.Modulate = tint.WithAlpha(emblemP * TargetEmblemAlpha * _exitAlpha);
            }
        }
        else
        {
            BeamBackdrop.BeamExpand = 0f;
            BeamBackdrop.BeamIntensity = 0f;
            _titleText.SetColors(_theme.TitleColor, _theme.GlowColor, 0f);
        }

        if (waveChanged)
            InvalidateArrange();
    }

    protected override void Resized()
    {
        base.Resized();
        ApplyResponsiveTypography(Height < 440f, Height < 540f || Width < 720f, force: false);
        UpdateVisualState();
    }

    private void ApplyResponsiveTypography(bool compact, bool compactTitle, bool force)
    {
        if (!force && _compactMode == compact && _compactFontsLoaded == compactTitle)
            return;

        _compactMode = compact;
        _compactFontsLoaded = compactTitle;

        if (_boldFont != null)
        {
            _titleText.SetFont(new VectorFont(_boldFont, compactTitle ? 42 : 64));
            CharacterName.FontOverride = new VectorFont(_boldFont, compact ? 24 : 30);
            RoleName.FontOverride = new VectorFont(_boldFont, compact ? 16 : 20);
            OverflowLabel.FontOverride = new VectorFont(_boldFont, compact ? 14 : 18);
        }

        if (_regularFont != null)
            StationName.FontOverride = new VectorFont(_regularFont, compact ? 14 : 16);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var w = MathF.Max(1f, finalSize.X);
        var h = MathF.Max(1f, finalSize.Y);
        var compact = h < 440f;
        ApplyResponsiveTypography(compact, h < 540f || w < 720f, force: false);

        var stageCenterY = h * 0.48f;
        var basePortraitScale = compact ? 3.2f : 5.0f;
        var beamHalfHeightPx = compact ? 76f : 112f;

        VignetteBackdrop.BeamCenterY = stageCenterY / h;
        BeamBackdrop.BeamCenterY = stageCenterY / h;
        BeamBackdrop.BeamHalfHeight = Math.Clamp(beamHalfHeightPx / h, 0.10f, 0.25f);

        VignetteBackdrop.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        BeamBackdrop.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));

        if (AntagEmblem.Visible && AntagEmblem.Texture is { } emblemTex)
        {
            var centralHeight = 32f * basePortraitScale;
            var emblemH = centralHeight * 2f * _emblemScale;
            var aspect = emblemTex.Width / MathF.Max(1f, emblemTex.Height);
            var emblemW = emblemH * aspect;
            var maxW = w * 0.72f;
            if (emblemW > maxW)
            {
                emblemW = maxW;
                emblemH = emblemW / MathF.Max(0.01f, aspect);
            }

            AntagEmblem.Arrange(UIBox2.FromDimensions(
                new Vector2((w - emblemW) * 0.5f, stageCenterY - emblemH * 0.5f),
                new Vector2(emblemW, emblemH)));
        }

        LineupStage.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        ArrangeLineupChildren(w, stageCenterY, basePortraitScale);

        if (TitleLayer.Visible)
        {
            _titleText.Measure(finalSize);
            var titleSize = _titleText.DesiredSize;
            var titleY = Math.Clamp(stageCenterY - beamHalfHeightPx - titleSize.Y - 18f, 20f, MathF.Max(20f, stageCenterY - 88f)) + _titleOffsetY;
            TitleLayer.Arrange(UIBox2.FromDimensions(new Vector2((w - titleSize.X) * 0.5f, titleY), titleSize));
            _titleText.Arrange(UIBox2.FromDimensions(Vector2.Zero, titleSize));
        }

        if (IdentityStack.Visible)
        {
            var idWidth = Math.Clamp(w - 48f, 0f, 680f);
            IdentityStack.MaxWidth = idWidth;
            IdentityStack.Measure(new Vector2(idWidth, h));
            var idSize = IdentityStack.DesiredSize;
            var idY = Math.Clamp(stageCenterY + beamHalfHeightPx + 18f, 0f, MathF.Max(0f, h - idSize.Y - 24f));
            IdentityStack.Arrange(UIBox2.FromDimensions(new Vector2((w - idWidth) * 0.5f, idY), new Vector2(idWidth, idSize.Y)));
        }

        Skip.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        return finalSize;
    }

    private void ArrangeLineupChildren(float width, float stageCenterY, float basePortraitScale)
    {
        _rawOffsets[0] = basePortraitScale * 17.5f;
        var maxPairUsed = -1;
        foreach (var slot in _colleagueSlots)
        {
            if (slot.PairIndex > maxPairUsed)
                maxPairUsed = slot.PairIndex;
        }

        for (var i = 1; i < 10; i++)
            _rawOffsets[i] = _rawOffsets[i - 1] + ColleagueScale(basePortraitScale, i - 1) * 13.8f;

        var maxRaw = maxPairUsed >= 0 ? _rawOffsets[maxPairUsed] : _rawOffsets[0];
        var margin = OverflowLabel.Visible ? 92f : 58f;
        var maxAllowed = MathF.Max(60f, width * 0.5f - margin);
        var fit = maxRaw > 0f ? MathF.Min(1f, maxAllowed / maxRaw) : 1f;

        var rightOuterX = width * 0.5f;
        foreach (var slot in _colleagueSlots)
        {
            var pair = slot.PairIndex;
            var colScale = ColleagueScale(basePortraitScale, pair);
            slot.Sprite.Scale = new Vector2(colScale);
            var boxSize = MathF.Max(140f, colScale * 36f);
            var targetX = width * 0.5f + slot.SideSign * (_rawOffsets[pair] * fit);
            var centerX = targetX - slot.SideSign * (20f * (1f - slot.WaveProgress));
            var feetY = stageCenterY + 16f * basePortraitScale - pair * 2.2f;
            var centerY = feetY - 16f * colScale;

            if (slot.SideSign > 0f && targetX > rightOuterX)
                rightOuterX = targetX;

            slot.Sprite.Arrange(UIBox2.FromDimensions(
                new Vector2(centerX - boxSize * 0.5f, centerY - boxSize * 0.5f),
                new Vector2(boxSize, boxSize)));
        }

        if (OverflowLabel.Visible)
        {
            OverflowLabel.Measure(new Vector2(width, 200f));
            var badgeSize = OverflowLabel.DesiredSize;
            var badgeX = MathF.Min(width - badgeSize.X - 16f, rightOuterX + 34f * fit);
            var badgeY = stageCenterY + 6f * basePortraitScale - badgeSize.Y * 0.5f;
            OverflowLabel.Arrange(UIBox2.FromDimensions(new Vector2(badgeX, badgeY), badgeSize));
        }

        var portraitBox = MathF.Max(184f, basePortraitScale * 36f);
        Portrait.Arrange(UIBox2.FromDimensions(
            new Vector2(width * 0.5f - portraitBox * 0.5f, stageCenterY - portraitBox * 0.5f),
            new Vector2(portraitBox, portraitBox)));
    }

    private static float ColleagueScale(float baseScale, int pairIndex)
    {
        return baseScale * (0.34f + 0.54f * MathF.Pow(0.80f, pairIndex));
    }

    private static float EaseOutCubic(float t)
    {
        var inv = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - inv * inv * inv;
    }

    private static float EaseOutQuint(float t)
    {
        var inv = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - inv * inv * inv * inv * inv;
    }
}
