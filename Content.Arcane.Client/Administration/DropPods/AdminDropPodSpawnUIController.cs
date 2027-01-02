using Content.Client.Administration.Managers;
using Robust.Client.Placement;
using Robust.Client.Placement.Modes;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Administration.DropPods;

/// <summary>
/// Extends the native entity spawn window using its public controls and placement hijack API.
/// </summary>
public sealed partial class AdminDropPodSpawnUIController : UIController, IOnSystemChanged<PlacementSystem>
{
    [Dependency] private IClientAdminManager _admins = default!;
    [UISystemDependency] private readonly PlacementSystem? _placement = default;

    private const int DirectMode = 0;
    private const int SupplyPodMode = 1;

    private EntitySpawnWindow? _window;
    private BoxContainer? _row;
    private OptionButton? _mode;
    private bool _pending;
    private bool _podControlsActive;
    private bool _replaceWasDisabled;

    public override void Initialize()
    {
        base.Initialize();
        // These controllers live for the lifetime of the client, not the lifetime of an individual window.
        UIManager.WindowRoot.OnChildAdded += OnWindowOpened;
        UIManager.WindowRoot.OnChildRemoved += OnWindowClosed;
        _admins.AdminStatusUpdated += OnAdminStatusUpdated;
    }

    public void OnSystemLoaded(PlacementSystem system)
    {
        system.PlacementChanged += OnPlacementChanged;
    }

    public void OnSystemUnloaded(PlacementSystem system)
    {
        system.PlacementChanged -= OnPlacementChanged;
        RemoveOptions();
    }

    private void OnWindowOpened(Control control)
    {
        if (control is not EntitySpawnWindow window || !_admins.CanAdminPlace() || _window == window)
            return;

        // Use the layout beside the engine's existing placement controls instead of replacing its spawn window.
        if (window.OverrideMenu.Parent is not BoxContainer controls || controls.Parent is not BoxContainer layout)
            return;

        RemoveOptions();
        _window = window;
        _row = new BoxContainer { Name = "AdminDropPodSpawnOptions", Orientation = BoxContainer.LayoutOrientation.Horizontal };
        _row.AddChild(new Label { Text = Loc.GetString("admin-droppod-spawn-mode") });
        _mode = new OptionButton
        {
            HorizontalExpand = true,
            ToolTip = Loc.GetString("admin-droppod-spawn-tooltip"),
        };
        _mode.AddItem(Loc.GetString("admin-droppod-spawn-direct"), DirectMode);
        _mode.AddItem(Loc.GetString("admin-droppod-spawn-pod"), SupplyPodMode);
        _mode.SelectId(DirectMode);
        _mode.OnItemSelected += OnModeSelected;
        _row.AddChild(_mode);

        layout.AddChild(_row);
        _row.SetPositionInParent(controls.GetPositionInParent() + 1);
    }

    private void OnWindowClosed(Control control)
    {
        if (control == _window)
            RemoveOptions();
    }

    private void RemoveOptions()
    {
        if (_mode != null)
            _mode.OnItemSelected -= OnModeSelected;
        if (_window is { Disposed: false } window)
            UpdateNativeControls(window, false);
        _row?.Orphan();
        _window = null;
        _row = null;
        _mode = null;
        _pending = false;
        _podControlsActive = false;
    }

    private void OnAdminStatusUpdated()
    {
        if (!_admins.CanAdminPlace())
        {
            if (_placement?.Hijack is AdminDropPodPlacementHijack)
                _placement.Clear();
            RemoveOptions();
            return;
        }

        if (UIManager.TryGetFirstWindow<EntitySpawnWindow>(out var window) && window is { IsOpen: true })
            OnWindowOpened(window);
    }

    private void OnModeSelected(OptionButton.ItemSelectedEventArgs args)
    {
        _mode?.SelectId(args.Id);
        ApplyMode();
    }

    private void OnPlacementChanged(object? sender, EventArgs args)
    {
        // The engine notifies before updating its selection. Rebind once after it completes.
        if (_mode?.SelectedId == SupplyPodMode || _placement?.Hijack is AdminDropPodPlacementHijack)
            _pending = true;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (!_pending)
            return;

        _pending = false;
        ApplyMode();
    }

    private void ApplyMode()
    {
        if (_window is not { IsOpen: true } window || _mode == null || !_admins.CanAdminPlace())
            return;

        var viaPod = _mode.SelectedId == SupplyPodMode;
        UpdateNativeControls(window, viaPod);

        if (_placement is not { IsActive: true } placement || placement.CurrentPermission is not { IsTile: false } info)
            return;

        var selected = window.SelectedPrototype;
        if (selected == null || selected.ID != info.EntityType)
            return;

        var hijack = placement.Hijack as AdminDropPodPlacementHijack;
        if (placement.Hijack != null && hijack == null)
            return;

        // A stale SelectedPrototype can survive native ClearSelection. Only start a pod from a current list selection.
        if (viaPod && hijack == null && window.SelectedButton == null)
            return;

        if ((hijack != null) == viaPod)
            return;

        var selectedButton = window.SelectedButton;
        if (viaPod)
        {
            // A supply pod is an individual delivery, not a bulk placement or replacement operation.
            var podPlacement = new PlacementInformation
            {
                EntityType = info.EntityType,
                IsTile = false,
                PlacementOption = nameof(PlaceFree),
                Range = info.Range,
            };
            placement.BeginPlacing(podPlacement, new AdminDropPodPlacementHijack(selected, info));
        }
        else
        {
            placement.BeginPlacing(hijack!.DirectPlacement);
        }

        // BeginPlacing clears the native selection; retain the selected entity in its own list.
        window.SelectedPrototype = selected;
        window.SelectedButton = selectedButton;
        if (selectedButton != null)
            selectedButton.ActualButton.Pressed = true;
        UpdateNativeControls(window, viaPod);
        _pending = false;
    }

    private void UpdateNativeControls(EntitySpawnWindow window, bool viaPod)
    {
        if (viaPod)
        {
            if (!_podControlsActive)
                _replaceWasDisabled = window.ReplaceButton.Disabled;
            _podControlsActive = true;
            window.ReplaceButton.Disabled = true;
            window.OverrideMenu.Disabled = true;
        }
        else if (_podControlsActive)
        {
            _podControlsActive = false;
            window.ReplaceButton.Disabled = _replaceWasDisabled;
            window.OverrideMenu.Disabled = window.EraseButton.Pressed;
        }
    }
}
