using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Client.UserInterface.Controls;
using Content.Shared.Roles;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;

namespace Content.Arcane.Client.ReadyManifest;

[GenerateTypedNameReferences]
public sealed partial class ReadyManifestWindow : DefaultWindow
{
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ILocalizationManager _localization = default!;

    private ReadyManifestEuiState? _renderedState;
    private CultureInfo? _renderedCulture;

    public event Action? ManageRequested;

    public ReadyManifestWindow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        Manage.OnPressed += _ => ManageRequested?.Invoke();
    }

    public void Rebuild(ReadyManifestEuiState state)
    {
        // Keep hovered rows alive when the periodic server update has no visual changes.
        var culture = _localization.DefaultCulture;
        if (_renderedState is { } previous && Equals(_renderedCulture, culture)
            && previous.CanManage == state.CanManage && previous.OwnJob == state.OwnJob
            && previous.JobCharacters.Count == state.JobCharacters.Count
            && previous.JobCharacters.All(entry => state.JobCharacters.TryGetValue(entry.Key, out var current)
                                                  && entry.Value.SequenceEqual(current)))
            return;

        _renderedState = state;
        _renderedCulture = culture;
        Listing.DisposeAllChildren();
        Manage.Visible = state.CanManage;
        AddPersonalAssignment(state.OwnJob);
        var jobCharacters = state.JobCharacters;

        var sprite = _systems.GetEntitySystem<SpriteSystem>();
        var departments = _proto.EnumeratePrototypes<DepartmentPrototype>()
            .Where(d => !d.EditorHidden)
            .ToList();
        departments.Sort(DepartmentUIComparer.Instance);

        JobUIComparer.TryCreate(_proto, null, out var jobComparer);

        foreach (var department in departments)
        {
            var jobs = department.Roles
                .Where(id => jobCharacters.TryGetValue(id, out var names) && names.Count > 0)
                .Select(id => _proto.Index(id))
                .ToList();

            if (jobs.Count == 0)
                continue;

            if (jobComparer != null)
                jobs.Sort(jobComparer);

            var stripe = new StripeBack();
            stripe.AddChild(new Label
            {
                StyleClasses = { "LabelBig" },
                Text = Loc.GetString($"department-{department.ID}"),
                Align = Label.AlignMode.Center,
            });
            Listing.AddChild(stripe);

            // Lighten department colors for text on the dark manifest background.
            var priorityColor = Color.InterpolateBetween(department.Color, Color.White, 0.4f);
            foreach (var job in jobs)
            {
                var names = jobCharacters[job.ID];

                var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
                header.AddChild(new TextureRect
                {
                    Texture = sprite.Frame0(_proto.Index(job.Icon).Icon),
                    TextureScale = new Vector2(2, 2),
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0),
                });
                header.AddChild(new Label { Text = $"{job.LocalizedName}: {names.Count}", HorizontalExpand = true });
                Listing.AddChild(header);

                var namesBox = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    Margin = new Thickness(20, 0, 0, 5),
                };
                foreach (var character in names.OrderByDescending(row => row.Reserved).ThenBy(row => row.Name))
                {
                    namesBox.AddChild(new Label
                    {
                        Text = "• " + character.Name,
                        FontColorOverride = character.Reserved ? priorityColor : Color.LightGray,
                        MouseFilter = character.Reserved ? MouseFilterMode.Pass : MouseFilterMode.Ignore,
                        ToolTip = character.AssignedBy is { } admin
                            ? Loc.GetString("roundstart-jobs-manifest-priority", ("admin", admin))
                            : null,
                    });
                }

                Listing.AddChild(namesBox);
            }
        }
    }

    private void AddPersonalAssignment(ProtoId<JobPrototype>? own)
    {
        if (own is not { } job || !_proto.TryIndex(job, out var ownJob))
            return;

        var text = new FormattedMessage();
        text.AddText(Loc.GetString("roundstart-jobs-manifest-own", ("job", ownJob.LocalizedName)));
        var description = new RichTextLabel();
        description.SetMessage(text, defaultColor: Color.PaleGreen);
        Listing.AddChild(description);
    }
}
