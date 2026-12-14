using Content.Arcane.Client.Paint;
using Content.Arcane.Shared.Paint;
using Content.Arcane.Shared.Whiteboard;
using Content.Shared.Hands.EntitySystems;
using JetBrains.Annotations;
using Robust.Client.Player;
using Robust.Client.Timing;

namespace Content.Arcane.Client.Whiteboard;

[UsedImplicitly]
public sealed partial class WhiteboardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private static readonly TimeSpan SendInterval = TimeSpan.FromMilliseconds(55);
    private const int FlushPathLength = PaintBrush.MaxStrokeLength / 2;

    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IClientGameTiming _timing = default!;

    private SharedHandsSystem _hands = default!;
    private PaintSurfaceSystem _paint = default!;
    private WhiteboardWindow? _window;
    private EntityUid? _marker;
    private readonly List<Vector2i> _points = new(WhiteboardRules.MaxPoints);
    private bool _drawing;
    private Color _strokeColor;
    private bool _erasing;
    private int _length;
    private TimeSpan _lastSent;

    protected override void Open()
    {
        base.Open();
        _hands = EntMan.System<SharedHandsSystem>();
        _paint = EntMan.System<PaintSurfaceSystem>();
        var window = this.CreateWindow<WhiteboardWindow>();
        _window = window;
        if (EntMan.TryGetComponent<PaintSurfaceComponent>(Owner, out var surface))
            window.SetImageSize(surface.Size);
        window.FrameUpdated += Refresh;
        window.Canvas.StrokeStarted += StartStroke;
        window.Canvas.StrokeMoved += ContinueStroke;
        window.Canvas.StrokeEnded += EndStroke;
        Refresh();
    }

    private EntityUid? ActiveMarker()
    {
        if (_player.LocalEntity is not { } user || _hands.GetActiveItem(user) is not { } held ||
            !EntMan.HasComponent<WhiteboardMarkerComponent>(held))
            return null;

        return held;
    }

    private void Refresh()
    {
        if (_window is not { } window)
            return;

        window.Canvas.Texture = _paint.GetTexture(Owner);

        var marker = ActiveMarker();
        if (marker != _marker)
        {
            _drawing = false;
            _points.Clear();
            _length = 0;
            _marker = marker;
            window.Canvas.EndStroke();
            window.SetEditable(marker != null);
        }

        if (_drawing && _points.Count > 1 && _timing.RealTime - _lastSent >= SendInterval)
            Flush(true);
    }

    private void StartStroke(Vector2i first)
    {
        if (_window is not { } window || _marker == null || ActiveMarker() != _marker)
            return;

        if (window.Sampling)
        {
            if (EntMan.TryGetComponent<PaintSurfaceComponent>(Owner, out var surface) && surface.Image is { } image &&
                first.X >= 0 && first.X < image.Width && first.Y >= 0 && first.Y < image.Height)
                window.SampleInk(image.GetPixel(first.Y * image.Width + first.X));

            return;
        }

        _drawing = true;
        _length = 0;
        _points.Clear();
        _strokeColor = window.Picker.Color.WithAlpha(1f);
        _erasing = window.Erasing;
        _lastSent = _timing.RealTime;
        _points.Add(first);
        Flush(true);
    }

    private void ContinueStroke(Vector2i point)
    {
        if (!_drawing || _points.Count == 0)
            return;

        // The canvas supplies bounded margin points. Keep them so the rasterizer clips the
        // actual segment instead of projecting out-of-bounds movement onto an in-bounds edge.
        var last = _points[^1];
        if (last == point)
            return;

        var length = Math.Max(Math.Abs(point.X - last.X), Math.Abs(point.Y - last.Y));
        if (_points.Count >= WhiteboardRules.MaxPoints || _length + length > FlushPathLength)
            Flush(true);

        if (!_drawing)
            return;

        _points.Add(point);
        _length += length;
    }

    private void EndStroke()
    {
        if (!_drawing)
            return;

        if (_points.Count > 1)
            Flush(false);

        _drawing = false;
        _points.Clear();
        _length = 0;
    }

    private void Flush(bool continueStroke)
    {
        if (_points.Count == 0 || _marker == null || ActiveMarker() != _marker)
        {
            _drawing = false;
            _points.Clear();
            _length = 0;
            return;
        }

        SendMessage(new WhiteboardStrokeMessage(_strokeColor, _points.ToArray(), _erasing));
        var last = _points[^1];
        _points.Clear();
        _length = 0;
        _lastSent = _timing.RealTime;
        // The last point bridges batches so fast pointer movement does not break the line.
        if (continueStroke)
            _points.Add(last);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _window is { } window)
        {
            window.FrameUpdated -= Refresh;
            window.Canvas.StrokeStarted -= StartStroke;
            window.Canvas.StrokeMoved -= ContinueStroke;
            window.Canvas.StrokeEnded -= EndStroke;
            window.Canvas.Texture = null;
            _window = null;
        }
        base.Dispose(disposing);
    }
}
