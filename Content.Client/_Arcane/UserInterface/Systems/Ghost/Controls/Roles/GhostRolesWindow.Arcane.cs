using System.Linq;
using System.Numerics;
using Content.Client._Arcane.UserInterface.Systems.Ghost.Controls.Roles;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.Stylesheets;
using Content.Shared.Ghost.Roles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Ghost.Controls.Roles;

public sealed partial class GhostRolesWindow
{
    private static readonly GhostRoleMenuCategory[] CategoryOrder =
    [
        GhostRoleMenuCategory.Antagonists,
        GhostRoleMenuCategory.Station,
        GhostRoleMenuCategory.Independent,
        GhostRoleMenuCategory.Silicon,
        GhostRoleMenuCategory.Animals,
        GhostRoleMenuCategory.Other,
    ];

    private const float PortraitSize = 48;
    private const float WideCardThreshold = 675;
    private static readonly EntProtoId DefaultRoleIcon = "MobObserver";
    private const float CardActionsWidth = 302;
    private const int IconsPerFrame = 3;
    private readonly Dictionary<EntProtoId, Texture?> _roleIcons = new();
    private readonly List<PendingRoleIcon> _pendingRoleIcons = new();
    private readonly List<RoleCard> _roleCards = new();
    private readonly List<(GhostRoleMenuCategory? Category, GhostRoleMenuButton Button)> _roleTabs = new();
    private readonly HashSet<RoleKey> _expandedRoleGroups = new();
    private GhostRoleMenuCategory? _roleCategory;
    private GhostRoleDetailsWindow? _roleDetails;
    private readonly JobRequirementsManager _jobRequirements = IoCManager.Resolve<JobRequirementsManager>();
    private IReadOnlyList<GhostRoleInfo>? _roles;
    private bool _refreshRoleIcons;

    private void InitializeRoleMenu()
    {
        RoleSearch.OnTextChanged += _ => FilterRoles(resetScroll: true);
        RoleScroll.OnScrolled += InvalidateRoleIcons;
        RoleScroll.OnResized += UpdateCardLayouts;
        CategoryScroll.OnResized += FitCategoryBar;
        AddRoleTab(null, Loc.GetString("ghost-role-menu-category-all"));
        foreach (var category in CategoryOrder)
            AddRoleTab(category, GetCategoryLabel(category));

        FitCategoryBar();
        RefreshRoleTabs();
    }

    /// <summary>
    /// Fits the initial role menu in UI units before the window computes its centered position.
    /// </summary>
    internal void OpenFitted()
    {
        OpenFitted(this);
    }

    private void OpenFitted(DefaultWindow window)
    {
        var viewport = UserInterfaceManager.WindowRoot.Size;
        if (viewport.X > 0 && viewport.Y > 0)
        {
            window.MinSize = Vector2.Min(window.MinSize, viewport);
            window.SetSize = Vector2.Min(window.SetSize, viewport);
        }

        window.OpenCentered();
    }

    private void FitCategoryBar()
    {
        CategoryBar.MinWidth = CategoryScroll.Width;
    }

    private void UpdateCardLayouts()
    {
        var orientation = GetCardOrientation();
        foreach (var card in _roleCards)
            card.Row.Orientation = orientation;

        InvalidateRoleIcons();
    }

    private BoxContainer.LayoutOrientation GetCardOrientation()
    {
        return RoleScroll.Width >= WideCardThreshold
            ? BoxContainer.LayoutOrientation.Horizontal
            : BoxContainer.LayoutOrientation.Vertical;
    }

    /// <summary>
    /// Updates the browser from the authoritative EUI snapshot, preserving the search and any active tab with available roles.
    /// </summary>
    public void SetRoles(IReadOnlyList<GhostRoleInfo> roles)
    {
        _roles = roles;
        RefreshRoles();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _jobRequirements.Updated += RefreshRoles;
        RefreshRoles();
    }

    protected override void ExitedTree()
    {
        _jobRequirements.Updated -= RefreshRoles;
        base.ExitedTree();
    }

    private void RefreshRoles()
    {
        if (_roles is not { } roles)
            return;

        var scroll = RoleScroll.GetScrollValue();
        var systems = IoCManager.Resolve<IEntitySystemManager>();
        var sprites = systems.GetEntitySystem<SpriteSystem>();
        var groups = roles.GroupBy(role =>
        {
            var allowed = _jobRequirements.IsAllowed(
                role.RolePrototypes.Item1,
                role.RolePrototypes.Item2,
                null,
                out var reason,
                role.IgnoreUpperPlaytimeLimits,
                role.Requirements);
            return new RoleKey(role.Name, role.Description, role.Rules, role.Category, allowed, reason);
        });

        EntryContainer.RemoveAllChildren();
        _roleCards.Clear();
        _pendingRoleIcons.Clear();
        var present = new HashSet<RoleKey>();
        var availableCategories = new HashSet<GhostRoleMenuCategory>();
        foreach (var group in groups.OrderBy(group => group.Key.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            present.Add(group.Key);
            if (group.Key.CanRequest)
                availableCategories.Add(group.Key.Category);
            var card = MakeRoleCard(group.Key, group.OrderBy(role => role.Identifier).ToArray(), sprites);
            _roleCards.Add(card);
            EntryContainer.AddChild(card.Panel);
        }

        _expandedRoleGroups.IntersectWith(present);
        var switchedToAll = UpdateRoleTabVisibility(availableCategories);
        FilterRoles(resetScroll: switchedToAll);
        if (!switchedToAll)
            RoleScroll.SetScrollValue(scroll);
    }

    /// <summary>
    /// Closes role information when its parent EUI is no longer available.
    /// </summary>
    public void CloseRoleDetails()
    {
        _roleDetails?.Close();
    }

    private void AddRoleTab(GhostRoleMenuCategory? category, string label)
    {
        var button = new GhostRoleMenuButton(category)
        {
            Text = label,
            ToggleMode = true,
            MinHeight = 30,
            HorizontalExpand = true,
            Visible = category == null,
        };

        button.OnPressed += _ =>
        {
            _roleCategory = category;
            RefreshRoleTabs();
            FilterRoles(resetScroll: true);
        };
        _roleTabs.Add((category, button));
        CategoryBar.AddChild(button);
    }

    private bool UpdateRoleTabVisibility(HashSet<GhostRoleMenuCategory> availableCategories)
    {
        var switchedToAll = _roleCategory is { } active && !availableCategories.Contains(active);
        if (switchedToAll)
        {
            _roleCategory = null;
            CategoryScroll.HScroll = 0;
        }

        foreach (var (category, button) in _roleTabs)
            button.Visible = category is not { } value || availableCategories.Contains(value);

        RefreshRoleTabs();
        return switchedToAll;
    }

    private void RefreshRoleTabs()
    {
        foreach (var (category, button) in _roleTabs)
            button.SetSelected(category == _roleCategory);
    }

    private void FilterRoles(bool resetScroll)
    {
        var query = RoleSearch.Text.Trim();
        var any = false;
        foreach (var entry in _roleCards)
        {
            var key = entry.Key;
            var visible = (_roleCategory == null || _roleCategory == key.Category) &&
                (query.Length == 0 || key.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                 key.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase));
            entry.Panel.Visible = visible;
            any |= visible;
        }

        NoRolesMessage.Visible = _roles != null && !any;
        NoRolesMessage.Text = _roleCards.Count == 0
            ? Loc.GetString("ghost-roles-window-no-roles-available-label")
            : Loc.GetString("ghost-role-menu-no-results");

        InvalidateRoleIcons();
        if (resetScroll)
            RoleScroll.SetScrollValue(Vector2.Zero);
    }

    private RoleCard MakeRoleCard(
        RoleKey key,
        GhostRoleInfo[] roles,
        SpriteSystem sprites)
    {
        var panel = new GhostRoleCardPanel(key.Category);
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 7,
            Margin = new Thickness(10, 7),
        };
        panel.AddChild(body);

        var row = new BoxContainer { Orientation = GetCardOrientation(), SeparationOverride = 8 };
        body.AddChild(row);

        var header = new BoxContainer
        {
            SeparationOverride = 9,
            MinHeight = PortraitSize,
            HorizontalExpand = true,
        };
        row.AddChild(header);

        var preview = new PanelContainer
        {
            MinSize = new Vector2(PortraitSize),
            StyleClasses = { GhostRoleMenuSheetlet.InsetOutline },
            VerticalAlignment = VAlignment.Center,
        };
        header.AddChild(preview);
        var iconPrototype = roles[0].IconPrototype ?? DefaultRoleIcon;
        var image = new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(PortraitSize - 8),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        preview.AddChild(image);
        if (_roleIcons.TryGetValue(iconPrototype, out var cached))
            image.Texture = cached;
        else
            _pendingRoleIcons.Add(new PendingRoleIcon(iconPrototype, panel, image));

        var caption = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
        };
        header.AddChild(caption);
        caption.AddChild(new Label
        {
            Text = key.Name,
            ToolTip = key.Name,
            ClipText = true,
        });
        var metadata = new BoxContainer { SeparationOverride = 7 };
        metadata.AddChild(new Label { Text = GetCategoryLabel(key.Category), StyleClasses = { StyleClass.LabelSubText } });
        if (roles.Length > 1)
        {
            var badge = new PanelContainer { StyleClasses = { StyleClass.PanelLight } };
            badge.AddChild(new Label
            {
                Text = Loc.GetString("ghost-role-menu-count-badge", ("count", roles.Length)),
                Margin = new Thickness(5, 0),
                StyleClasses = { StyleClass.FontSmall },
            });
            metadata.AddChild(badge);
        }
        caption.AddChild(metadata);

        var actions = new BoxContainer
        {
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Center,
        };
        row.AddChild(actions);

        var details = new GhostRoleActionButton
        {
            Text = Loc.GetString("ghost-role-menu-details"),
            StyleClasses = { StyleClass.ButtonOpenRight },
        };
        details.SetCategory(key.Category);
        details.OnPressed += _ => ShowRoleDetails(key, iconPrototype);
        actions.AddChild(details);

        if (roles.Length == 1)
        {
            var buttons = MakeRoleButtons(key, roles, sprites);
            buttons.MinWidth = CardActionsWidth;
            actions.AddChild(buttons);
            return new RoleCard(key, panel, row);
        }

        var initiallyExpanded = _expandedRoleGroups.Contains(key);
        var expand = new GhostRoleActionButton
        {
            ToggleMode = true,
            Pressed = initiallyExpanded,
            StyleClasses = { StyleClass.ButtonOpenLeft },
            MinWidth = CardActionsWidth,
        };
        expand.SetCategory(key.Category);
        expand.SetDisclosure(initiallyExpanded, GetGroupButtonLabel(initiallyExpanded));
        actions.AddChild(expand);

        GhostRoleButtonsBox? choices = null;
        if (expand.Pressed)
        {
            choices = MakeRoleButtons(key, roles, sprites);
            body.AddChild(choices);
        }

        expand.OnPressed += _ =>
        {
            expand.SetDisclosure(expand.Pressed, GetGroupButtonLabel(expand.Pressed));
            InvalidateRoleIcons();
            if (expand.Pressed)
            {
                _expandedRoleGroups.Add(key);
                if (choices == null)
                {
                    choices = MakeRoleButtons(key, roles, sprites);
                    body.AddChild(choices);
                }
                choices.Visible = true;
            }
            else
            {
                _expandedRoleGroups.Remove(key);
                if (choices != null)
                    choices.Visible = false;
            }
        };
        return new RoleCard(key, panel, row);
    }

    private static string GetGroupButtonLabel(bool expanded)
    {
        return Loc.GetString(expanded ? "ghost-role-menu-collapse" : "ghost-role-menu-available");
    }

    private GhostRoleButtonsBox MakeRoleButtons(RoleKey key, GhostRoleInfo[] roles, SpriteSystem sprites)
    {
        var buttons = new GhostRoleButtonsBox(key.CanRequest, key.Reason, roles, sprites) { Margin = new Thickness(0) };
        buttons.OnRoleSelected += info => OnRoleRequestButtonClicked?.Invoke(info);
        buttons.OnRoleFollow += info => OnRoleFollow?.Invoke(info);
        return buttons;
    }

    private void InvalidateRoleIcons()
    {
        _refreshRoleIcons = _pendingRoleIcons.Count > 0;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_refreshRoleIcons)
            return;

        _refreshRoleIcons = false;
        var budget = IconsPerFrame;
        var viewport = RoleScroll.GlobalPixelRect;
        for (var i = 0; i < _pendingRoleIcons.Count;)
        {
            var pending = _pendingRoleIcons[i];
            if (!pending.Panel.Visible || !pending.Panel.GlobalPixelRect.Intersects(viewport))
            {
                i++;
                continue;
            }

            if (!_roleIcons.TryGetValue(pending.Prototype, out var texture))
            {
                // Icon generation can instantiate a local prototype; keep cold loads off the initial layout path.
                if (budget-- == 0)
                {
                    _refreshRoleIcons = true;
                    break;
                }

                texture = GetRoleIcon(pending.Prototype);
            }

            pending.Image.Texture = texture;
            _pendingRoleIcons.RemoveAt(i);
        }
    }

    private Texture? GetRoleIcon(EntProtoId id)
    {
        if (_roleIcons.TryGetValue(id, out var icon))
            return icon;

        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        if (prototypes.TryIndex(id, out var prototype) || prototypes.TryIndex(DefaultRoleIcon, out prototype))
        {
            var sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
            icon = sprites.GetPrototypeIcon(prototype).Default;
        }

        _roleIcons[id] = icon;
        return icon;
    }

    private void ShowRoleDetails(RoleKey key, EntProtoId iconPrototype)
    {
        CloseRoleDetails();
        var window = new GhostRoleDetailsWindow(key.Name, GetCategoryLabel(key.Category),
            key.Description, key.Rules, GetRoleIcon(iconPrototype));
        _roleDetails = window;
        window.OnClose += () => _roleDetails = null;
        OpenFitted(window);
    }

    private static string GetCategoryLabel(GhostRoleMenuCategory category)
    {
        return Loc.GetString(category switch
        {
            GhostRoleMenuCategory.Animals => "ghost-role-menu-category-animals",
            GhostRoleMenuCategory.Antagonists => "ghost-role-menu-category-antagonists",
            GhostRoleMenuCategory.Silicon => "ghost-role-menu-category-silicon",
            GhostRoleMenuCategory.Station => "ghost-role-menu-category-station",
            GhostRoleMenuCategory.Independent => "ghost-role-menu-category-independent",
            _ => "ghost-role-menu-category-other",
        });
    }

    private readonly record struct RoleKey(
        string Name, string Description, string Rules, GhostRoleMenuCategory Category, bool CanRequest, FormattedMessage? Reason);

    private readonly record struct RoleCard(RoleKey Key, PanelContainer Panel, BoxContainer Row);

    private readonly record struct PendingRoleIcon(EntProtoId Prototype, PanelContainer Panel, TextureRect Image);
}
