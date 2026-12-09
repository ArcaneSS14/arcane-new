using Content.Arcane.Shared.RoundIntro;
using Content.Shared.Roles;
using Robust.Client.ResourceManagement;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     The transient role card, drawn above the regular game interface.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class RoundIntroCard : Control
{
    [Dependency] private IResourceCache _resources = default!;

    public event Action? SkipRequested;

    public RoundIntroCard()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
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
            RoleName.Text = job.LocalizedName;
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
    }

    public void SetOpacity(float background, float content)
    {
        Modulate = Color.White.WithAlpha(background);
        Card.Modulate = Color.White.WithAlpha(content);
        // SpriteView draws through the world handle instead of inheriting the containing box's modulation.
        Portrait.Modulate = Color.White.WithAlpha(background * content);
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
