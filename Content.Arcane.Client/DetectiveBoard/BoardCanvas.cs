using Content.Arcane.Shared.DetectiveBoard;
using Robust.Client.Input;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.DetectiveBoard;

internal sealed class BoardCanvas : Container
{
    private const float MinZoom = 0.35f;
    private const float MaxZoom = 1.8f;
    private const float ThreadHitRadius = 6f;
    private static readonly Color Outside = Color.FromHex("#332820");
    private static readonly Color Cork = Color.FromHex("#6f482e");
    private static readonly Color Rim = Color.FromHex("#ab7653");
    private static readonly Color Thread = Color.FromHex("#ee4e46");
    private static readonly Color ActivePin = Color.FromHex("#e48b34");
    private static readonly Color Paper = Color.FromHex("#f0deb2");
    private static readonly Color Ink = Color.FromHex("#2e201c");
    private static readonly Color SelectedPaper = Color.FromHex("#ffe9a3");

    private readonly IConfigurationManager _configuration = IoCManager.Resolve<IConfigurationManager>();
    private readonly IInputManager _input = IoCManager.Resolve<IInputManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly Dictionary<int, Card> _cards = new();
    private DetectiveLink[] _links = [];
    private Vector2 _offset;
    private float _zoom = 1f;
    private bool _fitView;
    private BoundKeyFunction? _panButton;
    private (int Card, bool Right)? _threadSource;
    private (int Card, Vector2 Pixel, TimeSpan Time)? _lastBodyClick;
    private bool _editingEnabled = true;

    public event Action<int>? Selected;
    public event Action<int, bool>? PinClicked;
    public event Action? ThreadCancelled;
    public event Action<int, Vector2>? ContextRequested;
    public event Action<DetectiveLink, Vector2>? ThreadContextRequested;
    public event Action<int, Vector2>? NameRequested;
    public event Action<int>? OpenRequested;
    public event Action<int, Vector2i>? Moved;
    public event Action<int, Vector2i, Vector2i>? CardResized;

    public bool EditingEnabled
    {
        get => _editingEnabled;
        set
        {
            if (_editingEnabled == value)
                return;

            _editingEnabled = value;
            foreach (var card in _cards.Values)
                card.CancelGesture();

            if (!value && _threadSource != null)
                CancelThread();
        }
    }

    public BoardCanvas()
    {
        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void SetCards(DetectiveCardEntry[] entries, DetectiveLink[] links,
        Dictionary<int, OwnedTexture> previews, int? selected, int? pin, bool updateGeometry = false)
    {
        foreach (var (id, card) in _cards)
        {
            if (Array.Exists(entries, entry => entry.Id == id))
                continue;

            RemoveChild(card);
            _cards.Remove(id);
        }

        _links = links;
        foreach (var entry in entries)
        {
            var id = entry.Id;
            if (!_cards.TryGetValue(id, out var card))
            {
                card = new Card(this, id, entry.Position, entry.Size);
                card.GeometryChanged += InvalidateArrange;
                card.Moved += position => Moved?.Invoke(id, position);
                card.CardResized += (position, size) => CardResized?.Invoke(id, position, size);
                AddChild(card);
                _cards.Add(id, card);
            }

            if (updateGeometry)
                card.UpdateGeometry(entry.Position, entry.Size);

            previews.TryGetValue(id, out var preview);
            card.UpdateContent(entry, preview, id == selected || id == pin);
        }

        InvalidateArrange();
        if (_threadSource is { } source && !_cards.ContainsKey(source.Card))
            CancelThread();
        if (_lastBodyClick is { } last && !_cards.ContainsKey(last.Card))
            _lastBodyClick = null;
    }

    public void SetThreadSource(int? card, bool right)
        => _threadSource = EditingEnabled && card is { } id && _cards.ContainsKey(id) ? (id, right) : null;

    private void OnPinClicked(int card, bool right)
    {
        _lastBodyClick = null;
        PinClicked?.Invoke(card, right);
    }

    private void CancelThread()
    {
        _lastBodyClick = null;
        _threadSource = null;
        ThreadCancelled?.Invoke();
    }

    private void OnCardContext(int card, Vector2 position)
    {
        _lastBodyClick = null;
        if (_threadSource != null)
            CancelThread();
        else
            ContextRequested?.Invoke(card, position);
    }

    private void OnNameRequested(int card, Vector2 position)
    {
        _lastBodyClick = null;
        NameRequested?.Invoke(card, position);
    }

    private void OnBodyClicked(int card, Vector2 pixel)
    {
        var now = _timing.RealTime;
        var range = (float) _configuration.GetCVar(CVars.DoubleClickRange);
        if (_lastBodyClick is { } previous && card == previous.Card &&
            now - previous.Time <= TimeSpan.FromMilliseconds(_configuration.GetCVar(CVars.DoubleClickDelay)) &&
            Vector2.DistanceSquared(previous.Pixel, pixel) < range * range)
        {
            _lastBodyClick = null;
            OpenRequested?.Invoke(card);
            return;
        }

        _lastBodyClick = (card, pixel, now);
        Selected?.Invoke(card);
    }

    public void RefreshLocalization()
    {
        foreach (var card in _cards.Values)
            card.RefreshLocalization();

        InvalidateArrange();
    }

    public void ClearCards()
    {
        _threadSource = null;
        _lastBodyClick = null;
        RemoveAllChildren();
        _cards.Clear();
        _links = [];
    }

    public void FitView()
    {
        if (_panButton != null || UserInterfaceManager.ControlFocused is Card { IsDragging: true })
            return;

        _fitView = true;
        InvalidateArrange();
    }

    public void ZoomAtCenter(float multiplier) => ZoomAt(Size * 0.5f, multiplier);

    private void ZoomAt(Vector2 point, float multiplier)
    {
        if (_panButton != null || UserInterfaceManager.ControlFocused is Card { IsDragging: true })
            return;

        var next = Math.Clamp(_zoom * multiplier, MathF.Min(MinZoom, GetFitZoom(Size)), MaxZoom);
        if (next == _zoom)
            return;

        _fitView = false;
        _offset = point - (point - _offset) * (next / _zoom);
        _zoom = next;
        UpdateOffset(Size);
        InvalidateArrange();
    }

    private static float GetFitZoom(Vector2 viewSize)
    {
        if (viewSize.X <= 0 || viewSize.Y <= 0)
            return 1f;

        var available = (viewSize - 2f * Vector2.Min(new Vector2(8), viewSize * 0.25f))
            / (Vector2) DetectiveBoardRules.CanvasSize;
        return MathF.Min(1.15f, MathF.Min(available.X, available.Y));
    }

    private void UpdateOffset(Vector2 viewSize)
    {
        var spare = viewSize - (Vector2) DetectiveBoardRules.CanvasSize * _zoom;
        _offset.X = spare.X >= 0 ? spare.X / 2f : Math.Clamp(_offset.X, spare.X, 0);
        _offset.Y = spare.Y >= 0 ? spare.Y / 2f : Math.Clamp(_offset.Y, spare.Y, 0);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize) => Vector2.Zero;

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (_fitView)
            _zoom = GetFitZoom(finalSize);

        UpdateOffset(finalSize);
        foreach (var card in _cards.Values)
        {
            var cardSize = (Vector2) card.CardSize * _zoom;
            card.UpdateZoom(_zoom);
            card.Measure(cardSize);
            card.Arrange(UIBox2.FromDimensions(_offset + (Vector2) card.CardPosition * _zoom, cardSize));
        }

        return finalSize;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (_threadSource != null &&
            (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.UIRightClick))
        {
            if (args.Function == EngineKeyFunctions.UIRightClick)
                CancelThread();

            args.Handle();
            return;
        }

        if (_panButton != null || UserInterfaceManager.ControlFocused is Card { IsDragging: true } ||
            (args.Function != EngineKeyFunctions.UIClick && args.Function != EngineKeyFunctions.UIRightClick))
            return;

        _lastBodyClick = null;
        if (EditingEnabled && args.Function == EngineKeyFunctions.UIRightClick &&
            FindThread(args.RelativePosition) is { } link)
        {
            ThreadContextRequested?.Invoke(link, GlobalPosition + args.RelativePosition);
            args.Handle();
            return;
        }

        _panButton = args.Function;
        UserInterfaceManager.ControlFocused = this;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        if (_panButton != args.Function)
            return;

        _panButton = null;
        args.Handle();
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        _panButton = null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        if (_panButton == null)
            return;

        _fitView = false;
        _offset += args.Relative;
        UpdateOffset(Size);
        InvalidateArrange();
        args.Handle();
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        if (args.Delta.Y == 0)
            return;

        ZoomAt(args.RelativePosition, args.Delta.Y > 0 ? 1.13f : 1f / 1.13f);
        args.Handle();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, Outside);
        var board = UIBox2.FromDimensions(_offset * UIScale, (Vector2) DetectiveBoardRules.CanvasSize * (_zoom * UIScale));
        handle.DrawRect(board, Cork);
        handle.DrawRect(board, Rim, false);
        foreach (var link in _links)
        {
            if (!_cards.TryGetValue(link.First, out var one) || !_cards.TryGetValue(link.Second, out var two))
                continue;

            DrawThread(handle, PinPosition(one, link.FirstRight) * UIScale, PinPosition(two, link.SecondRight) * UIScale);
        }

        if (_threadSource is not { } source || !_cards.TryGetValue(source.Card, out var card))
            return;

        var mouse = UserInterfaceManager.MousePositionScaled;
        if (Root?.Window?.Id != mouse.Window)
            return;

        var end = Vector2.Clamp(mouse.Position - GlobalPosition, Vector2.Zero, Size) * UIScale;
        DrawThread(handle, PinPosition(card, source.Right) * UIScale, end);
    }

    private Vector2 PinPosition(Card card, bool right)
        => _offset + ((Vector2) card.CardPosition + card.PinOffset(right)) * _zoom;

    private DetectiveLink? FindThread(Vector2 point)
    {
        var bestDistance = ThreadHitRadius * ThreadHitRadius;
        DetectiveLink? nearest = null;
        foreach (var link in _links)
        {
            if (!_cards.TryGetValue(link.First, out var first) || !_cards.TryGetValue(link.Second, out var second))
                continue;

            var start = PinPosition(first, link.FirstRight);
            var segment = PinPosition(second, link.SecondRight) - start;
            var lengthSquared = segment.LengthSquared();
            var offset = lengthSquared > 0f
                ? Math.Clamp(Vector2.Dot(point - start, segment) / lengthSquared, 0f, 1f)
                : 0f;
            var distance = Vector2.DistanceSquared(point, start + segment * offset);
            if (distance > bestDistance || nearest != null && distance == bestDistance)
                continue;

            nearest = link;
            bestDistance = distance;
        }

        return nearest;
    }

    private static void DrawThread(DrawingHandleScreen handle, Vector2 from, Vector2 to)
    {
        handle.DrawLine(from, to, Thread);
        handle.DrawLine(from + Vector2.UnitY, to + Vector2.UnitY, Thread);
    }

    private sealed class Card : PanelContainer
    {
        private const float ResizeBorder = 7f;

        private readonly BoardCanvas _board;
        private readonly int _id;
        private Vector2? _pointer;
        private Vector2i _origin;
        private Vector2i _originSize;
        private Vector2i _resizeEdge;
        private Vector2i _serverPosition;
        private Vector2i _serverSize;
        private DetectiveCardEntry? _entry;
        private OwnedTexture? _preview;
        private readonly StyleBoxFlat _background = new();
        private readonly Label _titleLabel = new()
        {
            FontColorOverride = Ink,
            MouseFilter = MouseFilterMode.Ignore,
            ClipText = true,
        };
        private float _zoom = 1f;
        private bool _moved;
        public bool IsDragging => _pointer != null;
        public Vector2i CardPosition { get; private set; }
        public Vector2i CardSize { get; private set; }
        private float PinRadius => MathF.Max(3f, 4f * _zoom);
        private float PinInset => MathF.Max(Math.Clamp(CardSize.X * 0.06f, 8f, 12f), (PinRadius + 1f) / _zoom);

        public Vector2 PinOffset(bool right)
            => new(right ? CardSize.X - PinInset : PinInset, CardSize.Y * 0.5f);

        private readonly BoxContainer _column = new()
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Margin = new Thickness(12, 4, 5, 5),
            MouseFilter = MouseFilterMode.Ignore,
        };
        public event Action? GeometryChanged;
        public event Action<Vector2i>? Moved;
        public event Action<Vector2i, Vector2i>? CardResized;

        public Card(BoardCanvas board, int id, Vector2i point, Vector2i size)
        {
            _board = board;
            _id = id;
            CardSize = _serverSize = DetectiveBoardRules.ClampSize(size);
            CardPosition = _serverPosition = DetectiveBoardRules.Clamp(point, CardSize);
            // A card handles both clicks; allow the wheel to reach the board.
            MouseFilter = MouseFilterMode.Pass;
            RectClipContent = true;
            PanelOverride = _background;
            _column.AddChild(_titleLabel);
            AddChild(_column);
        }

        public void UpdateGeometry(Vector2i point, Vector2i size)
        {
            _serverSize = DetectiveBoardRules.ClampSize(size);
            _serverPosition = DetectiveBoardRules.Clamp(point, _serverSize);
            if (!IsDragging)
                SetGeometry(_serverPosition, _serverSize);
        }

        private void SetGeometry(Vector2i point, Vector2i size)
        {
            if (CardPosition == point && CardSize == size)
                return;

            CardPosition = point;
            if (CardSize != size)
            {
                CardSize = size;
                UpdateContentScale();
            }

            GeometryChanged?.Invoke();
        }

        public void UpdateContent(DetectiveCardEntry entry, OwnedTexture? preview, bool selected)
        {
            _background.BackgroundColor = selected ? SelectedPaper : Paper;
            if (_entry is { } current && current.CustomTitle == entry.CustomTitle &&
                current.Kind == entry.Kind && ReferenceEquals(preview, _preview))
                return;

            _entry = entry;
            _preview = preview;
            RefreshLocalization();
            if (_column.ChildCount > 1)
                _column.RemoveChild(1);

            if (preview != null)
            {
                _column.AddChild(new TextureRect
                {
                    Texture = preview,
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    MouseFilter = MouseFilterMode.Ignore,
                });
            }

            UpdateContentScale();
        }

        public void RefreshLocalization()
        {
            if (_entry is not { } entry)
                return;

            if (!string.IsNullOrEmpty(entry.CustomTitle))
            {
                _titleLabel.Text = entry.CustomTitle;
                return;
            }

            _titleLabel.Text = Loc.GetString(entry.Kind switch
            {
                DetectiveEvidenceKind.Photo => "detective-evidence-photo",
                DetectiveEvidenceKind.Forensics => "detective-evidence-report",
                DetectiveEvidenceKind.Tape => "detective-evidence-tape",
                DetectiveEvidenceKind.Paper => "detective-evidence-paper",
                DetectiveEvidenceKind.Fingerprint => "detective-evidence-fingerprint",
                DetectiveEvidenceKind.Drawing => "detective-evidence-drawing",
                _ => "detective-evidence-note",
            });
        }

        public void UpdateZoom(float zoom)
        {
            if (_zoom == zoom)
                return;

            _zoom = zoom;
            UpdateContentScale();
        }

        private void UpdateContentScale()
        {
            var padding = (PinInset + PinRadius / _zoom + 2f) * _zoom;
            _column.Margin = new Thickness(padding, 4 * _zoom, padding, 5 * _zoom);
            _column.Visible = _zoom >= 0.48f;
            _column.SeparationOverride = Math.Max(1, (int) MathF.Round(4 * _zoom));
            var contentWidth = MathF.Max(0f, CardSize.X * _zoom - 2f * padding);
            var previewHeight = (CardSize.Y - 38f) * _zoom;
            foreach (var control in _column.Children)
            {
                if (control is TextureRect preview)
                    preview.SetSize = new Vector2(MathF.Min(contentWidth, previewHeight));
            }
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            DrawPin(handle, right: false);
            DrawPin(handle, right: true);
            if (!_board.EditingEnabled)
                return;

            var extent = Size * UIScale;
            var inset = 2f * UIScale;
            var grip = Vector2.Min(new Vector2(ResizeBorder * UIScale), extent * 0.25f);
            DrawResizeCorner(handle, new Vector2(inset, inset), grip);
            DrawResizeCorner(handle, new Vector2(extent.X - inset, inset), new Vector2(-grip.X, grip.Y));
            DrawResizeCorner(handle, new Vector2(inset, extent.Y - inset), new Vector2(grip.X, -grip.Y));
            DrawResizeCorner(handle, extent - new Vector2(inset, inset), -grip);
        }

        private void DrawPin(DrawingHandleScreen handle, bool right)
        {
            var center = PinOffset(right) * (_zoom * UIScale);
            var radius = new Vector2(PinRadius * UIScale);
            var active = _board._threadSource is { } source && source.Card == _id && source.Right == right;
            var pinColor = active ? ActivePin : Thread;
            handle.DrawRect(UIBox2.FromDimensions(center - radius, radius * 2f), pinColor);
            handle.DrawRect(UIBox2.FromDimensions(center - radius, radius * 2f), Ink, false);
        }

        private bool TryGetPin(Vector2 point, out bool right)
        {
            var range = PinRadius + 2f;
            right = point.X >= Size.X * 0.5f;
            return Vector2.DistanceSquared(PinOffset(right) * _zoom, point) <= range * range;
        }

        private static void DrawResizeCorner(DrawingHandleScreen handle, Vector2 corner, Vector2 grip)
        {
            handle.DrawLine(corner, corner + new Vector2(grip.X, 0), Rim);
            handle.DrawLine(corner, corner + new Vector2(0, grip.Y), Rim);
        }

        private Vector2i GetResizeEdge(Vector2 point)
        {
            var margin = Vector2.Min(new Vector2(ResizeBorder), Size * 0.25f);
            return new Vector2i(
                point.X < margin.X ? -1 : point.X >= Size.X - margin.X ? 1 : 0,
                point.Y < margin.Y ? -1 : point.Y >= Size.Y - margin.Y ? 1 : 0);
        }

        private static CursorShape ResizeCursor(Vector2i edge) => (edge.X, edge.Y) switch
        {
            (-1, -1) or (1, 1) => CursorShape.NWSEResize,
            (-1, 1) or (1, -1) => CursorShape.NESWResize,
            (0, 0) => CursorShape.Arrow,
            (_, 0) => CursorShape.HResize,
            _ => CursorShape.VResize,
        };

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            if (args.Function == EngineKeyFunctions.UIRightClick)
            {
                if (!IsDragging)
                    _board.OnCardContext(_id, GlobalPosition + args.RelativePosition);
                args.Handle();
                return;
            }

            if (IsDragging)
                return;

            // The default Shift+LMB binding is TextCursorSelect and can replace UIClick.
            // Also support UIClick if the player configured the binding to allow both combinations.
            if ((args.Function == EngineKeyFunctions.TextCursorSelect || args.Function == EngineKeyFunctions.UIClick) &&
                _board._input.IsKeyDown(Keyboard.Key.Shift))
            {
                if (_board._threadSource == null)
                    _board.OnNameRequested(_id, GlobalPosition + args.RelativePosition);
                args.Handle();
                return;
            }

            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            if (_board.EditingEnabled && TryGetPin(args.RelativePosition, out var right))
            {
                _board.OnPinClicked(_id, right);
                args.Handle();
                return;
            }

            // While pulling a thread, a click not on a pin is not a drag or evidence selection.
            if (_board._threadSource != null)
            {
                args.Handle();
                return;
            }

            _origin = CardPosition;
            _originSize = CardSize;
            _resizeEdge = _board.EditingEnabled ? GetResizeEdge(args.RelativePosition) : Vector2i.Zero;
            _pointer = GlobalPosition + args.RelativePosition;
            _moved = false;
            DefaultCursorShape = !_board.EditingEnabled
                ? CursorShape.Arrow
                : _resizeEdge == Vector2i.Zero ? CursorShape.Move : ResizeCursor(_resizeEdge);
            UserInterfaceManager.ControlFocused = this;
            args.Handle();
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            if (_pointer is not { } pointer)
            {
                DefaultCursorShape = !_board.EditingEnabled
                    ? CursorShape.Arrow
                    : TryGetPin(args.RelativePosition, out _)
                    ? CursorShape.Hand
                    : _board._threadSource != null
                        ? CursorShape.Arrow
                        : ResizeCursor(GetResizeEdge(args.RelativePosition));
                return;
            }

            var delta = args.GlobalPosition - pointer;
            if (!_moved && delta.LengthSquared() < 9)
                return;

            _moved = true;
            _board._lastBodyClick = null;
            if (!_board.EditingEnabled)
            {
                args.Handle();
                return;
            }

            delta /= _zoom;
            var movement = new Vector2i((int) MathF.Round(delta.X), (int) MathF.Round(delta.Y));
            if (_resizeEdge == Vector2i.Zero)
                SetGeometry(DetectiveBoardRules.Clamp(_origin + movement, _originSize), _originSize);
            else
                Resize(movement);

            args.Handle();
        }

        private void Resize(Vector2i delta)
        {
            // Keep the side opposite the dragged edge fixed, including when a board boundary clamps the size.
            var originEnd = _origin + _originSize;
            var maxWidth = _resizeEdge.X < 0 ? originEnd.X : DetectiveBoardRules.CanvasSize.X - _origin.X;
            var maxHeight = _resizeEdge.Y < 0 ? originEnd.Y : DetectiveBoardRules.CanvasSize.Y - _origin.Y;
            var size = DetectiveBoardRules.ClampSize(new Vector2i(
                Math.Min(_originSize.X + _resizeEdge.X * delta.X, maxWidth),
                Math.Min(_originSize.Y + _resizeEdge.Y * delta.Y, maxHeight)));
            var point = new Vector2i(
                _resizeEdge.X < 0 ? originEnd.X - size.X : _origin.X,
                _resizeEdge.Y < 0 ? originEnd.Y - size.Y : _origin.Y);
            SetGeometry(DetectiveBoardRules.Clamp(point, size), size);
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick || !IsDragging)
                return;

            var destination = CardPosition;
            var size = CardSize;
            var resizing = _resizeEdge != Vector2i.Zero;
            _pointer = null;
            // A rejected change may not receive a snapshot. Only the server can commit a rectangle.
            SetGeometry(_serverPosition, _serverSize);
            DefaultCursorShape = CursorShape.Arrow;
            if (_board.EditingEnabled && resizing && (_origin != destination || _originSize != size))
                CardResized?.Invoke(destination, size);
            else if (_board.EditingEnabled && !resizing && _origin != destination)
                Moved?.Invoke(destination);
            else if (!resizing && !_moved)
                _board.OnBodyClicked(_id, args.PointerLocation.Position);
            else
                _board._lastBodyClick = null;
            args.Handle();
        }

        protected override void ControlFocusExited()
        {
            base.ControlFocusExited();
            CancelGesture();
        }

        public void CancelGesture()
        {
            if (!IsDragging)
                return;

            _pointer = null;
            _board._lastBodyClick = null;
            SetGeometry(_serverPosition, _serverSize);
            DefaultCursorShape = CursorShape.Arrow;
        }

        protected override void MouseExited()
        {
            base.MouseExited();
            if (!IsDragging)
                DefaultCursorShape = CursorShape.Arrow;
        }
    }
}
