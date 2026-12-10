using System.Linq;
using Content.Client.Stylesheets;
using Content.Shared.Roles;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.Emotes;

public sealed partial class RpBinderWindow
{
    private readonly List<DepartmentPrototype> _departments = [];
    private string? _scope;
    private string? _preview;

    private void InitializeDepartments(string? requested)
    {
        _departments.AddRange(_prototypes.EnumeratePrototypes<DepartmentPrototype>()
            .OrderBy(d => Loc.GetString(d.Name), StringComparer.CurrentCulture));
        BrowseDepartment.AddItem(Loc.GetString("arcane-rp-auto-department"), 0);
        for (var i = 0; i < _departments.Count; i++)
            BrowseDepartment.AddItem(Loc.GetString(_departments[i].Name), i + 1);
        BrowseDepartment.SelectId(0);
        BrowseDepartment.OnItemSelected += e =>
        {
            BrowseDepartment.SelectId(e.Id);
            _preview = e.Id > 0 ? _departments[e.Id - 1].ID : null;
            SelectScope(_preview ?? _binder.CurrentDepartment?.ID);
        };
        _scope = requested;
        RefreshDepartments(initializing: true);
    }

    internal void RefreshDepartments(bool initializing = false)
    {
        var current = _binder.CurrentDepartment;
        var available = _preview ?? current?.ID;
        if (_scope != null && _scope != available)
        {
            _scope = null;
            if (!initializing)
            {
                LoadEntry(null);
                RefreshList();
            }
        }

        DepartmentTabs.RemoveAllChildren();
        AddTab(null, available != null ? StyleClass.ButtonOpenRight : null);
        if (available != null)
            AddTab(available, StyleClass.ButtonOpenLeft);

        DutyLabel.Text = current == null
            ? Loc.GetString("arcane-rp-no-department")
            : Loc.GetString("arcane-rp-on-duty", ("department", _binder.DepartmentName(current.ID)));
        DutyIcon.Texture = _binder.DepartmentIcon is { } icon
            ? _entities.System<SpriteSystem>().Frame0(icon)
            : null;
        DutyIcon.Visible = DutyIcon.Texture != null;
        RunEntry.Disabled = _scope != null && _scope != current?.ID;
        RunEntry.ToolTip = RunEntry.Disabled ? Loc.GetString("arcane-rp-preview-only") : null;
    }

    private void AddTab(string? scope, string? join)
    {
        var button = new Button
        {
            Text = _binder.DepartmentName(scope),
            Pressed = _scope == scope,
            ToggleMode = true,
        };
        if (join != null)
            button.AddStyleClass(join);
        button.OnPressed += _ => SelectScope(scope);
        DepartmentTabs.AddChild(button);
    }

    private void SelectScope(string? scope)
    {
        if (_scope != scope)
        {
            _scope = scope;
            LoadEntry(null);
            RefreshList();
        }
        RefreshDepartments();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Stop.Disabled = !_binder.IsRunning;
    }
}
