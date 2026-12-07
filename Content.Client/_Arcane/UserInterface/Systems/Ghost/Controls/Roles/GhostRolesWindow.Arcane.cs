using System.Linq;
using System.Numerics;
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
        GhostRoleMenuCategory.Animals,
        GhostRoleMenuCategory.Antagonists,
        GhostRoleMenuCategory.Silicon,
        GhostRoleMenuCategory.Station,
        GhostRoleMenuCategory.Independent,
        GhostRoleMenuCategory.Other,
    ];

    private const float PortraitSize = 44;
    private const float CardActionsWidth = 302;
    private const int IconsPerFrame = 3;
    private readonly Dictionary<EntProtoId, Texture?> _roleIcons = new();
    private readonly List<PendingRoleIcon> _pendingRoleIcons = new();
    private readonly List<RoleCard> _roleCards = new();
    private readonly List<(GhostRoleMenuCategory? Category, Button Button)> _roleTabs = new();
    private readonly HashSet<RoleKey> _expandedRoleGroups = new();
    private GhostRoleMenuCategory? _roleCategory;
    private DefaultWindow? _roleDetails;
    private bool _hasRoleState;
    private bool _refreshRoleIcons;

    private void InitializeRoleMenu()
    {
        RoleSearch.OnTextChanged += _ => FilterRoles(resetScroll: true);
        RoleScroll.OnScrolled += InvalidateRoleIcons;
        RoleScroll.OnResized += InvalidateRoleIcons;
        AddRoleTab(null, Loc.GetString("ghost-role-menu-category-all"));
        foreach (var category in CategoryOrder)
            AddRoleTab(category, GetCategoryLabel(category));

        RefreshRoleTabs();
    }

    /// <summary>
    /// Updates the browser from the authoritative EUI snapshot without resetting the search or active tab.
    /// </summary>
    public void SetRoles(IReadOnlyList<GhostRoleInfo> roles)
    {
        _hasRoleState = true;
        var scroll = RoleScroll.GetScrollValue();
        var systems = IoCManager.Resolve<IEntitySystemManager>();
        var sprites = systems.GetEntitySystem<SpriteSystem>();
        var requirements = IoCManager.Resolve<JobRequirementsManager>();
        var groups = roles.GroupBy(role =>
        {
            var allowed = requirements.IsAllowed(role.RolePrototypes.Item1, role.RolePrototypes.Item2, null, out var reason);
            return new RoleKey(role.Name, role.Description, role.Rules, role.Category, allowed, reason);
        });

        EntryContainer.RemoveAllChildren();
        _roleCards.Clear();
        _pendingRoleIcons.Clear();
        var present = new HashSet<RoleKey>();
        foreach (var group in groups.OrderBy(group => group.Key.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            present.Add(group.Key);
            var card = MakeRoleCard(group.Key, group.OrderBy(role => role.Identifier).ToArray(), sprites);
            _roleCards.Add(new RoleCard(group.Key, card));
            EntryContainer.AddChild(card);
        }

        _expandedRoleGroups.IntersectWith(present);
        RefreshRoleTabs();
        FilterRoles(resetScroll: false);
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
        var button = new Button { Text = label, ToggleMode = true, MinHeight = 28 };
        if (category is GhostRoleMenuCategory.Animals)
            button.AddStyleClass(StyleClass.Positive);
        else if (category is GhostRoleMenuCategory.Antagonists)
            button.AddStyleClass(StyleClass.Negative);

        button.OnPressed += _ =>
        {
            _roleCategory = category;
            RefreshRoleTabs();
            FilterRoles(resetScroll: true);
        };
        _roleTabs.Add((category, button));
        CategoryBar.AddChild(button);
    }

    private void RefreshRoleTabs()
    {
        foreach (var (category, button) in _roleTabs)
            button.Pressed = category == _roleCategory;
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

        NoRolesMessage.Visible = _hasRoleState && !any;
        NoRolesMessage.Text = _roleCards.Count == 0
            ? Loc.GetString("ghost-roles-window-no-roles-available-label")
            : Loc.GetString("ghost-role-menu-no-results");

        InvalidateRoleIcons();
        if (resetScroll)
            RoleScroll.SetScrollValue(Vector2.Zero);
    }

    private PanelContainer MakeRoleCard(
        RoleKey key,
        GhostRoleInfo[] roles,
        SpriteSystem sprites)
    {
        var panel = new PanelContainer { StyleClasses = { StyleClass.PanelInsetDark } };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 5,
            Margin = new Thickness(9, 6),
        };
        panel.AddChild(body);

        var header = new BoxContainer { SeparationOverride = 8, MinHeight = PortraitSize };
        body.AddChild(header);

        var preview = new PanelContainer
        {
            MinSize = new Vector2(PortraitSize),
            StyleClasses = { StyleClass.PanelDeep },
            VerticalAlignment = VAlignment.Center,
        };
        header.AddChild(preview);
        if (roles[0].IconPrototype is { } prototype)
        {
            var image = new TextureRect
            {
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                SetSize = new Vector2(PortraitSize - 6),
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            };
            preview.AddChild(image);
            if (_roleIcons.TryGetValue(prototype, out var cached))
                image.Texture = cached;
            else
                _pendingRoleIcons.Add(new PendingRoleIcon(prototype, panel, image));
        }

        var caption = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
        };
        header.AddChild(caption);
        caption.AddChild(new Label
        {
            Text = roles.Length == 1
                ? key.Name
                : Loc.GetString("ghost-role-menu-group-title", ("name", key.Name), ("count", roles.Length)),
            ToolTip = key.Name,
            ClipText = true,
        });
        caption.AddChild(new Label { Text = GetCategoryLabel(key.Category), StyleClasses = { StyleClass.LabelWeak } });

        var details = new Button
        {
            Text = Loc.GetString("ghost-role-menu-details"),
            VerticalAlignment = VAlignment.Center,
        };
        details.OnPressed += _ => ShowRoleDetails(key);
        header.AddChild(details);

        if (roles.Length == 1)
        {
            var buttons = MakeRoleButtons(key, roles, sprites);
            buttons.MinWidth = CardActionsWidth;
            buttons.VerticalAlignment = VAlignment.Center;
            header.AddChild(buttons);
            return panel;
        }

        var expand = new Button
        {
            Text = Loc.GetString("ghost-roles-window-available-button", ("rolesCount", roles.Length)),
            ToggleMode = true,
            Pressed = _expandedRoleGroups.Contains(key),
            VerticalAlignment = VAlignment.Center,
            MinWidth = CardActionsWidth,
        };
        header.AddChild(expand);

        GhostRoleButtonsBox? choices = null;
        if (expand.Pressed)
        {
            choices = MakeRoleButtons(key, roles, sprites);
            body.AddChild(choices);
        }

        expand.OnPressed += _ =>
        {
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
        return panel;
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

                var prototypes = IoCManager.Resolve<IPrototypeManager>();
                if (prototypes.TryIndex(pending.Prototype, out var prototype))
                {
                    var sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
                    texture = sprites.GetPrototypeIcon(prototype).Default;
                }

                _roleIcons[pending.Prototype] = texture;
            }

            pending.Image.Texture = texture;
            _pendingRoleIcons.RemoveAt(i);
        }
    }

    private void ShowRoleDetails(RoleKey key)
    {
        CloseRoleDetails();
        var window = new DefaultWindow { Title = key.Name, MinSize = new Vector2(360, 240), SetSize = new Vector2(520, 390) };
        _roleDetails = window;
        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        window.Contents.AddChild(scroll);
        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            HorizontalExpand = true,
            Margin = new Thickness(12, 8),
        };
        scroll.AddChild(text);

        if (!string.IsNullOrWhiteSpace(key.Description))
        {
            text.AddChild(new Label
            {
                Text = Loc.GetString("ghost-role-menu-description"),
                StyleClasses = { StyleClass.LabelKeyText },
            });
            var description = new RichTextLabel();
            description.SetMessage(key.Description);
            text.AddChild(description);
        }

        text.AddChild(new Label
        {
            Text = Loc.GetString("ghost-role-menu-rules"),
            StyleClasses = { StyleClass.LabelKeyText },
        });
        var rules = new RichTextLabel();
        rules.SetMessage(FormattedMessage.FromMarkupPermissive(key.Rules));
        text.AddChild(rules);
        window.OnClose += () => _roleDetails = null;
        window.OpenCentered();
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

    private readonly record struct RoleCard(RoleKey Key, PanelContainer Panel);

    private readonly record struct PendingRoleIcon(EntProtoId Prototype, PanelContainer Panel, TextureRect Image);
}
