using Content.Client.UserInterface.Systems.Actions.Widgets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Actions;

/// <summary>
/// Keeps a flow-layout anchor in the current HUD while positioning the bar in its screen's layout space.
/// </summary>
public sealed class ActionBarPlacement : IDisposable
{
    private readonly ActionsBar _bar;
    private readonly ArcaneActionButtonContainer _container;
    private readonly ActionsBarDragHandle _grip;
    private readonly ActionsBarLayoutUIController _layout;
    private readonly LayoutContainer? _space;
    private readonly UIScreen? _screen;
    private readonly Control _parent;
    private readonly int _index;
    private readonly Control _anchor;
    private bool _floating;
    private Vector2 _flowPosition;
    private Vector2 _grabOffset;

    public ActionBarPlacement(ActionsBar bar, ArcaneActionButtonContainer container,
        ActionsBarDragHandle grip, ActionsBarLayoutUIController layout)
    {
        _bar = bar;
        _container = container;
        _grip = grip;
        _layout = layout;
        _parent = bar.Parent!;
        _index = bar.GetPositionInParent();
        _anchor = new Control { MinSize = bar.DesiredSize, MouseFilter = Control.MouseFilterMode.Ignore };
        for (Control? ancestor = _parent; ancestor != null; ancestor = ancestor.Parent)
        {
            if (_space == null && ancestor is LayoutContainer space)
                _space = space;
            if (ancestor is UIScreen currentScreen)
            {
                _screen = currentScreen;
                break;
            }
        }

        container.PositionSpace = _space;
        if (_layout.BarPosition != null)
            UpdateFloating();

        container.ReturnHintChanged += grip.SetHighlighted;
        grip.DragStarted += OnDragStarted;
        grip.Dragged += OnDragged;
        grip.ResetRequested += layout.Reset;
    }

    public void Dispose()
    {
        if (!_bar.Disposed && !_parent.Disposed)
            SetFloating(false);
        _container.ReturnHintChanged -= _grip.SetHighlighted;
        _grip.DragStarted -= OnDragStarted;
        _grip.Dragged -= OnDragged;
        _grip.ResetRequested -= _layout.Reset;
        _grip.Orphan();
    }

    public void Update()
    {
        if (_bar.Disposed || _space == null || _space.Disposed)
            return;

        if (!_floating && _layout.BarPosition == null && !_bar.IsArrangeValid)
            return;
        UpdateFloating();
        if (!_floating)
        {
            _container.SetBarPlacement(_bar, _bar.GlobalPosition - _space.GlobalPosition);
            return;
        }

        _anchor.MinSize = _bar.DesiredSize;
        var position = _layout.FreePlacementEnabled && _layout.BarPosition is { } custom
            ? Clamp(custom)
            : _anchor.IsArrangeValid ? _anchor.GlobalPosition - _space.GlobalPosition : _flowPosition;
        ApplyPosition(position);
    }

    private void ApplyPosition(Vector2 position)
    {
        _container.SetBarPlacement(_bar, position);
        if (_bar.GetValue<float>(LayoutContainer.MarginLeftProperty).Equals(position.X)
            && _bar.GetValue<float>(LayoutContainer.MarginTopProperty).Equals(position.Y))
            return;

        LayoutContainer.SetAnchorPreset(_bar, LayoutContainer.LayoutPreset.TopLeft);
        LayoutContainer.SetMarginLeft(_bar, position.X);
        LayoutContainer.SetMarginRight(_bar, position.X);
        LayoutContainer.SetMarginTop(_bar, position.Y);
        LayoutContainer.SetMarginBottom(_bar, position.Y);
    }

    private void UpdateFloating()
    {
        var floating = _layout.FreePlacementEnabled
            && (_layout.BarPosition != null || _layout.SlotPositions.Count > 0);
        SetFloating(floating);
    }

    private void SetFloating(bool floating)
    {
        if (_screen == null || _space == null || floating == _floating)
            return;

        // Keep the native HUD layout until there is an actual custom placement.
        // It must be correct even before the first frame update and after resetting the layout.
        if (floating)
        {
            _flowPosition = _bar.GlobalPosition - _space.GlobalPosition;
            _anchor.MinSize = _bar.DesiredSize;
            _anchor.InvalidateArrange();
        }
        _grip.ReparentBar(() =>
        {
            _screen.RemoveWidget<ActionsBar>();
            if (floating)
            {
                _parent.AddChild(_anchor);
                _anchor.SetPositionInParent(_index);
                _space.AddChild(_bar);
                if (_space != _screen)
                    _screen.AddWidgetDirect(_bar);
            }
            else
            {
                _parent.RemoveChild(_anchor);
                _parent.AddChild(_bar);
                _bar.SetPositionInParent(_index);
                if (_parent != _screen)
                    _screen.AddWidgetDirect(_bar);
            }
        });
        _floating = floating;
        if (floating)
            ApplyPosition(_layout.BarPosition ?? _flowPosition);
    }

    private Vector2 Clamp(Vector2 position) => _space == null || _space.Size.X <= 0 || _space.Size.Y <= 0 ? position
        : Vector2.Clamp(position, Vector2.Zero, Vector2.Max(Vector2.Zero, _space.Size - _bar.DesiredSize));

    private void OnDragStarted(Vector2 mouse) => _grabOffset = mouse - _bar.GlobalPosition;

    private void OnDragged(Vector2 mouse)
    {
        if (_space != null)
            _layout.SetBarPosition(Clamp(mouse - _grabOffset - _space.GlobalPosition));
    }
}
