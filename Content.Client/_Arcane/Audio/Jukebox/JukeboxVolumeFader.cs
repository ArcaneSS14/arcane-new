using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Range = Robust.Client.UserInterface.Controls.Range;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client._Arcane.Audio.Jukebox;

/// <summary>
/// A compact vertical audio fader. Motion updates the local readout; release commits the change.
/// </summary>
public sealed class JukeboxVolumeFader : Range
{
    private const float RailInset = 6f;
    private const float KeyStep = 5f;

    private static readonly Color RailFrame = Color.FromHex("#385262");
    private static readonly Color Rail = Color.FromHex("#07131D");
    private static readonly Color Tick = Color.FromHex("#406072");
    private static readonly Color Fill = Color.FromHex("#69D5B3");
    private static readonly Color ThumbFrame = Color.FromHex("#182A34");
    private static readonly Color Thumb = Color.FromHex("#B2CFD4");
    private static readonly Color ThumbActive = Color.FromHex("#D5F9E8");
    private static readonly Color ThumbGrip = Color.FromHex("#41786E");

    private bool _dragging;
    private BoundKeyFunction? _adjustingKey;
    private float _startValue;

    /// <summary>
    /// True while the player is adjusting a value that has not been committed.
    /// </summary>
    public bool Grabbed => _dragging || _adjustingKey.HasValue;
    /// <summary>
    /// Called after release or cancellation; the argument indicates whether to send a new value.
    /// </summary>
    public event Action<bool>? OnAdjustmentFinished;

    public JukeboxVolumeFader()
    {
        MinWidth = 28;
        MinHeight = 52;
        Rounded = true;
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Pointer;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick)
        {
            if (Grabbed)
                return;

            _startValue = Value;
            _dragging = true;
            UserInterfaceManager.ControlFocused = this;
            ApplyPointer(args.RelativePosition.Y);
            args.Handle();
            return;
        }

        if (!HasKeyboardFocus() || _dragging || !TryGetKeyboardValue(args.Function, out var value))
            return;

        if (!_adjustingKey.HasValue)
        {
            _startValue = Value;
            _adjustingKey = args.Function;
        }

        if (_adjustingKey.Value == args.Function)
            Value = value;

        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function == EngineKeyFunctions.UIClick && _dragging)
        {
            ApplyPointer(args.RelativePosition.Y);
            _dragging = false;
        }
        else if (_adjustingKey == args.Function)
        {
            _adjustingKey = null;
        }
        else
        {
            return;
        }

        args.Handle();
        OnAdjustmentFinished?.Invoke(Value != _startValue);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (_dragging)
            ApplyPointer(args.RelativePosition.Y);
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();

        if (!_dragging)
            return;

        _dragging = false;
        Value = _startValue;
        OnAdjustmentFinished?.Invoke(false);
    }

    protected override void KeyboardFocusExited()
    {
        base.KeyboardFocusExited();

        if (!_adjustingKey.HasValue)
            return;

        _adjustingKey = null;
        Value = _startValue;
        OnAdjustmentFinished?.Invoke(false);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = UIScale;
        var center = PixelWidth / 2f;
        var top = RailInset * scale;
        var bottom = PixelHeight - top;
        if (bottom <= top)
            return;

        var ratio = MaxValue > MinValue ? GetAsRatio() : 0f;
        var thumb = MathF.Round(bottom - ratio * (bottom - top));
        var active = Grabbed || HasKeyboardFocus();
        var edge = MathF.Max(1f, MathF.Round(scale));

        handle.DrawRect(new UIBox2(center - 4f * scale, top - edge, center + 4f * scale, bottom + edge), RailFrame);
        handle.DrawRect(new UIBox2(center - 4f * scale + edge, top, center + 4f * scale - edge, bottom), Rail);

        for (var i = 0; i <= 4; i++)
        {
            var tick = MathF.Round(top + (bottom - top) * i * 0.25f);
            var extent = (i == 0 || i == 4 ? 12f : 10f) * scale;
            handle.DrawRect(new UIBox2(center - extent, tick, center - 7f * scale, tick + edge), Tick);
            handle.DrawRect(new UIBox2(center + 7f * scale, tick, center + extent, tick + edge), Tick);
        }

        if (thumb < bottom)
            handle.DrawRect(new UIBox2(center - 2f * scale, thumb, center + 2f * scale, bottom), Fill);

        var thumbHalfWidth = 10f * scale;
        var thumbHalfHeight = 4f * scale;
        handle.DrawRect(new UIBox2(center - thumbHalfWidth, thumb - thumbHalfHeight,
            center + thumbHalfWidth, thumb + thumbHalfHeight), ThumbFrame);
        handle.DrawRect(new UIBox2(center - thumbHalfWidth + edge, thumb - thumbHalfHeight + edge,
            center + thumbHalfWidth - edge, thumb + thumbHalfHeight - edge), active ? ThumbActive : Thumb);
        handle.DrawRect(new UIBox2(center - 5f * scale, thumb, center + 5f * scale, thumb + edge), ThumbGrip);
    }

    private void ApplyPointer(float y)
    {
        var range = Height - RailInset * 2f;
        if (range > 0)
            SetAsRatio(Math.Clamp((Height - RailInset - y) / range, 0f, 1f));
    }

    private bool TryGetKeyboardValue(BoundKeyFunction key, out float value)
    {
        if (key == EngineKeyFunctions.TextCursorUp || key == EngineKeyFunctions.TextCursorRight)
            value = Value + KeyStep;
        else if (key == EngineKeyFunctions.TextCursorDown || key == EngineKeyFunctions.TextCursorLeft)
            value = Value - KeyStep;
        else if (key == EngineKeyFunctions.TextCursorBegin)
            value = MinValue;
        else if (key == EngineKeyFunctions.TextCursorEnd)
            value = MaxValue;
        else
        {
            value = Value;
            return false;
        }

        return true;
    }
}
