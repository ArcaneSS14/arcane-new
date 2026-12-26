using Content.Client.Message;
using Robust.Shared.Input;

namespace Content.Arcane.Client.Chemistry;

/// <summary>
/// A left-to-right synthesis roadmap using the R&D console’s icon tiles and side-entry connections.
/// </summary>
public sealed class NanoChemSynthesisGraph : BoxContainer
{
    /// <summary>
    /// A synthesis step and the IDs of the steps it consumes.
    /// </summary>
    public sealed record Node(string Id, string Label, Color Color, Texture BeakerGlass, IReadOnlyList<string> PrerequisiteIds, int Number = 0, bool Product = false);

    private readonly GraphCanvas _canvas;
    private readonly Button _zoomIn = new() { Text = "+", MinWidth = 28 };
    private readonly Button _zoomOut = new() { Text = "−", MinWidth = 28 };
    private readonly NanoChemIcons.IconButton _fit;

    public event Action<string>? NodeSelected;

    public string? SelectedId
    {
        get => _canvas.SelectedId;
        set => _canvas.SelectedId = value;
    }

    public string? ZoomInText { set => _zoomIn.ToolTip = value; }
    public string? ZoomOutText { set => _zoomOut.ToolTip = value; }

    public string? FitText
    {
        set
        {
            _fit.ToolTip = value;
            _fit.LabelText = value;
        }
    }

    public string? DiagramTitle { set => _diagramTitle.Text = value; }
    private readonly Label _diagramTitle = new() { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
    public string? FoldText { set => _canvas.SetFoldText(value, _canvas.UnfoldText); }
    public string? UnfoldText { set => _canvas.SetFoldText(_canvas.FoldText, value); }

    public NanoChemSynthesisGraph(string fitText)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        _canvas = new GraphCanvas(id => NodeSelected?.Invoke(id))
        {
            HorizontalExpand = true,
            VerticalExpand = true
        };

        _fit = new NanoChemIcons.IconButton("fit_screen", fitText, label: fitText);
        var toolbar = new BoxContainer { SeparationOverride = 4 };
        _diagramTitle.FontColorOverride = Color.FromHex("#DCB68E");
        _diagramTitle.Margin = new Thickness(5, 0);
        toolbar.AddChild(_diagramTitle);
        toolbar.AddChild(_zoomOut);
        toolbar.AddChild(_fit);
        toolbar.AddChild(_zoomIn);
        AddChild(toolbar);
        AddChild(_canvas);

        _zoomOut.OnPressed += _ => _canvas.ZoomAtCenter(1f / 1.2f);
        _zoomIn.OnPressed += _ => _canvas.ZoomAtCenter(1.2f);
        _fit.OnPressed += _ => _canvas.FitView();
    }

    public void SetGraph(IReadOnlyList<Node> nodes, string? selectedId = null, string? routeKey = null)
    {
        _canvas.SetGraph(nodes, selectedId, routeKey);
    }

    public void GoToNode(string id) => _canvas.GoToNode(id);

    private sealed class GraphCanvas : Control
    {
        private const float CardWidth = 134;
        private const float CardHeight = 115;
        private const float ColumnGap = 49;
        private const float RowGap = 32;
        private const float Inset = 16;
        private const float MinZoom = 0.25f;
        private const float OverviewZoom = 0.68f;
        private const float FoldControlZoom = 0.48f;
        private const float MaxZoom = 1.55f;

        private static readonly Color CanvasColor = Color.FromHex("#17171D");
        private static readonly Color BorderColor = Color.FromHex("#54402B");
        private static readonly Color Amber = Color.FromHex("#EDAE61");
        private static readonly Color EdgeColor = Color.FromHex("#9E958C");
        private static readonly Color EdgeShadow = Color.FromHex("#29282D");
        private static readonly Color CardNormal = Color.FromHex("#27252B");
        private static readonly Color CardHovered = Color.FromHex("#403530");
        private static readonly Color CardSelected = Color.FromHex("#483425");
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
        private Vector2 _roadmapSize;

        private Vector2 _pan;
        private float _zoom = 1f;
        private bool _dragging;
        private bool _fitView = true;
        private string? _selectedId;
        private string? _routeKey;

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

        public void SetGraph(IReadOnlyList<Node> nodes, string? selectedId, string? routeKey)
        {
            var routeChanged = _routeKey != routeKey || routeKey == null;
            if (routeChanged)
            {
                _folded.Clear();
                _fitView = true;
                _zoom = 1f;
                _pan = Vector2.Zero;
            }
            _routeKey = routeKey;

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
            RefreshGraph();
        }

        public void ZoomAtCenter(float multiplier)
        {
            ZoomAt(Size * 0.5f, multiplier);
        }

        public void FitView()
        {
            _fitView = true;
            _pan = Vector2.Zero;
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
            foreach (var (before, after) in _edges)
            {
                var a = (before.Position + new Vector2(CardWidth, CardHeight * 0.5f) * _zoom) * UIScale;
                var b = (after.Position + new Vector2(0, CardHeight * 0.5f) * _zoom) * UIScale;
                var corridor = (a.X + b.X) / 2f;
                var color = before.Node.Id == _selectedId || after.Node.Id == _selectedId ? Amber : EdgeColor;
                DrawEdge(handle, a + Vector2.One, b + Vector2.One, corridor + 1, EdgeShadow);
                DrawEdge(handle, a, b, corridor, color);
            }

            handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), BorderColor, false);
        }

        // Match the research console: connect the sides of each tile via an orthogonal corridor.
        private static void DrawEdge(DrawingHandleScreen handle, Vector2 a, Vector2 b, float middle, Color color)
        {
            var p = new Vector2(middle, a.Y);
            var q = new Vector2(middle, b.Y);
            handle.DrawLine(a, p, color);
            if (p.Y != q.Y)
                handle.DrawLine(p, q, color);
            handle.DrawLine(q, b, color);
        }

        public void GoToNode(string id)
        {
            if (!_byId.TryGetValue(id, out var card))
                return;
            if (!_visible.Contains(card))
            {
                // A details link should be able to reach a folded prerequisite.
                _folded.Clear();
                RefreshGraph();
            }
            var current = Origin(Size, _zoom) + _pan + card.Offset * _zoom;
            var desired = Vector2.Clamp(current, new Vector2(Inset),
                Vector2.Max(new Vector2(Inset), Size - new Vector2(CardWidth, CardHeight) * _zoom - new Vector2(Inset)));
            if (desired != current)
            {
                _fitView = false;
                _pan += desired - current;
                PlaceCards();
            }

            SelectCard(card);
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

            // Keep the toggled card at the same screen position and leave zoom unchanged.
            _fitView = false;
            var position = card.Position;
            RefreshGraph();
            _pan = position - Origin(Size, _zoom) - card.Offset * _zoom;
            if (_selectedId != null && _byId.TryGetValue(_selectedId, out var selected) && !_visible.Contains(selected))
                SelectCard(card);
        }

        private void UpdateFoldButton(Card card)
        {
            var folded = _folded.Contains(card.Node.Id);
            card.Fold.SetIcon(folded ? "expand_more" : "expand_less");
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

            var column = 0;
            var maxRows = 1;
            foreach (var stage in _stages.Values)
                maxRows = Math.Max(maxRows, stage.Count);
            _roadmapSize = new Vector2(
                Math.Max(1, _stages.Count) * (CardWidth + ColumnGap) - ColumnGap,
                maxRows * (CardHeight + RowGap) - RowGap);
            foreach (var stage in _stages.Values)
            {
                for (var i = 0; i < stage.Count; i++)
                {
                    var y = (i + (maxRows - stage.Count) * 0.5f) * (CardHeight + RowGap);
                    stage[i].Offset = new Vector2(column * (CardWidth + ColumnGap), y);
                }
                column++;
            }

            PlaceCards();
        }

        private void ZoomAt(Vector2 position, float multiplier)
        {
            var old = _zoom;
            // A fit or resize can leave the current scale below the nominal manual floor.
            var min = MathF.Min(old, MathF.Min(MinZoom, GetFitZoom(Size)));
            var next = Math.Clamp(old * multiplier, min, MaxZoom);
            if (next == old)
                return;

            _fitView = false;
            var origin = Origin(Size, old);
            _pan = position - Origin(Size, next) - (position - origin - _pan) * (next / old);
            _zoom = next;
            PlaceCards();
        }

        private float GetFitZoom(Vector2 viewSize)
        {
            if (_visible.Count == 0 || viewSize.X <= 0 || viewSize.Y <= 0)
                return 1f;

            // Reserve a margin on both axes, even when the viewport is very narrow.
            var available = (viewSize - 2f * ViewPadding(viewSize)) / _roadmapSize;
            return MathF.Min(1f, MathF.Min(available.X, available.Y));
        }

        private static Vector2 ViewPadding(Vector2 size) => Vector2.Min(new Vector2(Inset), size * 0.25f);

        private Vector2 Origin(Vector2 size, float zoom)
        {
            var leftover = size - _roadmapSize * zoom;
            return Vector2.Max(ViewPadding(size), leftover * 0.5f);
        }

        private void PlaceCards() => InvalidateArrange();

        protected override Vector2 MeasureOverride(Vector2 availableSize) => Vector2.Zero;

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            if (_fitView)
                _zoom = GetFitZoom(finalSize);

            var origin = Origin(finalSize, _zoom) + _pan;
            foreach (var card in _cards)
            {
                card.Fold.Visible = card.Button.Visible && card.Prerequisites.Count > 0 && _zoom >= FoldControlZoom;
                if (!card.Button.Visible)
                    continue;

                card.Position = origin + card.Offset * _zoom;
                var size = new Vector2(CardWidth, CardHeight) * _zoom;
                card.Button.SetZoom(_zoom);
                card.Button.Measure(size);
                card.Button.Arrange(UIBox2.FromDimensions(card.Position, size));
                if (!card.Fold.Visible)
                    continue;

                var foldScale = MathF.Min(1f, _zoom / OverviewZoom);
                var foldSize = new Vector2(23, 21) * foldScale;
                if (card.FoldScale != foldScale)
                {
                    card.FoldScale = foldScale;
                    card.Fold.SetIconSize(15 * foldScale);
                }
                var foldInset = 5 * foldScale;
                var foldPosition = card.Position + new Vector2(size.X - foldSize.X - foldInset, foldInset);
                card.Fold.Measure(foldSize);
                card.Fold.Arrange(UIBox2.FromDimensions(foldPosition, foldSize));
            }
            return finalSize;
        }

        private sealed class Card
        {
            public readonly Node Node;
            public readonly NodeButton Button;
            public readonly NanoChemIcons.IconButton Fold = new("expand_less", size: 15);
            public readonly List<Card> Prerequisites = new();
            public readonly List<Card> Consumers = new();
            public float FoldScale = 1f;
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
            private readonly BoxContainer _contents;
            private readonly NanoChemBeakerPreview _icon;
            private readonly RichTextLabel _title;
            private readonly Label? _badge;
            private readonly bool _product;
            private bool _selected;

            public NodeButton(Node node)
            {
                _product = node.Product;
                _style = new StyleBoxFlat
                {
                    BackgroundColor = CardNormal,
                    BorderColor = BorderColor,
                    BorderThickness = new Thickness(2),
                };
                StyleBoxOverride = _style;

                _contents = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    Margin = new Thickness(7, 17, 7, 6),
                    SeparationOverride = 2,
                };
                _icon = new NanoChemBeakerPreview(node.BeakerGlass, node.Color)
                {
                    SetSize = new Vector2(46),
                    HorizontalAlignment = HAlignment.Center,
                };
                _contents.AddChild(_icon);
                // Keep readable names in detail view; overview names remain available on hover.
                _title = new RichTextLabel { HorizontalAlignment = HAlignment.Center };
                _title.StyleClasses.Add("LabelSubText");
                var message = new FormattedMessage();
                message.AddText(node.Label);
                _title.SetMessage(message);
                _contents.AddChild(_title);
                AddChild(_contents);

                if (node.Number > 0)
                {
                    _badge = new Label
                    {
                        Text = node.Number.ToString(),
                        FontColorOverride = BadgeColor,
                        Margin = new Thickness(8, 3, 0, 0),
                        HorizontalAlignment = HAlignment.Left,
                        VerticalAlignment = VAlignment.Top,
                    };
                    AddChild(_badge);
                }
                UpdateStyle();
            }

            private float? _displayedZoom;

            public void SetZoom(float zoom)
            {
                if (_displayedZoom == zoom)
                    return;

                _displayedZoom = zoom;
                var overview = zoom < OverviewZoom;
                _icon.SetSize = new Vector2((overview ? 58 : 46) * zoom);
                _title.Visible = !overview;
                _contents.VerticalAlignment = overview ? VAlignment.Center : VAlignment.Stretch;
                _contents.Margin = overview ? new Thickness(0) : new Thickness(7, 17, 7, 6);
                if (_badge != null)
                {
                    _badge.Visible = zoom >= 0.35f;
                    _badge.Margin = overview ? new Thickness(4, 1, 0, 0) : new Thickness(8, 3, 0, 0);
                }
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
                _style.BorderColor = _selected ? Amber : _product ? BadgeColor : BorderColor;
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
