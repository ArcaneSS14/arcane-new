using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics;
using Robust.Shared.Input;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Arcane.UserInterface.Controls.ColorPicker;

/// <summary>A bounded, keyboard-accessible HSV plane or hue strip.</summary>
public sealed class HsvPickerSurface : Control
{
    private const int Samples = 64;
    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private OwnedTexture? _texture;
    private Rgba32[]? _pixels;
    private float _renderedHue = -1f;
    private bool _dragging;

    private bool _isHueStrip;

    public bool IsHueStrip
    {
        get => _isHueStrip;
        set
        {
            if (_isHueStrip == value)
                return;

            _isHueStrip = value;
            ReleaseTexture();
            _pixels = null;
        }
    }

    public Vector3 Hsv { get; set; }
    public event Action<Vector2>? Sampled;

    public HsvPickerSurface()
    {
        MouseFilter = MouseFilterMode.Stop;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _clyde.OnWindowFocused += WindowFocused;
    }

    protected override void ExitedTree()
    {
        _clyde.OnWindowFocused -= WindowFocused;
        _dragging = false;
        ReleaseTexture();
        base.ExitedTree();
    }

    private void ReleaseTexture()
    {
        _texture?.Dispose();
        _texture = null;
        _renderedHue = -1f;
    }

    private void WindowFocused(WindowFocusedEventArgs args)
    {
        if (!args.Focused && args.Window == Root?.Window)
            _dragging = false;
    }

    protected override void ControlFocusExited()
    {
        _dragging = false;
        base.ControlFocusExited();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            _dragging = true;
            SampleAt(args.RelativePixelPosition);
            args.Handle();
            return;
        }

        if (HasKeyboardFocus())
        {
            var step = args.Function == EngineKeyFunctions.TextCursorLeft ? new Vector2(-0.02f, 0)
                : args.Function == EngineKeyFunctions.TextCursorRight ? new Vector2(0.02f, 0)
                : args.Function == EngineKeyFunctions.TextCursorUp ? new Vector2(0, -0.02f)
                : args.Function == EngineKeyFunctions.TextCursorDown ? new Vector2(0, 0.02f)
                : Vector2.Zero;
            if (step != Vector2.Zero)
            {
                var point = IsHueStrip ? new Vector2(Hsv.X, 0) : new Vector2(Hsv.Y, 1f - Hsv.Z);
                if (IsHueStrip)
                    step = new Vector2(step.X + step.Y, 0);
                Sampled?.Invoke(Vector2.Clamp(point + step, Vector2.Zero, Vector2.One));
                args.Handle();
                return;
            }
        }

        base.KeyBindDown(args);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIClick)
            _dragging = false;

        base.KeyBindUp(args);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_dragging)
            SampleAt(args.RelativePixelPosition);
    }

    private void SampleAt(Vector2 position)
    {
        if (PixelSize.X < 2 || PixelSize.Y < 2)
            return;

        Sampled?.Invoke(Vector2.Clamp(position / new Vector2(PixelSize.X - 1, PixelSize.Y - 1),
            Vector2.Zero, Vector2.One));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var size = new Vector2(PixelSize.X, PixelSize.Y);
        if (size.X < 2 || size.Y < 2)
            return;

        // Only a hue change affects the square; moving its cursor does not regenerate the texture.
        if (_texture is null || (!IsHueStrip && MathF.Abs(_renderedHue - Hsv.X) > 0.0001f))
            UpdateTexture();
        var area = UIBox2.FromDimensions(Vector2.Zero, size);
        handle.DrawTextureRect(_texture!, area);
        handle.DrawRect(area, Color.FromHex("#63728C"), false);

        var radius = MathF.Max(4f, 5f * UIScale);
        var margin = Vector2.Min(new Vector2(radius + 2f), size / 2f);
        var sample = IsHueStrip ? new Vector2(Hsv.X, 0.5f) : new Vector2(Hsv.Y, 1f - Hsv.Z);
        var center = Vector2.Clamp(sample * size, margin, size - margin);
        handle.DrawCircle(center, radius + 1f, Color.Black, false);
        handle.DrawCircle(center, radius, Color.White, false);
    }

    private void UpdateTexture()
    {
        var size = new Vector2i(Samples, IsHueStrip ? 1 : Samples);
        var pixels = _pixels ??= new Rgba32[size.X * size.Y];
        for (var y = 0; y < size.Y; y++)
        {
            var t = (float) y / (Samples - 1);
            for (var x = 0; x < size.X; x++)
            {
                var color = Color.FromHsv(IsHueStrip
                    ? new Vector4((float) x / (Samples - 1), 1f, 1f, 1f)
                    : new Vector4(Hsv.X, (float) x / (Samples - 1), 1f - t, 1f));
                pixels[y * size.X + x] = new Rgba32(color.RByte, color.GByte, color.BByte, 255);
            }
        }

        _texture ??= _clyde.CreateBlankTexture<Rgba32>(size, nameof(HsvPickerSurface),
            new TextureLoadParameters { Srgb = true, SampleParameters = new TextureSampleParameters { Filter = true } });
        _texture.SetSubImage<Rgba32>(Vector2i.Zero, size, pixels);
        _renderedHue = Hsv.X;
    }
}
