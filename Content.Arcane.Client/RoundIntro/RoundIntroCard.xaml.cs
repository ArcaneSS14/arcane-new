using Content.Arcane.Shared.RoundIntro;
using Content.Client.UserInterface.Motion;
using Content.Shared.CCVar;
using Content.Shared.Roles;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     The transient role card, drawn above the regular game interface.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class RoundIntroCard : Control
{
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _configuration = default!;

    private const int EntranceStages = 6;
    internal const float MaxEntranceFrameTime = 1f / 30;
    private static readonly UiMotionProfile ExitProfile = UiMotionProfile.Standard with
    {
        ExitDuration = TimeSpan.FromSeconds(UiMotionEasing.SlowEffectsSeconds),
        Sequence = false,
    };

    private readonly UiMotionTransition _entrance;
    private readonly UiMotionTransition _exit;
    private float _offset;

    public event Action? SkipRequested;

    public RoundIntroCard()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        _entrance = new UiMotionTransition(_configuration);
        _exit = new UiMotionTransition(_configuration);
        CharacterName.FontOverride = new VectorFont(_resources.GetResource<FontResource>(
            "/Fonts/NotoSans/NotoSans-Bold.ttf"), 32);
        RoleName.FontOverride = new VectorFont(_resources.GetResource<FontResource>(
            "/Fonts/NotoSans/NotoSans-Bold.ttf"), 20);
        Skip.OnPressed += _ => SkipRequested?.Invoke();
        Card.Visible = false;
    }

    public void ShowRole(RoundIntroEvent data, EntityUid? portrait, IPrototypeManager prototypes, SpriteSystem sprites)
    {
        Portrait.SetEntity(portrait);
        Portrait.Visible = portrait != null;
        CharacterName.Text = data.Name;
        StationName.Text = data.Station;
        StationName.Visible = !string.IsNullOrEmpty(data.Station);

        RoleRow.Visible = data.Job is { } jobId && prototypes.HasIndex(jobId);
        if (data.Job is { } id && prototypes.TryIndex(id, out var job))
        {
            RoleName.Text = data.AlternateTitle is { } titleId && prototypes.TryIndex(titleId, out var title)
                ? title.LocalizedName(data.TitleGender)
                : job.LocalizedName;
            RoleIcon.Visible = prototypes.TryIndex(job.Icon, out var icon);
            if (icon != null)
                RoleIcon.Texture = sprites.Frame0(icon.Icon);
        }

        if (data.Antagonist is { } antagId && prototypes.TryIndex(antagId, out var antag))
        {
            var role = Loc.GetString(antag.Name);
            AntagonistName.Text = RoleRow.Visible
                ? Loc.GetString("arcane-round-intro-antagonist", ("role", role))
                : role;
            AntagonistName.Visible = true;
        }

        foreach (var colleague in data.Colleagues)
        {
            if (!prototypes.TryIndex(colleague.Job, out var colleagueJob))
                continue;

            var row = new BoxContainer { SeparationOverride = 8, MouseFilter = MouseFilterMode.Ignore };
            if (prototypes.TryIndex(colleagueJob.Icon, out var icon))
            {
                row.AddChild(new TextureRect
                {
                    Texture = sprites.Frame0(icon.Icon),
                    MinSize = new Vector2(18, 18),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    MouseFilter = MouseFilterMode.Ignore,
                });
            }

            row.AddChild(new Label { Text = colleague.Name, ClipText = true, HorizontalExpand = true });
            row.AddChild(new Label { Text = colleagueJob.LocalizedName, FontColorOverride = Color.FromHex("#99ABC1") });
            Shift.AddChild(row);
        }

        Card.Visible = true;
        UpdateLayoutDensity();

        var milliseconds = UiMotionSettings.Read(_configuration, UiMotionSettings.WindowEnterMs, 0, 1000);
        var travel = UiMotionSettings.Read(_configuration, UiMotionSettings.WindowTravel, 0, 24);
        var profile = UiMotionProfile.Expressive with
        {
            EnterDuration = TimeSpan.FromMilliseconds(milliseconds),
            EnterEffectDuration = milliseconds > 0 ? UiMotionSettings.SpatialEffectDuration(milliseconds) : TimeSpan.Zero,
            Travel = travel,
            SequenceSeconds = 0.15f,
        };
        _entrance.Start(profile, true, 0f, travel);
        if (!MotionEnabled())
            _entrance.Finish();
        ApplyEntrance();
    }

    /// <summary>Advances the shared M3 stagger while leaving the black backdrop and Skip button stationary.</summary>
    public bool AdvanceEntrance(float frameTime)
    {
        if (_entrance.Finished)
            return true;
        if (!MotionEnabled())
            _entrance.Finish();
        else
        {
            // Loading gameplay assets can stall the first rendered frame. Do not consume the entire stagger in that frame.
            _entrance.Advance(Math.Min(frameTime, MaxEntranceFrameTime));
        }

        ApplyEntrance();
        // Keep this animation frame out of the reading timer, even if it just finished.
        return false;
    }

    private void ApplyEntrance()
    {
        var reduced = _configuration.GetCVar(UiMotionSettings.Reduce);
        float Opacity(int stage) => reduced ? _entrance.Opacity : _entrance.GetStaggeredOpacity(stage, EntranceStages);

        Portrait.Modulate = Color.White.WithAlpha(Opacity(0));
        Heading.Modulate = Color.White.WithAlpha(Opacity(1));
        CharacterName.Modulate = Color.White.WithAlpha(Opacity(2));
        RoleRow.Modulate = Color.White.WithAlpha(Opacity(3));
        AntagonistName.Modulate = RoleRow.Modulate;
        StationName.Modulate = Color.White.WithAlpha(Opacity(4));
        Shift.Modulate = Color.White.WithAlpha(Opacity(5));

        if (_offset != _entrance.Offset)
        {
            _offset = _entrance.Offset;
            InvalidateArrange();
        }
    }

    /// <summary>Fades the complete overlay back to gameplay after reading time, if closing motion is enabled.</summary>
    public bool BeginExit()
    {
        _exit.Start(ExitProfile, false, 1f, 0f);
        return AdvanceExit(0f);
    }

    public bool AdvanceExit(float frameTime)
    {
        if (!MotionEnabled() || !_configuration.GetCVar(UiMotionSettings.AnimateClosing))
            _exit.Finish();
        else
            _exit.Advance(frameTime);

        Modulate = Color.White.WithAlpha(_exit.Opacity);
        // SpriteView draws through the world handle instead of inheriting the containing box's modulation.
        Portrait.Modulate = Modulate;
        return _exit.Finished;
    }

    private bool MotionEnabled() => UiMotionSettings.IsEnabled(_configuration, UiMotionSettings.Windows)
        && !_configuration.GetCVar(CCVars.ReducedMotion);

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        foreach (var child in Children)
        {
            var origin = child == Card ? new Vector2(0, _offset) : Vector2.Zero;
            child.Arrange(UIBox2.FromDimensions(origin, finalSize));
        }

        return finalSize;
    }

    protected override void Resized()
    {
        base.Resized();
        UpdateLayoutDensity();
    }

    private void UpdateLayoutDensity()
    {
        Card.SetWidth = Math.Clamp(Width - 48, 0, 620);
        Shift.Visible = Shift.ChildCount > 1 && Height >= 520;
        Portrait.SetSize = Height >= 440 ? new Vector2(176, 154) : new Vector2(116, 92);
        Portrait.Scale = Height >= 440 ? new Vector2(5) : new Vector2(3);
    }
}
