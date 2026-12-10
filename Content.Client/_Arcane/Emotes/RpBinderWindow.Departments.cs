using System.Linq;
using System.Numerics;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.Emotes;

public sealed partial class RpBinderWindow
{
    private readonly List<DepartmentPrototype> _departments = [];
    private readonly HashSet<string> _visible = new(StringComparer.Ordinal);
    private readonly HashSet<string> _collapsedScopes = new(StringComparer.Ordinal);
    private readonly HashSet<(string, int)> _collapsedFolders = [];
    private readonly Dictionary<string, SpriteSpecifier?> _departmentSprites = new(StringComparer.Ordinal);
    private string? _scope;
    private Popup? _departmentsPopup;
    private RpBinderCreateWindow? _createWindow;
    private bool _customVisibility;

    internal IReadOnlyCollection<string> VisibleScopes => _visible;

    private void InitializeDepartments(string? requested)
    {
        _departments.AddRange(_prototypes.EnumeratePrototypes<DepartmentPrototype>()
            .OrderBy(d => Loc.GetString(d.Name), StringComparer.CurrentCulture));
        _scope = requested;
        BrowseDepartment.OnPressed += _ => ShowDepartmentPicker();
        ResetVisibility();
        if (requested != null && _visible.Contains(requested))
            _scope = requested;
        RefreshDepartments(initializing: true);
    }

    private IEnumerable<string> ScopeKeys()
    {
        yield return string.Empty;
        foreach (var department in _departments)
            yield return department.ID;
    }

    internal void ResetVisibility()
    {
        _customVisibility = Data.RememberDepartments && Data.VisibleDepartments != null;
        _visible.Clear();
        if (_customVisibility)
        {
            _visible.UnionWith(ScopeKeys().Where(id => Data.VisibleDepartments!.Contains(id)));
        }
        else if (!_binder.IsInRound)
        {
            _visible.UnionWith(ScopeKeys());
        }
        else
        {
            _visible.Add(string.Empty);
            if (_binder.CurrentDepartment is { } current)
                _visible.Add(current.ID);
        }
    }

    internal void ReloadLibrary()
    {
        _collapsedFolders.Clear();
        _collapsedScopes.Clear();
        ResetVisibility();
        RefreshDepartments();
        RefreshProfile();
    }

    internal void RefreshDepartments(bool initializing = false)
    {
        var current = _binder.CurrentDepartment;
        if (!_customVisibility)
            ResetVisibility();

        if (!_visible.Contains(_scope ?? string.Empty))
        {
            _scope = _visible.Contains(string.Empty) ? null : ScopeKeys().FirstOrDefault(id => _visible.Contains(id));
            if (!initializing)
                SelectTreeScope(_scope);
        }

        DepartmentTabs.RemoveAllChildren();
        foreach (var key in ScopeKeys().Where(id => _visible.Contains(id)))
        {
            var scope = key.Length == 0 ? null : key;
            var button = new Button
            {
                MinSize = new Vector2(30, 29),
                ToolTip = _binder.DepartmentName(scope),
                ToggleMode = true,
                Pressed = _scope == scope,
            };
            var icon = SpriteControl(ScopeSprite(scope), 20);
            icon.HorizontalAlignment = HAlignment.Center;
            icon.VerticalAlignment = VAlignment.Center;
            button.AddChild(icon);
            button.OnPressed += _ =>
            {
                _collapsedScopes.Remove(key);
                SelectTreeScope(scope);
                RefreshDepartments();
            };
            DepartmentTabs.AddChild(button);
        }

        DutyLabel.Text = !_binder.IsInRound
            ? Loc.GetString("arcane-rp-lobby")
            : current == null
                ? Loc.GetString("arcane-rp-no-department")
                : Loc.GetString("arcane-rp-on-duty", ("department", _binder.DepartmentName(current.ID)));
        DutyIcon.Texture = _binder.DepartmentIcon is { } duty ? _entities.System<SpriteSystem>().Frame0(duty) : null;
        DutyIcon.Visible = DutyIcon.Texture != null;
        RunEntry.Disabled = !_binder.IsInRound || _scope != null && _scope != current?.ID;
        RunEntry.ToolTip = RunEntry.Disabled ? Loc.GetString("arcane-rp-preview-only") : null;
        if (!initializing)
            RefreshList();
    }

    private SpriteSpecifier? ScopeSprite(string? scope)
    {
        if (scope == null)
            return _binder.Sprite(RpBinderController.BinderIcon);
        if (_binder.CurrentDepartment?.ID == scope && _binder.DepartmentIcon is { } current)
            return current;
        if (_departmentSprites.TryGetValue(scope, out var cached))
            return cached;
        if (_prototypes.TryIndex<DepartmentPrototype>(scope, out var department))
        {
            foreach (var role in department.Roles)
                if (_prototypes.TryIndex(role, out var job) && _prototypes.TryIndex(job.Icon, out JobIconPrototype? icon))
                    return _departmentSprites[scope] = icon.Icon;
        }
        return _departmentSprites[scope] = _binder.Sprite(RpBinderController.FolderIcon);
    }

    private void ShowDepartmentPicker()
    {
        if (_departmentsPopup is { Visible: true })
        {
            _departmentsPopup.Close();
            return;
        }

        var popup = new Popup();
        var panel = new PanelContainer { MinWidth = 250 };
        panel.AddStyleClass("BackgroundPanel");
        var layout = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 5, Margin = new Thickness(8) };
        var actions = new BoxContainer { SeparationOverride = 5 };
        var all = new Button { Text = Loc.GetString("arcane-rp-show-all"), HorizontalExpand = true };
        var defaults = new Button { Text = Loc.GetString("arcane-rp-reset-departments"), HorizontalExpand = true };
        actions.AddChild(all);
        actions.AddChild(defaults);
        layout.AddChild(actions);
        var scroll = new ScrollContainer { SetHeight = Math.Min(330, (_departments.Count + 1) * 25), HScrollEnabled = false };
        var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        scroll.AddChild(list);
        layout.AddChild(scroll);
        var checks = new Dictionary<string, CheckBox>(StringComparer.Ordinal);
        foreach (var key in ScopeKeys())
        {
            var check = new CheckBox { Text = _binder.DepartmentName(key.Length == 0 ? null : key), Pressed = _visible.Contains(key) };
            check.OnToggled += e =>
            {
                var old = _visible.ToArray();
                if (e.Pressed)
                    _visible.Add(key);
                else
                    _visible.Remove(key);
                Commit(old);
            };
            checks.Add(key, check);
            list.AddChild(check);
        }

        all.OnPressed += _ =>
        {
            var old = _visible.ToArray();
            _visible.UnionWith(ScopeKeys());
            Commit(old);
        };
        defaults.OnPressed += _ =>
        {
            var old = _visible.ToArray();
            _visible.Clear();
            if (_binder.IsInRound)
            {
                _visible.Add(string.Empty);
                if (_binder.CurrentDepartment is { } current)
                    _visible.Add(current.ID);
            }
            else
            {
                _visible.UnionWith(ScopeKeys());
            }
            Commit(old);
        };

        panel.AddChild(layout);
        popup.AddChild(panel);
        _departmentsPopup = popup;
        popup.OnPopupHide += () => _departmentsPopup = null;
        popup.OpenAtMouse();

        void Commit(string[] old)
        {
            _customVisibility = true;
            if (!_binder.SaveVisibility(_visible))
            {
                _visible.Clear();
                _visible.UnionWith(old);
                Report("arcane-rp-save-error", true);
            }

            foreach (var (id, check) in checks)
                check.Pressed = _visible.Contains(id);
            RefreshDepartments();
        }
    }

    private void SelectTreeScope(string? scope)
    {
        _scope = scope;
        _selected = null;
        _folder = -1;
        _capture = false;
        EntryPanel.Visible = false;
        NodePanel.Visible = true;
        FolderPanel.Visible = false;
        ProfilePanel.Visible = false;
        NodeHeading.Text = _visible.Count == 0 ? Loc.GetString("arcane-rp-no-visible") : _binder.DepartmentName(scope);
        NodeHelp.SetMessage(AsText(Loc.GetString("arcane-rp-select-node")));
        Status.SetMessage(new FormattedMessage());
    }

    private void ShowEntryPanel()
    {
        EntryPanel.Visible = true;
        NodePanel.Visible = false;
        RunEntry.Disabled = !_binder.IsInRound || _scope != null && _scope != _binder.CurrentDepartment?.ID;
        RunEntry.ToolTip = RunEntry.Disabled ? Loc.GetString("arcane-rp-preview-only") : null;
    }

    private void ShowProfiles()
    {
        _capture = false;
        _selected = null;
        _folder = -1;
        EntryPanel.Visible = false;
        NodePanel.Visible = true;
        FolderPanel.Visible = false;
        ProfilePanel.Visible = true;
        NodeHeading.Text = Loc.GetString("arcane-rp-profile");
        NodeHelp.SetMessage(AsText(Loc.GetString("arcane-rp-profile-hint")));
        RefreshList();
    }

    private void ShowFolder(int id)
    {
        var folder = Profile.Folders[id];
        _capture = false;
        _selected = null;
        _folder = id;
        EntryPanel.Visible = false;
        NodePanel.Visible = true;
        FolderPanel.Visible = true;
        ProfilePanel.Visible = false;
        NodeHeading.Text = Loc.GetString("arcane-rp-folder-kind");
        NodeHelp.SetMessage(AsText(Loc.GetString("arcane-rp-folder-hint")));
        FolderName.Text = folder.Name;
        _folderIcon = folder.Icon;
        SetPreview(FolderPreview, _folderIcon ?? RpBinderController.FolderIcon);
    }

    private void OpenCreator()
    {
        if (_createWindow != null || _visible.Count == 0)
            return;

        var parent = _folder >= 0 ? _folder : _selected?.Folder ?? -1;
        var scope = _scope;
        var profile = Profile;
        var parentFolder = parent >= 0 ? profile.Folders[parent] : null;
        var folder = Profile.Folders.Count < RpBinderData.MaxFolders && Profile.FolderDepth(parent) < RpBinderData.MaxDepth;
        var entry = Profile.Entries.Count < RpBinderData.MaxEntries;
        if (!folder && !entry)
        {
            Report("arcane-rp-limit", true);
            return;
        }

        var location = _binder.DepartmentName(scope);
        if (parent >= 0)
            location += " / " + Profile.Folders[parent].Name;
        var create = new RpBinderCreateWindow(_binder, location, folder, entry, Add);
        _createWindow = create;
        create.OnClose += () => _createWindow = null;
        create.OpenCentered();

        bool Add(bool isFolder, string name, RpIcon? icon)
        {
            if (_scope != scope || Profile != profile || !_visible.Contains(scope ?? string.Empty) ||
                (parent >= 0 && (parent >= Profile.Folders.Count || Profile.Folders[parent] != parentFolder)))
                return false;

            if (!isFolder)
            {
                LoadEntry(null);
                EntryName.Text = name;
                _entryIcon = icon;
                RefreshFolderChoices(parent);
                UpdateEntryPreview();
                return true;
            }

            var index = Profile.Folders.Count;
            Profile.Folders.Add(new RpFolder { Name = name, Icon = icon, Department = scope, Parent = parent });
            if (!Save())
            {
                Profile.Folders.RemoveAt(index);
                return false;
            }

            _collapsedScopes.Remove(scope ?? string.Empty);
            _collapsedFolders.Remove((scope ?? string.Empty, parent));
            ShowFolder(index);
            RefreshList();
            return true;
        }
    }

    private void RefreshList()
    {
        Entries.RemoveAllChildren();
        var query = Search.Text.Trim();
        foreach (var key in ScopeKeys().Where(id => _visible.Contains(id)))
        {
            var scope = key.Length == 0 ? null : key;
            var collapsed = _collapsedScopes.Contains(key);
            var activeRoot = _scope == scope && _folder == -1 && _selected == null && !EntryPanel.Visible && !ProfilePanel.Visible;
            AddRow(string.Empty, _binder.DepartmentName(scope), ScopeSprite(scope), activeRoot, collapsed,
                () => { SelectTreeScope(scope); RefreshDepartments(); },
                () => { Toggle(_collapsedScopes, key); RefreshList(); }, null);
            if (!collapsed || query.Length != 0)
                AddChildren(key, scope, -1, string.Empty, query);
        }

        NewEntry.Disabled = _visible.Count == 0 ||
            Profile.Folders.Count >= RpBinderData.MaxFolders && Profile.Entries.Count >= RpBinderData.MaxEntries;
    }

    private void AddChildren(string key, string? scope, int parent, string prefix, string query)
    {
        var folders = Enumerable.Range(0, Profile.Folders.Count)
            .Where(i => Profile.Folders[i].Parent == parent && Profile.FolderVisible(i, scope) && MatchesFolder(i, scope, query))
            .ToArray();
        var entries = Profile.Entries.Where(e => e.Department == scope && e.Folder == parent && Matches(e.Name, query)).ToArray();
        var visible = folders.Length + entries.Length;
        var position = 0;
        foreach (var index in folders)
        {
            var f = Profile.Folders[index];
            var last = ++position == visible;
            var collapsed = _collapsedFolders.Contains((key, index));
            AddRow(prefix + (last ? "L" : "T"), f.Name, _binder.Sprite(f.Icon ?? RpBinderController.FolderIcon),
                _scope == scope && _folder == index, collapsed,
                () => { _scope = scope; ShowFolder(index); RefreshDepartments(); },
                () => { Toggle(_collapsedFolders, (key, index)); RefreshList(); }, null);
            if (!collapsed || query.Length != 0)
                AddChildren(key, scope, index, prefix + (last ? " " : "|"), Matches(f.Name, query) ? string.Empty : query);
        }

        foreach (var entry in entries)
        {
            var last = ++position == visible;
            AddRow(prefix + (last ? "L" : "T"), entry.Name, _binder.EntrySprite(entry), _selected == entry, false,
                () => { _scope = scope; LoadEntry(entry); RefreshDepartments(); }, null, entry.Chord?.Display(_input));
        }
    }

    private bool MatchesFolder(int index, string? scope, string query)
    {
        return Matches(Profile.Folders[index].Name, query)
            || Profile.Entries.Any(e => e.Department == scope && Profile.ContainsFolder(e.Folder, index) && Matches(e.Name, query))
            || Enumerable.Range(0, Profile.Folders.Count).Any(child => child != index && Profile.ContainsFolder(child, index)
                && Profile.FolderVisible(child, scope) && Matches(Profile.Folders[child].Name, query));
    }

    private static bool Matches(string value, string query) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    private void AddRow(string branch, string label, SpriteSpecifier? sprite, bool active, bool collapsed,
        Action select, Action? expand, string? shortcut)
    {
        var row = new BoxContainer { SeparationOverride = 3 };
        if (branch.Length != 0)
            row.AddChild(new RpTreeBranches(branch));

        if (expand != null)
        {
            var toggle = new Button { Text = collapsed ? "▸" : "▾", MinWidth = 22 };
            toggle.OnPressed += _ => expand();
            row.AddChild(toggle);
        }

        row.AddChild(SpriteControl(sprite, 20));
        var button = new Button
        {
            Text = label,
            TextAlign = Label.AlignMode.Left,
            ToolTip = shortcut ?? label,
            ToggleMode = true,
            Pressed = active,
            ClipText = true,
            HorizontalExpand = true,
        };
        button.OnPressed += _ => select();
        row.AddChild(button);
        Entries.AddChild(row);
    }

    private TextureRect SpriteControl(SpriteSpecifier? sprite, float size)
    {
        return new TextureRect
        {
            SetSize = new Vector2(size, size),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
            Texture = sprite == null ? null : _entities.System<SpriteSystem>().Frame0(sprite),
        };
    }

    private static void Toggle<T>(HashSet<T> set, T value)
    {
        if (!set.Remove(value))
            set.Add(value);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Stop.Disabled = !_binder.IsRunning;
    }
}
