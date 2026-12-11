using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Ghost;
using Content.Client.Localizations;
using Content.Client.Stylesheets;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

public sealed partial class GhostTargetWindow
{
    private const float CardWidth = 216;
    private const int CardGap = 8;
    private static readonly string[] MainDepartments = ["Command", "Security", "Engineering", "Science", "Medical", "Cargo", "Service"];
    private static readonly WarpCategory All = new(WarpCategoryKind.All);

    private HashSet<NetEntity> _warpPoints = new();
    private GhostWarpDetailsEvent? _details;
    private readonly Dictionary<WarpCategory, WarpMenuButton> _categoryButtons = new();
    private readonly HashSet<WarpSectionKind> _collapsed = new();
    private readonly List<WarpSection> _warpSections = new();
    private readonly GhostWarpPortraitCache _portraits = new();
    private DynamicLocalizationManager? _localization;
    private WarpCategory _selectedCategory = All;
    private Label? _empty;
    private bool _needsRebuild;

    /// <summary>
    /// Stores the server details for the next warp list rebuild.
    /// </summary>
    public void SetDetails(GhostWarpDetailsEvent details) => _details = details;

    private void ResetWarpMenu()
    {
        ButtonContainer.RemoveAllChildren();
        CategoryBar.RemoveAllChildren();
        _categoryButtons.Clear();
        _warpSections.Clear();
        _collapsed.Clear();
        _empty = null;
        _needsRebuild = false;
        _warps.Clear();
        _warpPoints.Clear();
        _details = null;
        _selectedCategory = All;
        SearchBar.Text = string.Empty;
        _searchText = string.Empty;
        CategoryScroll.SetScrollValue(Vector2.Zero);
        GhostScroll.SetScrollValue(Vector2.Zero);
        _portraits.Clear();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization ??= IoCManager.Resolve<DynamicLocalizationManager>();
        _localization.CultureChanged -= OnCultureChanged;
        _localization.CultureChanged += OnCultureChanged;
        UpdateStaticLocalization();
    }

    protected override void ExitedTree()
    {
        if (_localization != null)
            _localization.CultureChanged -= OnCultureChanged;

        ResetWarpMenu();
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current)
    {
        UpdateStaticLocalization();
        Populate();
    }

    private void UpdateStaticLocalization()
    {
        Title = Loc.GetString("ghost-target-window-title");
        GhostnadoButton.Text = Loc.GetString("ghost-target-window-warp-to-most-followed");
        GhostnadoButton.ToolTip = Loc.GetString("ghost-target-window-warp-to-most-followed-tooltip");
        WarpToRandomFollowedButton.Text = Loc.GetString("ghost-target-window-warp-to-random-followed");
        WarpToRandomFollowedButton.ToolTip = Loc.GetString("ghost-target-window-warp-to-random-followed-tooltip");
        WarpToRandomButton.Text = Loc.GetString("ghost-target-window-warp-to-random");
        WarpToRandomButton.ToolTip = Loc.GetString("ghost-target-window-warp-to-random-tooltip");
        SearchBar.PlaceHolder = Loc.GetString("ghost-warp-search");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        _portraits.BeginFrame();
        if (_needsRebuild)
        {
            _needsRebuild = false;
            ButtonContainer.RemoveAllChildren();
            _warpSections.Clear();
            BuildWarpMenu();
        }
        base.FrameUpdate(args);
    }

    private void BuildWarpMenu()
    {
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();

        var entries = new List<WarpEntry>();
        var known = new HashSet<NetEntity>();
        var playerEntity = IoCManager.Resolve<IPlayerManager>().LocalEntity;
        if (playerEntity is { } local)
            known.Add(IoCManager.Resolve<IEntityManager>().GetNetEntity(local));
        if (_details is { } details)
        {
            foreach (var antag in details.Antagonists.OrderBy(antag => antag.Weight))
            {
                if (_warpPoints.Contains(antag.Entity) || !known.Add(antag.Entity))
                    continue;

                entries.Add(new WarpEntry(antag.Entity, antag.DisplayName, antag.AntagonistName, null, null, null,
                    WarpSectionKind.Antagonists, antag.Kind, new(AntagonistWarpColor, GhostWarpAccentKind.Negative), antag.Portrait, antag.Description, antag.Weight, antag.Dead));
            }

            foreach (var player in details.Players)
            {
                if (_warpPoints.Contains(player.Entity) || !known.Add(player.Entity))
                    continue;

                var department = player.DepartmentId is { } id && prototypes.TryIndex<DepartmentPrototype>(id, out var dept) ? dept : null;
                var subtitle = player.JobId != null ? player.JobName : player.Kind switch
                {
                    GhostWarpTargetKind.Fauna => Loc.GetString("ghost-warp-category-fauna"),
                    GhostWarpTargetKind.Synthetic => Loc.GetString("ghost-warp-category-synthetics"),
                    GhostWarpTargetKind.Ghost => Loc.GetString("ghost-warp-section-ghosts"),
                    GhostWarpTargetKind.Crew => player.JobName,
                    _ => null,
                };
                entries.Add(new WarpEntry(player.Entity, player.DisplayName, subtitle, player.JobId, player.JobIconId,
                    department, player.State switch
                    {
                        GhostWarpPlayerState.Dead => WarpSectionKind.Dead,
                        GhostWarpPlayerState.Left => WarpSectionKind.Left,
                        GhostWarpPlayerState.Ghost => WarpSectionKind.Ghosts,
                        _ => WarpSectionKind.Alive,
                    }, player.Kind, new(department != null ? GetDepartmentWarpColor(department) : null, GhostWarpAccentKind.Primary), player.Portrait, Dead: player.State == GhostWarpPlayerState.Dead));
            }
        }

        foreach (var (name, target) in _warps)
        {
            if (!known.Add(target))
                continue;

            var place = _warpPoints.Contains(target);
            entries.Add(new WarpEntry(target, name, null, null, null, null,
                place ? WarpSectionKind.Places : WarpSectionKind.Other,
                GhostWarpTargetKind.Other, place ? new(LocationWarpColor, GhostWarpAccentKind.Primary) : new(Kind: GhostWarpAccentKind.Secondary)));
        }

        _portraits.Reconcile(entries.Where(entry => entry.Portrait.HasValue)
            .ToDictionary(entry => entry.Target, entry => (entry.Portrait!.Value, entry.Dead)));
        BuildCategories(prototypes, entries);

        foreach (var group in entries.GroupBy(entry => entry.Section).OrderBy(section => section.Key))
        {
            var kind = group.Key;
            var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
            var header = new WarpMenuButton(default) { MinHeight = 30 };
            var title = new Label { StyleClasses = { StyleClass.FontLarge }, MouseFilter = MouseFilterMode.Ignore };
            var chevron = new WarpChevron { VerticalAlignment = VAlignment.Center, Expanded = !_collapsed.Contains(kind) };
            var row = new BoxContainer { MouseFilter = MouseFilterMode.Ignore, SeparationOverride = 8 };
            row.AddChild(chevron);
            row.AddChild(title);
            header.AddChild(row);
            box.AddChild(header);

            var grid = new GridContainer { Columns = GetWarpColumns(), HSeparationOverride = CardGap, VSeparationOverride = CardGap };
            var cards = new List<(WarpEntry Entry, WarpMenuButton Button)>();
            foreach (var entry in group.OrderBy(entry => entry.Weight).ThenBy(entry => entry.Kind)
                         .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var button = CreateWarpCard(entry, prototypes, sprites);
                cards.Add((entry, button));
            }

            header.OnPressed += _ =>
            {
                if (!_collapsed.Add(kind))
                    _collapsed.Remove(kind);
                UpdateWarpVisibility();
            };
            box.AddChild(grid);
            ButtonContainer.AddChild(box);
            _warpSections.Add(new WarpSection(kind, box, title, chevron, grid, cards));
        }

        _empty = new Label
        {
            Text = Loc.GetString(_details == null && _warps.Count == 0 ? "ghost-warp-loading" : "ghost-warp-no-results"),
            HorizontalAlignment = HAlignment.Center,
            StyleClasses = { StyleClass.LabelWeak },
            Margin = new Thickness(0, 16, 0, 0),
        };
        ButtonContainer.AddChild(_empty);
        UpdateWarpVisibility();
    }

    private void BuildCategories(IPrototypeManager prototypes, List<WarpEntry> entries)
    {
        var scroll = CategoryScroll.HScroll;
        CategoryBar.RemoveAllChildren();
        _categoryButtons.Clear();
        AddCategory(All, Loc.GetString("ghost-warp-category-all"), new(Kind: GhostWarpAccentKind.Highlight));
        AddIfPresent(new(WarpCategoryKind.Places), Loc.GetString("ghost-warp-category-places"), new(LocationWarpColor, GhostWarpAccentKind.Primary));

        foreach (var id in MainDepartments)
        {
            if (prototypes.TryIndex<DepartmentPrototype>(id, out var dep))
                AddDepartment(dep);
        }

        AddIfPresent(new(WarpCategoryKind.Antagonists), Loc.GetString("ghost-warp-section-antagonists"), new(AntagonistWarpColor, GhostWarpAccentKind.Negative));
        AddIfPresent(new(WarpCategoryKind.Synthetics), Loc.GetString("ghost-warp-category-synthetics"), new(Kind: GhostWarpAccentKind.Primary));
        AddIfPresent(new(WarpCategoryKind.Fauna), Loc.GetString("ghost-warp-category-fauna"), new(Kind: GhostWarpAccentKind.Positive));
        AddIfPresent(new(WarpCategoryKind.Ghosts), Loc.GetString("ghost-warp-section-ghosts"), new(Kind: GhostWarpAccentKind.Primary));
        AddIfPresent(new(WarpCategoryKind.Other), Loc.GetString("ghost-warp-section-other"), default);

        // Extra departments only need a tab when they're represented in the current snapshot.
        foreach (var department in entries.Select(entry => entry.Department).Distinct())
        {
            if (department != null && !MainDepartments.Contains(department.ID))
                AddDepartment(department);
        }

        if (!_categoryButtons.ContainsKey(_selectedCategory))
        {
            _selectedCategory = All;
            CategoryScroll.HScroll = 0;
            GhostScroll.SetScrollValue(Vector2.Zero);
        }
        else
        {
            CategoryScroll.HScroll = scroll;
        }
        return;

        void AddIfPresent(WarpCategory category, string label, GhostWarpAccent accent)
        {
            if (entries.Any(entry => MatchesCategory(entry, category)))
                AddCategory(category, label, accent);
        }

        void AddDepartment(DepartmentPrototype department) => AddIfPresent(new(WarpCategoryKind.Department, department),
            Loc.GetString(department.Name), new(GetDepartmentWarpColor(department)));
    }

    private void AddCategory(WarpCategory category, string label, GhostWarpAccent accent)
    {
        var button = new WarpMenuButton(accent) { MinHeight = 30 };
        button.AddChild(new Label { Text = label, MouseFilter = MouseFilterMode.Ignore });
        button.OnPressed += _ =>
        {
            _selectedCategory = category;
            UpdateWarpVisibility();
            GhostScroll.SetScrollValue(Vector2.Zero);
        };
        _categoryButtons.Add(category, button);
        CategoryBar.AddChild(button);
    }

    private WarpMenuButton CreateWarpCard(WarpEntry entry, IPrototypeManager prototypes, SpriteSystem sprites)
    {
        var button = new WarpMenuButton(entry.Accent)
        {
            SetWidth = CardWidth,
            MinHeight = entry.Portrait == null ? 36 : 57,
            ToolTip = entry.Detail ?? (entry.Subtitle == null ? entry.Name : $"{entry.Name}\n{entry.Subtitle}"),
        };
        button.OnPressed += _ => WarpClicked?.Invoke(entry.Target);
        var row = new BoxContainer { SeparationOverride = 8, MouseFilter = MouseFilterMode.Ignore };
        var icon = entry.IconId != null && prototypes.TryIndex<JobIconPrototype>(entry.IconId, out var jobIcon)
            ? sprites.Frame0(jobIcon.Icon)
            : null;
        if (entry.Portrait is { } portrait)
            row.AddChild(new GhostWarpPortraitView(_portraits, GhostScroll, entry.Target, portrait, icon, entry.Dead));

        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
        };
        text.AddChild(new Label { Text = entry.Name, ClipText = true, MouseFilter = MouseFilterMode.Ignore });
        if (entry.Subtitle != null)
        {
            var subtitle = new BoxContainer { SeparationOverride = 4, MouseFilter = MouseFilterMode.Ignore };
            if (icon != null)
            {
                subtitle.AddChild(new TextureRect
                {
                    Texture = icon, MinSize = new Vector2(16), MaxSize = new Vector2(16), CanShrink = true,
                    Stretch = TextureRect.StretchMode.KeepAspectCentered, VerticalAlignment = VAlignment.Center,
                    MouseFilter = MouseFilterMode.Ignore,
                });
            }
            subtitle.AddChild(new Label
            {
                Text = entry.Subtitle, ClipText = true, HorizontalExpand = true,
                StyleClasses = { StyleClass.FontSmall }, MouseFilter = MouseFilterMode.Ignore,
            });
            text.AddChild(subtitle);
        }
        row.AddChild(text);
        button.AddChild(row);
        return button;
    }

    private void UpdateWarpVisibility()
    {
        foreach (var (category, button) in _categoryButtons)
            button.SetSelected(category == _selectedCategory);

        var any = false;
        foreach (var section in _warpSections)
        {
            var cards = section.Cards.Where(card => MatchesCategory(card.Entry, _selectedCategory) && MatchesSearch(card.Entry))
                .Select(card => card.Button).ToList();
            // GridContainer keeps space for hidden children; detach filtered cards so section rows stay compact.
            if (!section.Grid.Children.SequenceEqual(cards))
            {
                section.Grid.RemoveAllChildren();
                foreach (var button in cards)
                    section.Grid.AddChild(button);
            }
            var visible = cards.Count;
            var expanded = !_collapsed.Contains(section.Kind);
            section.Grid.Visible = expanded;
            section.Chevron.Expanded = expanded;
            section.Container.Visible = visible > 0;
            section.Title.Text = Loc.GetString("ghost-warp-visible-count", ("title", Loc.GetString(SectionTitle(section.Kind))),
                ("count", visible));
            any |= visible > 0;
        }
        if (_empty != null)
            _empty.Visible = !any;
    }

    private static bool MatchesCategory(WarpEntry entry, WarpCategory category) => category.Kind switch
    {
        WarpCategoryKind.All => true,
        WarpCategoryKind.Places => entry.Section == WarpSectionKind.Places,
        WarpCategoryKind.Antagonists => entry.Section == WarpSectionKind.Antagonists,
        WarpCategoryKind.Synthetics => entry.Kind == GhostWarpTargetKind.Synthetic,
        WarpCategoryKind.Fauna => entry.Kind == GhostWarpTargetKind.Fauna,
        WarpCategoryKind.Ghosts => entry.Kind == GhostWarpTargetKind.Ghost,
        WarpCategoryKind.Other => (entry.Kind == GhostWarpTargetKind.Other ||
                                   entry.Kind == GhostWarpTargetKind.Crew && entry.Department == null && entry.JobId == null) &&
            entry.Section is not (WarpSectionKind.Places or WarpSectionKind.Antagonists),
        WarpCategoryKind.Department => category.Department is { } dept &&
            (entry.Department == dept || entry.JobId is { } job && dept.Roles.Any(role => role.Id == job)),
        _ => false,
    };

    private bool MatchesSearch(WarpEntry entry) => _searchText.Length == 0 || Contains(entry.Name) || Contains(entry.Subtitle) ||
        Contains(entry.Detail) ||
        (entry.Department is { } dept && Contains(Loc.GetString(dept.Name)));

    private bool Contains(string? value) => value?.Contains(_searchText, StringComparison.CurrentCultureIgnoreCase) == true;

    private int GetWarpColumns() => Math.Max(1, (int) ((ButtonContainer.Width + CardGap) / (CardWidth + CardGap)));

    private void ResizeWarpGrids()
    {
        var columns = GetWarpColumns();
        foreach (var section in _warpSections)
        {
            if (section.Grid.Columns != columns)
                section.Grid.Columns = columns;
        }
    }

    private static string SectionTitle(WarpSectionKind kind) => kind switch
    {
        WarpSectionKind.Alive => "ghost-warp-section-alive",
        WarpSectionKind.Dead => "ghost-warp-section-dead",
        WarpSectionKind.Left => "ghost-warp-section-left",
        WarpSectionKind.Ghosts => "ghost-warp-section-ghosts",
        WarpSectionKind.Antagonists => "ghost-warp-section-antagonists",
        WarpSectionKind.Places => "ghost-warp-section-places",
        _ => "ghost-warp-section-other",
    };

    private enum WarpCategoryKind : byte { All, Places, Department, Antagonists, Synthetics, Fauna, Ghosts, Other }
    private enum WarpSectionKind : byte { Alive, Dead, Left, Ghosts, Antagonists, Places, Other }
    private readonly record struct WarpCategory(WarpCategoryKind Kind, DepartmentPrototype? Department = null);
    private readonly record struct WarpEntry(NetEntity Target, string Name, string? Subtitle, string? JobId, string? IconId,
        DepartmentPrototype? Department, WarpSectionKind Section, GhostWarpTargetKind Kind, GhostWarpAccent Accent,
        GhostWarpPortrait? Portrait = null, string? Detail = null, int Weight = 0, bool Dead = false);
    private sealed record WarpSection(WarpSectionKind Kind, Control Container, Label Title, WarpChevron Chevron, GridContainer Grid,
        List<(WarpEntry Entry, WarpMenuButton Button)> Cards);
}
