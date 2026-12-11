using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Input;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Arcane.Humanoid.HairPaint;

/// <summary>
/// A centered, pixel-aligned drawing surface. Only the draft can modify colors or enforce its mask.
/// </summary>
internal sealed class HairPaintCanvas : Control
{
    private static readonly Color GridColor = Color.FromHex("#8097b633");
    private static readonly Color CursorColor = Color.FromHex("#c9e6ff");
    private readonly HairPaintDraft _draft;
    private readonly Rgba32[] _buffer;
    private OwnedTexture? _texture;
    private bool _dirty = true;
    private bool _drawing;
    private Vector2i? _hover;

    public RsiDirection Direction { get; set; }
    public int Zoom { get; set; } = 100;
    public bool Grid { get; set; } = true;
    public bool Character { get; set; }
    public float TileScale => MathF.Max(1f, MathF.Floor(MathF.Min(PixelSize.X, PixelSize.Y)
        / Math.Max(40, Math.Max(_draft.Source.Size.X, _draft.Source.Size.Y)) * Zoom / 100f));

    public event Action<Vector2i>? StrokeStarted;
    public event Action<Vector2i>? StrokeMoved;
    public event Action? StrokeEnded;

    public HairPaintCanvas(HairPaintDraft draft)
    {
        _draft = draft;
        _buffer = new Rgba32[draft.Source.Size.X * draft.Source.Size.Y];
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    public void RefreshTexture() => _dirty = true;

    public void FinishStroke()
    {
        if (!_drawing)
            return;
        _drawing = false;
        StrokeEnded?.Invoke();
    }

    protected override void ExitedTree()
    {
        FinishStroke();
        _texture?.Dispose();
        _texture = null;
        _dirty = true;
        base.ExitedTree();
    }

    private Vector2 Origin()
    {
        var size = new Vector2(_draft.Source.Size.X, _draft.Source.Size.Y) * TileScale;
        return new Vector2(MathF.Floor((PixelSize.X - size.X) / 2f), MathF.Floor((PixelSize.Y - size.Y) / 2f));
    }

    private Vector2i Cell(Vector2 pos)
    {
        var offset = (pos - Origin()) / TileScale;
        return new Vector2i((int) MathF.Floor(offset.X), (int) MathF.Floor(offset.Y));
    }

    private bool Inside(Vector2i point) => point.X >= 0 && point.Y >= 0
        && point.X < _draft.Source.Size.X && point.Y < _draft.Source.Size.Y;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var scale = TileScale;
        var origin = Origin();
        var dims = _draft.Source.Size;
        var size = new Vector2(dims.X, dims.Y) * scale;

        if (!Character)
        {
            if (_dirty)
                SyncTexture();
            if (_texture is { } texture)
                handle.DrawTextureRect(texture, UIBox2.FromDimensions(origin, size));
        }

        if (Grid && scale >= 4)
        {
            for (var x = 0; x <= dims.X; x++)
            {
                var start = origin + new Vector2(x * scale, 0);
                handle.DrawLine(start, start + new Vector2(0, size.Y), GridColor);
            }
            for (var y = 0; y <= dims.Y; y++)
            {
                var start = origin + new Vector2(0, y * scale);
                handle.DrawLine(start, start + new Vector2(size.X, 0), GridColor);
            }
        }

        if (_hover is { } cell && _draft.IsEditable(Direction, cell.X, cell.Y))
            handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(cell.X, cell.Y) * scale, new Vector2(scale)), CursorColor, false);
    }

    private void SyncTexture()
    {
        var dims = _draft.Source.Size;
        for (var y = 0; y < dims.Y; y++)
        for (var x = 0; x < dims.X; x++)
        {
            var color = _draft.Pixel(Direction, x, y);
            _buffer[y * dims.X + x] = new Rgba32(color.RByte, color.GByte, color.BByte, color.AByte);
        }

        if (_texture is null)
        {
            using var image = SixLabors.ImageSharp.Image.LoadPixelData<Rgba32>(_buffer, dims.X, dims.Y);
            _texture = IoCManager.Resolve<IClyde>().LoadTextureFromImage(image, "Hair paint preview");
        }
        else
            _texture.SetSubImage<Rgba32>(Vector2i.Zero, dims, _buffer);
        _dirty = false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        var cell = Cell(args.RelativePixelPosition);
        if (!Inside(cell))
            return;

        _drawing = true;
        StrokeStarted?.Invoke(cell);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            FinishStroke();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var cell = Cell(args.RelativePixelPosition);
        _hover = Inside(cell) ? cell : null;
        if (_drawing)
        {
            cell = new Vector2i(Math.Clamp(cell.X, 0, _draft.Source.Size.X - 1),
                Math.Clamp(cell.Y, 0, _draft.Source.Size.Y - 1));
            StrokeMoved?.Invoke(cell);
        }
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = null;
        FinishStroke();
    }
}
