using Content.Arcane.Shared.DetectiveBoard;
using Robust.Shared.Input;

namespace Content.Arcane.Client.DetectiveBoard;

internal sealed class BoardCanvas : Container
{
    private const float MinZoom = 0.35f;
    private const float MaxZoom = 1.8f;
    private static readonly Color Outside = Color.FromHex("#332820");
    private static readonly Color Cork = Color.FromHex("#6f482e");
    private static readonly Color Rim = Color.FromHex("#ab7653");
    private static readonly Color Thread = Color.FromHex("#ee4e46");
    private static readonly Color Paper = Color.FromHex("#f0deb2");
    private static readonly Color Ink = Color.FromHex("#2e201c");
    private static readonly Color SelectedPaper = Color.FromHex("#ffe9a3");

    private readonly Dictionary<int, Card> _cards = new();
    private DetectiveLink[] _links = [];
    private Vector2 _offset;
    private float _zoom = 1f;
    private bool _fitView;
    private BoundKeyFunction? _panButton;

    public event Action<int>? Selected;
    public event Action<int, Vector2i>? Moved;

    public BoardCanvas()
    {
        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void SetCards(DetectiveCardEntry[] entries, DetectiveLink[] links,
        Dictionary<int, OwnedTexture> previews, int? selected, int? pin, bool updatePositions = false)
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
                card = new Card(entry.Position);
                card.Clicked += () => Selected?.Invoke(id);
                card.Dragged += InvalidateArrange;
                card.Moved += position => Moved?.Invoke(id, position);
                AddChild(card);
                _cards.Add(id, card);
            }

            if (updatePositions)
                card.UpdatePosition(entry.Position);

            previews.TryGetValue(id, out var preview);
            card.UpdateContent(entry, preview, id == selected || id == pin);
        }

        InvalidateArrange();
    }

    public void ClearCards()
    {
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
        var cardSize = (Vector2) DetectiveBoardRules.CardSize * _zoom;
        foreach (var card in _cards.Values)
        {
            card.UpdateZoom(_zoom);
            card.Measure(cardSize);
            card.Arrange(UIBox2.FromDimensions(_offset + (Vector2) card.CardPosition * _zoom, cardSize));
        }

        return finalSize;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (_panButton != null ||
            (args.Function != EngineKeyFunctions.UIClick && args.Function != EngineKeyFunctions.UIRightClick))
            return;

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

            var pin = new Vector2(9, 9);
            var from = (_offset + ((Vector2) one.CardPosition + pin) * _zoom) * UIScale;
            var to = (_offset + ((Vector2) two.CardPosition + pin) * _zoom) * UIScale;
            handle.DrawLine(from, to, Thread);
            handle.DrawLine(from + Vector2.UnitY, to + Vector2.UnitY, Thread);
        }
    }

    private static string Clip(string value, int length) => value.Length > length ? value[..length] + "…" : value;

    private sealed class Card : PanelContainer
    {
        private Vector2? _pointer;
        private Vector2i _origin;
        private Vector2i _serverPosition;
        private DetectiveCardEntry? _entry;
        private OwnedTexture? _preview;
        private readonly StyleBoxFlat _background = new();
        private float _zoom = 1f;
        private bool _moved;
        public bool IsDragging => _pointer != null;
        public Vector2i CardPosition { get; private set; }

        private readonly BoxContainer _column = new()
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Margin = new Thickness(12, 4, 5, 5),
            MouseFilter = MouseFilterMode.Ignore,
        };
        public event Action? Clicked;
        public event Action? Dragged;
        public event Action<Vector2i>? Moved;

        public Card(Vector2i point)
        {
            CardPosition = _serverPosition = point;
            // A card owns left-click; pass right-click and wheel through to the board.
            MouseFilter = MouseFilterMode.Pass;
            RectClipContent = true;
            PanelOverride = _background;
            AddChild(_column);
        }

        public void UpdatePosition(Vector2i point)
        {
            _serverPosition = point;
            if (!IsDragging)
                CardPosition = point;
        }

        public void UpdateContent(DetectiveCardEntry entry, OwnedTexture? preview, bool selected)
        {
            _background.BackgroundColor = selected ? SelectedPaper : Paper;
            if (_entry is { } current && current.Title == entry.Title && current.Kind == entry.Kind &&
                current.Preview == entry.Preview && ReferenceEquals(preview, _preview))
                return;

            _entry = entry;
            _preview = preview;
            ToolTip = entry.Title;
            // Only refresh the card's contents: the card itself owns pointer focus.
            _column.RemoveAllChildren();
            _column.AddChild(new Label
            {
                Text = Clip(entry.Title, 23),
                FontColorOverride = Ink,
                MouseFilter = MouseFilterMode.Ignore,
                ClipText = true,
            });
            _column.AddChild(new Label
            {
                Text = Loc.GetString(entry.Kind switch
                {
                    DetectiveEvidenceKind.Photo => "detective-evidence-photo",
                    DetectiveEvidenceKind.Forensics => "detective-evidence-report",
                    DetectiveEvidenceKind.Tape => "detective-evidence-tape",
                    DetectiveEvidenceKind.Paper => "detective-evidence-paper",
                    DetectiveEvidenceKind.Fingerprint => "detective-evidence-fingerprint",
                    DetectiveEvidenceKind.Drawing => "detective-evidence-drawing",
                    _ => "detective-evidence-note",
                }),
                FontColorOverride = Ink,
                MouseFilter = MouseFilterMode.Ignore,
                ClipText = true,
            });
            if (preview != null)
            {
                _column.AddChild(new TextureRect
                {
                    Texture = preview,
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    MouseFilter = MouseFilterMode.Ignore,
                });
            }
            else if (!string.IsNullOrEmpty(entry.Preview))
            {
                var previewLabel = new RichTextLabel
                {
                    MaxWidth = 126,
                    RectClipContent = true,
                    MouseFilter = MouseFilterMode.Ignore,
                };
                var msg = new FormattedMessage();
                msg.AddText(entry.Preview);
                previewLabel.SetMessage(msg, tagsAllowed: Array.Empty<Type>(), defaultColor: Ink);
                _column.AddChild(previewLabel);
            }

            UpdateContentScale();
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
            _column.Margin = new Thickness(12 * _zoom, 4 * _zoom, 5 * _zoom, 5 * _zoom);
            _column.Visible = _zoom >= 0.48f;
            _column.Children[1].Visible = _zoom >= 0.68f;
            _column.SeparationOverride = Math.Max(1, (int) MathF.Round(4 * _zoom));
            foreach (var control in _column.Children)
            {
                if (control is TextureRect preview)
                    preview.SetSize = new Vector2(42 * _zoom);
                if (control is RichTextLabel text)
                    text.MaxHeight = 41 * _zoom;
            }
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var scale = _zoom * UIScale;
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(5, 5) * scale, new Vector2(8, 8) * scale), Thread);
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            _origin = CardPosition;
            _pointer = GlobalPosition + args.RelativePosition;
            _moved = false;
            UserInterfaceManager.ControlFocused = this;
            args.Handle();
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            if (_pointer is not { } pointer)
                return;

            var delta = args.GlobalPosition - pointer;
            if (!_moved && delta.LengthSquared() < 9)
                return;

            _moved = true;
            delta /= _zoom;
            var next = DetectiveBoardRules.Clamp(_origin + new Vector2i((int) MathF.Round(delta.X), (int) MathF.Round(delta.Y)));
            if (next != CardPosition)
            {
                CardPosition = next;
                Dragged?.Invoke();
            }
            args.Handle();
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick || _pointer == null)
                return;

            _pointer = null;
            if (_origin != CardPosition)
                Moved?.Invoke(CardPosition);
            else
            {
                RestoreServerPosition();
                if (!_moved)
                    Clicked?.Invoke();
            }
            args.Handle();
        }

        protected override void ControlFocusExited()
        {
            base.ControlFocusExited();
            if (_pointer == null)
                return;

            _pointer = null;
            RestoreServerPosition();
        }

        private void RestoreServerPosition()
        {
            if (CardPosition == _serverPosition)
                return;

            CardPosition = _serverPosition;
            Dragged?.Invoke();
        }
    }
}
