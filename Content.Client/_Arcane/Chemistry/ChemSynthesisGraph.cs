using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// A local, top-to-bottom dependency graph with numbered synthesis stages.
/// </summary>
public sealed class ChemSynthesisGraph : BoxContainer
{
    /// <summary>A synthesis step and the IDs of the steps it consumes.</summary>
    public sealed record Node(string Id, string Label, Color Color, Texture? Icon, IReadOnlyList<string> PrerequisiteIds, int Number = 0);

    private readonly GraphCanvas _canvas;
    private readonly Button _zoomIn = new() { Text = "+", MinWidth = 28 };
    private readonly Button _zoomOut = new() { Text = "−", MinWidth = 28 };
    private readonly Button _reset = new() { Text = "◎", MinWidth = 34 };

    public event Action<string>? NodeSelected;

    public string? SelectedId
    {
        get => _canvas.SelectedId;
        set => _canvas.SelectedId = value;
    }

    public string? ZoomInText { set => _zoomIn.ToolTip = value; }
    public string? ZoomOutText { set => _zoomOut.ToolTip = value; }
    public string? ResetViewText { set => _reset.ToolTip = value; }
    public string? FoldText { set => _canvas.SetFoldText(value, _canvas.UnfoldText); }
    public string? UnfoldText { set => _canvas.SetFoldText(_canvas.FoldText, value); }

    public ChemSynthesisGraph()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        _canvas = new GraphCanvas(id => NodeSelected?.Invoke(id))
        {
            HorizontalExpand = true,
            VerticalExpand = true
        };

        var toolbar = new BoxContainer { HorizontalAlignment = HAlignment.Right, SeparationOverride = 2 };
        toolbar.AddChild(_zoomOut);
        toolbar.AddChild(_reset);
        toolbar.AddChild(_zoomIn);
        AddChild(toolbar);
        AddChild(_canvas);

        _zoomOut.OnPressed += _ => _canvas.ZoomAtCenter(1f / 1.2f);
        _zoomIn.OnPressed += _ => _canvas.ZoomAtCenter(1.2f);
        _reset.OnPressed += _ => _canvas.ResetView();
    }

    public void SetGraph(IReadOnlyList<Node> nodes, string? selectedId = null)
    {
        _canvas.SetGraph(nodes, selectedId);
    }

    private sealed class GraphCanvas : LayoutContainer
    {
        private const float CardWidth = 156;
        private const float CardHeight = 38;
        private const float ColumnGap = 18;
        private const float RowGap = 43;
        private const float TopInset = 22;
        private const float MinZoom = 0.52f;
        private const float MaxZoom = 1.55f;

        private static readonly Color CanvasColor = Color.FromHex("#17191E");
        private static readonly Color GridColor = Color.FromHex("#252526");
        private static readonly Color BorderColor = Color.FromHex("#54402B");
        private static readonly Color Amber = Color.FromHex("#EDAE61");
        private static readonly Color EdgeColor = Color.FromHex("#AD7E4B");
        private static readonly Color EdgeShadow = Color.FromHex("#33281F");
        private static readonly Color CardNormal = Color.FromHex("#2E2821");
        private static readonly Color CardHovered = Color.FromHex("#443323");
        private static readonly Color CardSelected = Color.FromHex("#503924");
        private static readonly Color BadgeColor = Color.FromHex("#E8B675");

        private readonly Action<string> _select;
        private readonly List<Card> _cards = new();
        private readonly Dictionary<string, Card> _byId = new(StringComparer.Ordinal);
        private readonly List<Card> _roots = new();
        private readonly HashSet<string> _folded = new(StringComparer.Ordinal);
        private readonly HashSet<Card> _visible = new();
        private readonly Queue<Card> _traversal = new();
        private readonly SortedDictionary<int, List<Card>> _stages = new();
        private readonly List<(Card Before, Card After)> _edges = new();
        private readonly Vector2[] _grid = new Vector2[512];

        private Vector2 _pan;
        private float _zoom = 1f;
        private bool _dragging;
        private bool _fitView = true;
        private string? _selectedId;

        public string? FoldText { get; private set; }
        public string? UnfoldText { get; private set; }

        public string? SelectedId
        {
            get => _selectedId;
            set
            {
                if (_selectedId == value)
                    return;

                if (_selectedId != null && _byId.TryGetValue(_selectedId, out var previous))
                    previous.Button.SetSelected(false);
                _selectedId = value;
                if (value != null && _byId.TryGetValue(value, out var current))
                    current.Button.SetSelected(true);
            }
        }

        public GraphCanvas(Action<string> select)
        {
            _select = select;
            InheritChildMeasure = false;
            RectClipContent = true;
            MouseFilter = MouseFilterMode.Stop;
            MinHeight = 155;
        }

        public void SetFoldText(string? fold, string? unfold)
        {
            FoldText = fold;
            UnfoldText = unfold;
            foreach (var card in _cards)
                UpdateFoldButton(card);
        }

        public void SetGraph(IReadOnlyList<Node> nodes, string? selectedId)
        {
            _dragging = false;
            _cards.Clear();
            _byId.Clear();
            _roots.Clear();
            _visible.Clear();
            _traversal.Clear();
            _edges.Clear();
            Children.Clear();

            foreach (var node in nodes)
            {
                if (_byId.ContainsKey(node.Id))
                    continue;

                var card = new Card(node, SelectCard, ToggleFold);
                _cards.Add(card);
                _byId.Add(node.Id, card);
                AddChild(card.Button);
                AddChild(card.Fold);
            }

            _folded.RemoveWhere(id => !_byId.ContainsKey(id));
            foreach (var card in _cards)
            {
                foreach (var id in card.Node.PrerequisiteIds)
                {
                    if (!_byId.TryGetValue(id, out var before) || before == card || card.Prerequisites.Contains(before))
                        continue;

                    card.Prerequisites.Add(before);
                    before.Consumers.Add(card);
                }

                card.Remaining = card.Prerequisites.Count;
                if (card.Remaining == 0)
                    _traversal.Enqueue(card);
            }

            foreach (var card in _cards)
            {
                if (card.Consumers.Count == 0)
                    _roots.Add(card);
            }

            // Kahn's algorithm computes the longest prerequisite path without recursing over the graph.
            while (_traversal.TryDequeue(out var card))
            {
                foreach (var consumer in card.Consumers)
                {
                    consumer.Stage = Math.Max(consumer.Stage, card.Stage + 1);
                    if (--consumer.Remaining == 0)
                        _traversal.Enqueue(consumer);
                }
            }

            _selectedId = null;
            SelectedId = selectedId;
            _fitView = true;
            _zoom = 1f;
            _pan = Vector2.Zero;
            RefreshGraph();
        }

        public void ZoomAtCenter(float multiplier)
        {
            ZoomAt(Size * 0.5f, multiplier);
        }

        public void ResetView()
        {
            _fitView = true;
            _pan = Vector2.Zero;
            PlaceCards();
        }

        protected override void Resized()
        {
            base.Resized();
            PlaceCards();
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            base.KeyBindDown(args);
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            _dragging = true;
            UserInterfaceManager.ControlFocused = this;
            args.Handle();
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            base.KeyBindUp(args);
            if (!_dragging || args.Function != EngineKeyFunctions.UIClick)
                return;

            _dragging = false;
            args.Handle();
        }

        protected override void ControlFocusExited()
        {
            base.ControlFocusExited();
            _dragging = false;
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            base.MouseMove(args);
            if (!_dragging)
                return;

            _fitView = false;
            _pan += args.Relative;
            PlaceCards();
        }

        protected override void MouseWheel(GUIMouseWheelEventArgs args)
        {
            base.MouseWheel(args);
            if (args.Delta.Y == 0)
                return;

            ZoomAt(args.RelativePosition, args.Delta.Y > 0 ? 1.13f : 1f / 1.13f);
            args.Handle();
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), CanvasColor);
            DrawGrid(handle);

            foreach (var (before, after) in _edges)
            {
                var a = (before.Position + new Vector2(CardWidth * 0.5f, CardHeight) * _zoom) * UIScale;
                var b = (after.Position + new Vector2(CardWidth * 0.5f, 0) * _zoom) * UIScale;
                var middle = (a.Y + b.Y) * 0.5f;
                var color = after.Node.Id == _selectedId ? Amber : EdgeColor;
                DrawEdge(handle, a + Vector2.One, b + Vector2.One, middle + 1, EdgeShadow);
                DrawEdge(handle, a, b, middle, color);
                handle.DrawLine(b - new Vector2(3, 5) * UIScale, b, color);
                handle.DrawLine(b + new Vector2(3, -5) * UIScale, b, color);
            }

            handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), BorderColor, false);
        }

        private void DrawGrid(DrawingHandleScreen handle)
        {
            var step = MathF.Max(18, 30f * _zoom * UIScale);
            var horizontalOffset = (_pan.X * UIScale % step + step) % step;
            var verticalOffset = (_pan.Y * UIScale % step + step) % step;
            var count = 0;

            for (var x = horizontalOffset; x < PixelWidth && count < _grid.Length; x += step)
            {
                _grid[count++] = new Vector2(x, 0);
                _grid[count++] = new Vector2(x, PixelHeight);
            }
            for (var y = verticalOffset; y < PixelHeight && count < _grid.Length; y += step)
            {
                _grid[count++] = new Vector2(0, y);
                _grid[count++] = new Vector2(PixelWidth, y);
            }

            if (count > 0)
                handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _grid.AsSpan(0, count), GridColor);
        }

        private static void DrawEdge(DrawingHandleScreen handle, Vector2 a, Vector2 b, float middle, Color color)
        {
            var p = new Vector2(a.X, middle);
            var q = new Vector2(b.X, middle);
            handle.DrawLine(a, p, color);
            if (p.X != q.X)
                handle.DrawLine(p, q, color);
            handle.DrawLine(q, b, color);
        }

        private void SelectCard(Card card)
        {
            SelectedId = card.Node.Id;
            _select(card.Node.Id);
        }

        private void ToggleFold(Card card)
        {
            if (!_folded.Add(card.Node.Id))
                _folded.Remove(card.Node.Id);

            RefreshGraph();
        }

        private void UpdateFoldButton(Card card)
        {
            var folded = _folded.Contains(card.Node.Id);
            card.Fold.Text = folded ? "+" : "−";
            card.Fold.ToolTip = folded ? UnfoldText : FoldText;
        }

        private void RefreshGraph()
        {
            _visible.Clear();
            _stages.Clear();
            _edges.Clear();

            if (_roots.Count == 0)
            {
                // Be defensive if handed a cyclic graph instead of a resolved synthesis plan.
                foreach (var card in _cards)
                    _visible.Add(card);
            }
            else
            {
                foreach (var root in _roots)
                    _traversal.Enqueue(root);

                while (_traversal.TryDequeue(out var card))
                {
                    if (!_visible.Add(card) || _folded.Contains(card.Node.Id))
                        continue;

                    foreach (var before in card.Prerequisites)
                        _traversal.Enqueue(before);
                }
            }

            foreach (var card in _cards)
            {
                var visible = _visible.Contains(card);
                card.Button.Visible = visible;
                card.Fold.Visible = visible && card.Prerequisites.Count > 0;
                UpdateFoldButton(card);
                if (!visible)
                    continue;

                if (!_stages.TryGetValue(card.Stage, out var stage))
                {
                    stage = new List<Card>();
                    _stages.Add(card.Stage, stage);
                }
                stage.Add(card);

                if (_folded.Contains(card.Node.Id))
                    continue;

                foreach (var before in card.Prerequisites)
                {
                    if (_visible.Contains(before))
                        _edges.Add((before, card));
                }
            }

            var row = 0;
            foreach (var stage in _stages.Values)
            {
                for (var i = 0; i < stage.Count; i++)
                {
                    var x = (i - (stage.Count - 1) * 0.5f) * (CardWidth + ColumnGap);
                    stage[i].Offset = new Vector2(x - CardWidth * 0.5f, row * (CardHeight + RowGap));
                }
                row++;
            }

            PlaceCards();
        }

        private void ZoomAt(Vector2 position, float multiplier)
        {
            _fitView = false;
            var old = _zoom;
            var next = Math.Clamp(old * multiplier, MinZoom, MaxZoom);
            if (next == old)
                return;

            var origin = new Vector2(Width * 0.5f, TopInset);
            _pan = position - origin - (position - origin - _pan) * (next / old);
            _zoom = next;
            PlaceCards();
        }

        private void PlaceCards()
        {
            if (_fitView && Width > 0 && Height > 0)
            {
                var columns = 1;
                foreach (var row in _stages.Values)
                    columns = Math.Max(columns, row.Count);
                var naturalWidth = columns * (CardWidth + ColumnGap);
                var naturalHeight = Math.Max(1, _stages.Count) * (CardHeight + RowGap) - RowGap;
                _zoom = Math.Clamp(MathF.Min((Width - 12) / naturalWidth, (Height - TopInset - 12) / naturalHeight), MinZoom, 1f);
            }

            var origin = new Vector2(Width * 0.5f, TopInset) + _pan;
            foreach (var card in _cards)
            {
                if (!card.Button.Visible)
                    continue;

                card.Position = origin + card.Offset * _zoom;
                var size = new Vector2(CardWidth, CardHeight) * _zoom;
                SetBounds(card.Button, card.Position, size);
                card.Button.SetCompact(_zoom < 0.8f);
                if (!card.Fold.Visible)
                    continue;

                var foldSize = new Vector2(20, 20) * MathF.Max(0.85f, _zoom);
                SetBounds(card.Fold, card.Position + new Vector2(size.X - foldSize.X * 0.5f, -foldSize.Y * 0.45f), foldSize);
            }
        }

        private static void SetBounds(Control control, Vector2 position, Vector2 size)
        {
            SetMarginLeft(control, position.X);
            SetMarginTop(control, position.Y);
            SetMarginRight(control, position.X + size.X);
            SetMarginBottom(control, position.Y + size.Y);
        }

        private sealed class Card
        {
            public readonly Node Node;
            public readonly NodeButton Button;
            public readonly Button Fold = new();
            public readonly List<Card> Prerequisites = new();
            public readonly List<Card> Consumers = new();
            public int Remaining;
            public int Stage;
            public Vector2 Offset;
            public Vector2 Position;

            public Card(Node node, Action<Card> select, Action<Card> fold)
            {
                Node = node;
                Button = new NodeButton(node) { ToolTip = node.Label };
                Button.OnPressed += _ => select(this);
                Fold.StyleClasses.Add("ButtonSquare");
                Fold.OnPressed += _ => fold(this);
            }
        }

        private sealed class NodeButton : ContainerButton
        {
            private readonly StyleBoxFlat _style;
            private readonly TextureRect? _icon;
            private bool _selected;

            public NodeButton(Node node)
            {
                _style = new StyleBoxFlat
                {
                    BackgroundColor = CardNormal,
                    BorderColor = BorderColor,
                    BorderThickness = new Thickness(1)
                };
                StyleBoxOverride = _style;

                var row = new BoxContainer
                {
                    VerticalAlignment = VAlignment.Center,
                    Margin = new Thickness(6, 0),
                    SeparationOverride = 5
                };
                if (node.Number > 0)
                {
                    row.AddChild(new Label
                    {
                        Text = node.Number.ToString(),
                        FontColorOverride = BadgeColor,
                        VerticalAlignment = VAlignment.Center,
                    });
                }
                if (node.Icon != null)
                {
                    _icon = new TextureRect
                    {
                        Texture = node.Icon,
                        ModulateSelfOverride = Color.InterpolateBetween(Color.White, node.Color.WithAlpha(1), 0.48f),
                        SetSize = new Vector2(18, 18),
                        Stretch = TextureRect.StretchMode.KeepAspectCentered,
                        VerticalAlignment = VAlignment.Center
                    };
                    row.AddChild(_icon);
                }
                row.AddChild(new Label
                {
                    Text = node.Label,
                    FontColorOverride = Color.FromHex("#F7EBDA"),
                    ClipText = true,
                    HorizontalExpand = true,
                    VerticalAlignment = VAlignment.Center
                });
                AddChild(row);
            }

            public void SetCompact(bool compact)
            {
                if (_icon != null)
                    _icon.Visible = !compact;
            }

            public void SetSelected(bool selected)
            {
                _selected = selected;
                UpdateStyle();
            }

            protected override void DrawModeChanged()
            {
                base.DrawModeChanged();
                UpdateStyle();
            }

            private void UpdateStyle()
            {
                if (_style == null)
                    return;
                _style.BorderColor = _selected ? Amber : BorderColor;
                _style.BackgroundColor = DrawMode switch
                {
                    DrawModeEnum.Pressed => CardSelected,
                    DrawModeEnum.Hover => CardHovered,
                    _ => _selected ? CardSelected : CardNormal
                };
            }
        }
    }
}
