using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Ghost;
using Content.Client.UserInterface.Controls;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

public sealed partial class GhostTargetWindow
{
    private const float WarpButtonWidth = 176;
    private const int WarpButtonGap = 6;
    private const int MaxWarpColumns = 5;

    private HashSet<NetEntity> _warpPoints = new();
    private Dictionary<NetEntity, GhostWarpPlayerDetail>? _players;
    private Dictionary<NetEntity, GhostWarpAntagonist>? _antagonists;
    private readonly List<WarpSection> _warpSections = new();

    public void SetDetails(GhostWarpDetailsEvent details)
    {
        _players = details.Players.ToDictionary(p => p.Entity);
        _antagonists = details.Antagonists.ToDictionary(a => a.Entity);
    }

    private void AddGroupedButtons()
    {
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var resources = IoCManager.Resolve<IResourceCache>();
        var buttonStyles = new Dictionary<Color, WarpButtonStyle>();
        var sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
        var players = _players!;
        var antagonists = _antagonists!;
        var entries = new List<WarpEntry>(_warpPoints.Count + players.Count + antagonists.Count);

        foreach (var (name, target) in _warps)
        {
            if (_warpPoints.Contains(target))
                entries.Add(new WarpEntry(WarpSectionKind.Places, default, name, target));
            else if (!players.ContainsKey(target) && !antagonists.ContainsKey(target))
                entries.Add(new WarpEntry(WarpSectionKind.Other, default, name, target));
        }

        foreach (var antagonist in antagonists.Values)
        {
            if (_warpPoints.Contains(antagonist.Entity))
                continue;

            var group = new WarpGroupKey(antagonist.AntagonistName, antagonist.AntagonistName, AntagonistWarpColor, antagonist.Weight);
            entries.Add(new WarpEntry(WarpSectionKind.Antagonists, group, antagonist.DisplayName, antagonist.Entity, antagonist.Description));
        }

        foreach (var player in players.Values)
        {
            if (_warpPoints.Contains(player.Entity) || antagonists.ContainsKey(player.Entity))
                continue;

            var kind = player.State switch
            {
                GhostWarpPlayerState.Dead => WarpSectionKind.Dead,
                GhostWarpPlayerState.Left => WarpSectionKind.Left,
                GhostWarpPlayerState.Ghost => WarpSectionKind.Ghosts,
                _ => WarpSectionKind.Alive,
            };

            var department = player.DepartmentId is { } id && prototypes.TryIndex<DepartmentPrototype>(id, out var dept)
                ? new WarpGroupKey(dept.ID, Loc.GetString(dept.Name), GetDepartmentWarpColor(dept), -dept.Weight)
                : new WarpGroupKey(null, null, null, int.MaxValue);

            entries.Add(new WarpEntry(kind, department, player.DisplayName, player.Entity, player.JobName, player.JobIconId));
        }

        foreach (var section in entries.GroupBy(entry => entry.Section).OrderBy(section => section.Key))
        {
            var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 5 };
            var header = new StripeBack();
            header.AddChild(new Label
            {
                Text = Loc.GetString(SectionTitle(section.Key)),
                StyleClasses = { "LabelBig" },
                Align = Label.AlignMode.Center,
            });
            box.AddChild(header);

            var groups = new List<WarpGroup>();
            foreach (var group in section.GroupBy(entry => entry.Group)
                         .OrderBy(group => group.Key.SortOrder)
                         .ThenBy(group => group.Key.Id, StringComparer.Ordinal))
            {
                var groupBox = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
                var count = new Label { StyleClasses = { "LabelSecondaryColor" } };
                var grid = new GridContainer { Columns = GetWarpColumns(), HSeparationOverride = WarpButtonGap };
                var buttons = new List<WarpButton>();

                var color = section.Key == WarpSectionKind.Places ? LocationWarpColor : group.Key.Color;
                WarpButtonStyle? style = null;
                if (color is { } tint && !buttonStyles.TryGetValue(tint, out style))
                {
                    style = WarpButtonStyle.Create(resources, tint);
                    buttonStyles.Add(tint, style);
                }

                foreach (var entry in group.OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    var button = CreateGroupButton(entry, prototypes, sprites, style);
                    grid.AddChild(button);
                    buttons.Add(new WarpButton(button, entry.Name, entry.Tooltip, entry.Group.Name));
                }

                groupBox.AddChild(count);
                groupBox.AddChild(grid);
                box.AddChild(groupBox);
                groups.Add(new WarpGroup(groupBox, count, grid, group.Key.Name, buttons));
            }

            ButtonContainer.AddChild(box);
            _warpSections.Add(new WarpSection(box, groups));
        }

        UpdateGroupedVisibility();
    }

    private Button CreateGroupButton(WarpEntry entry, IPrototypeManager prototypes, SpriteSystem sprites, WarpButtonStyle? style)
    {
        var button = style == null ? new Button() : new ColoredWarpButton(style);
        button.SetWidth = WarpButtonWidth;
        button.MinHeight = 24;
        button.ClipText = true;
        button.ToolTip = entry.Tooltip;
        button.TooltipDelay = 0.1f;
        button.OnPressed += _ => WarpClicked?.Invoke(entry.Target);

        if (entry.JobIcon is not { } iconId || !prototypes.TryIndex<JobIconPrototype>(iconId, out var icon))
        {
            button.Text = entry.Name;
            return button;
        }

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
            SeparationOverride = 4,
        };
        row.AddChild(new TextureRect
        {
            Texture = sprites.Frame0(icon.Icon),
            TextureScale = new Vector2(2, 2),
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        });
        row.AddChild(new Label
        {
            Text = entry.Name,
            ClipText = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        });
        button.AddChild(row);
        return button;
    }

    private void UpdateGroupedVisibility()
    {
        foreach (var section in _warpSections)
        {
            var sectionVisible = false;
            foreach (var group in section.Groups)
            {
                var visible = 0;
                foreach (var button in group.Buttons)
                {
                    button.Control.Visible = _searchText.Length == 0 ||
                                             MatchesSearch(button.Name) || MatchesSearch(button.Tooltip) ||
                                             MatchesSearch(button.GroupName);
                    if (button.Control.Visible)
                        visible++;
                }

                group.Container.Visible = visible > 0;
                if (group.Container.Visible)
                {
                    group.Count.Text = group.Name == null
                        ? Loc.GetString("ghost-warp-section-count", ("count", visible))
                        : Loc.GetString("ghost-warp-group-count", ("name", group.Name), ("count", visible));
                    sectionVisible = true;
                }
            }

            section.Container.Visible = sectionVisible;
        }
    }

    private bool MatchesSearch(string? text) => text?.Contains(_searchText, StringComparison.OrdinalIgnoreCase) == true;

    private int GetWarpColumns()
    {
        return Math.Clamp((int) ((ButtonContainer.Width + WarpButtonGap) / (WarpButtonWidth + WarpButtonGap)), 1, MaxWarpColumns);
    }

    private void ResizeWarpGrids()
    {
        var columns = GetWarpColumns();
        foreach (var section in _warpSections)
        foreach (var group in section.Groups)
        {
            if (group.Grid.Columns != columns)
                group.Grid.Columns = columns;
        }
    }

    private static string SectionTitle(WarpSectionKind kind) => kind switch
    {
        WarpSectionKind.Antagonists => "ghost-warp-section-antagonists",
        WarpSectionKind.Alive => "ghost-warp-section-alive",
        WarpSectionKind.Ghosts => "ghost-warp-section-ghosts",
        WarpSectionKind.Left => "ghost-warp-section-left",
        WarpSectionKind.Dead => "ghost-warp-section-dead",
        WarpSectionKind.Places => "ghost-warp-section-places",
        _ => "ghost-warp-section-other",
    };

    private enum WarpSectionKind : byte
    {
        Antagonists,
        Alive,
        Ghosts,
        Left,
        Dead,
        Places,
        Other,
    }

    private readonly record struct WarpGroupKey(string? Id, string? Name, Color? Color, int SortOrder);
    private readonly record struct WarpEntry(WarpSectionKind Section, WarpGroupKey Group, string Name, NetEntity Target, string? Tooltip = null, string? JobIcon = null);
    private readonly record struct WarpButton(Button Control, string Name, string? Tooltip, string? GroupName);
    private sealed record WarpGroup(BoxContainer Container, Label Count, GridContainer Grid, string? Name, List<WarpButton> Buttons);
    private sealed record WarpSection(BoxContainer Container, List<WarpGroup> Groups);
}
