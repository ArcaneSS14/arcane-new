using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Client.UserInterface.Controls;
using Content.Shared.Roles;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Arcane.Client.ReadyManifest;

[GenerateTypedNameReferences]
public sealed partial class ReadyManifestWindow : DefaultWindow
{
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action? ManageRequested;

    public ReadyManifestWindow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        Manage.OnPressed += _ => ManageRequested?.Invoke();
    }

    public void Rebuild(ReadyManifestEuiState state)
    {
        Listing.DisposeAllChildren();
        Manage.Visible = state.CanManage;
        AddReservations(state);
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
                foreach (var name in names.OrderBy(n => n))
                {
                    namesBox.AddChild(new Label { Text = "• " + name, FontColorOverride = Color.LightGray });
                }

                Listing.AddChild(namesBox);
            }
        }
    }

    private void AddReservations(ReadyManifestEuiState state)
    {
        if (state.Reservations.Count == 0)
            return;

        var stripe = new StripeBack();
        stripe.AddChild(new Label
        {
            StyleClasses = { "LabelBig" },
            Text = Loc.GetString("roundstart-jobs-manifest-header"),
            Align = Label.AlignMode.Center,
        });
        Listing.AddChild(stripe);

        if (state.OwnJob is { } own && _proto.TryIndex(own, out var ownJob))
        {
            var text = new FormattedMessage();
            text.AddText(Loc.GetString("roundstart-jobs-manifest-own", ("job", ownJob.LocalizedName)));
            var description = new RichTextLabel();
            description.SetMessage(text, defaultColor: Color.PaleGreen);
            Listing.AddChild(description);
        }

        var sprites = _systems.GetEntitySystem<SpriteSystem>();
        foreach (var (job, count) in state.Reservations
                     .Where(pair => _proto.TryIndex(pair.Key, out _))
                     .OrderBy(pair => _proto.Index(pair.Key).LocalizedName))
        {
            var definition = _proto.Index(job);
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 5 };
            if (_proto.TryIndex(definition.Icon, out var icon))
            {
                row.AddChild(new TextureRect
                {
                    Texture = sprites.Frame0(icon.Icon),
                    MinSize = new Vector2(18, 18),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    VerticalAlignment = VAlignment.Center,
                });
            }

            row.AddChild(new Label
            {
                Text = Loc.GetString("roundstart-jobs-manifest-count", ("job", definition.LocalizedName), ("count", count)),
            });
            Listing.AddChild(row);
        }
    }
}
