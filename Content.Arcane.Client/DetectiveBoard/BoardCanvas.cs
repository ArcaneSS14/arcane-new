using Content.Arcane.Shared.DetectiveBoard;
using Robust.Shared.Input;

namespace Content.Arcane.Client.DetectiveBoard;

internal sealed class BoardCanvas : LayoutContainer
{
    private static readonly Color Cork = Color.FromHex("#6f482e");
    private static readonly Color Rim = Color.FromHex("#ab7653");
    private static readonly Color Thread = Color.FromHex("#ee4e46");
    private static readonly Color Paper = Color.FromHex("#f0deb2");
    private static readonly Color Ink = Color.FromHex("#2e201c");
    private static readonly Color SelectedPaper = Color.FromHex("#ffe9a3");

    private readonly Dictionary<int, Card> _cards = new();
    private DetectiveLink[] _links = [];

    public event Action<int>? Selected;
    public event Action<int, Vector2i>? Moved;

    public BoardCanvas()
    {
        SetSize = DetectiveBoardRules.CanvasSize;
        MinSize = DetectiveBoardRules.CanvasSize;
        RectClipContent = true;
    }

    public void SetCards(DetectiveCardEntry[] entries, DetectiveLink[] links,
        Dictionary<int, OwnedTexture> previews, int? selected, int? pin)
    {
        RemoveAllChildren();
        _cards.Clear();
        _links = links;
        foreach (var entry in entries)
        {
            var card = new Card(entry.Position, entry.Id == selected || entry.Id == pin);
            var title = new Label
            {
                Text = Clip(entry.Title, 23),
                FontColorOverride = Ink,
                MouseFilter = MouseFilterMode.Ignore,
            };
            var detail = new Label
            {
                Text = Loc.GetString(entry.Kind switch
                {
                    DetectiveEvidenceKind.Photo => "detective-evidence-photo",
                    DetectiveEvidenceKind.Forensics => "detective-evidence-report",
                    DetectiveEvidenceKind.Tape => "detective-evidence-tape",
                    DetectiveEvidenceKind.Paper => "detective-evidence-paper",
                    _ => "detective-evidence-note",
                }),
                FontColorOverride = Ink,
                MouseFilter = MouseFilterMode.Ignore,
            };
            card.Column.AddChild(title);
            card.Column.AddChild(detail);
            if (previews.TryGetValue(entry.Id, out var preview))
            {
                card.Column.AddChild(new TextureRect
                {
                    Texture = preview,
                    MinSize = new Vector2(42, 42),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    MouseFilter = MouseFilterMode.Ignore,
                });
            }
            else if (!string.IsNullOrEmpty(entry.Preview))
            {
                var previewLabel = new RichTextLabel
                {
                    MaxWidth = 126,
                    MaxHeight = 41,
                    RectClipContent = true,
                    MouseFilter = MouseFilterMode.Ignore,
                };
                var msg = new FormattedMessage();
                msg.AddText(entry.Preview);
                previewLabel.SetMessage(msg, tagsAllowed: Array.Empty<Type>(), defaultColor: Ink);
                card.Column.AddChild(previewLabel);
            }

            var id = entry.Id;
            card.Clicked += () => Selected?.Invoke(id);
            card.Moved += position => Moved?.Invoke(id, position);
            AddChild(card);
            SetPosition(card, entry.Position);
            _cards.Add(id, card);
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, Cork);
        handle.DrawRect(PixelSizeBox, Rim, false);
        foreach (var link in _links)
        {
            if (!_cards.TryGetValue(link.First, out var one) || !_cards.TryGetValue(link.Second, out var two))
                continue;

            var pin = new Vector2(9, 9);
            var from = ((Vector2) one.CardPosition + pin) * UIScale;
            var to = ((Vector2) two.CardPosition + pin) * UIScale;
            handle.DrawLine(from, to, Thread);
            handle.DrawLine(from + Vector2.UnitY, to + Vector2.UnitY, Thread);
        }
    }

    private static string Clip(string value, int length) => value.Length > length ? value[..length] + "…" : value;

    private sealed class Card : PanelContainer
    {
        private Vector2? _pointer;
        private Vector2i _origin;
        public Vector2i CardPosition { get; private set; }

        public readonly BoxContainer Column = new()
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Margin = new Thickness(12, 4, 5, 5),
            MouseFilter = MouseFilterMode.Ignore,
        };
        public event Action? Clicked;
        public event Action<Vector2i>? Moved;

        public Card(Vector2i point, bool selected)
        {
            CardPosition = point;
            MouseFilter = MouseFilterMode.Stop;
            RectClipContent = true;
            SetSize = DetectiveBoardRules.CardSize;
            PanelOverride = new StyleBoxFlat { BackgroundColor = selected ? SelectedPaper : Paper };
            AddChild(Column);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(5, 5) * UIScale, new Vector2(8, 8) * UIScale), Thread);
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            _origin = CardPosition;
            _pointer = GlobalPosition + args.RelativePosition;
            args.Handle();
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            if (_pointer is not { } pointer)
                return;

            var delta = args.GlobalPosition - pointer;
            if (delta.LengthSquared() < 9)
                return;

            CardPosition = DetectiveBoardRules.Clamp(_origin + new Vector2i((int) delta.X, (int) delta.Y));
            LayoutContainer.SetPosition(this, CardPosition);
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick || _pointer == null)
                return;

            _pointer = null;
            if (_origin == CardPosition)
                Clicked?.Invoke();
            else
                Moved?.Invoke(CardPosition);
            args.Handle();
        }

        protected override void ControlFocusExited()
        {
            base.ControlFocusExited();
            _pointer = null;
        }
    }
}
