using Content.Shared.Guidebook;
using Content.Arcane.Client.Paint;
using Content.Arcane.Client.Paper;
using Content.Arcane.Client.Photography;
using Content.Arcane.Shared.DetectiveBoard;
using Content.Arcane.Shared.Photography;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Client.Paper.UI;
using Robust.Shared.Prototypes;
using Robust.Shared.Input;

namespace Content.Arcane.Client.DetectiveBoard;

public sealed class DetectiveBoardWindow : FancyWindow
{
    private const string VerbIcons = "/Textures/Interface/VerbIcons/";
    private const string NanoChemIcons = "/Textures/_Arcane/Interface/NanoChem/";

    private readonly BoxContainer _tabs = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
    private readonly BoxContainer _actions = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 0 };
    private readonly BoxContainer _detail = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(0, 0, 12, 0) };
    private readonly LineEdit _input = new() { HorizontalExpand = true };
    private readonly Button _paperStock = new();
    private readonly BoardCanvas _canvas = new();
    private readonly Dictionary<int, OwnedTexture> _previews = new();
    private OwnedTexture? _fullImage;
    private NetEntity _selected = NetEntity.Invalid;
    private int? _card;
    private int? _pin;
    private ArcanePaperWindow? _paperWindow;
    private DetectiveBoardSnapshot? _snapshot;

    public event Action<DetectiveBoardCommandMessage>? Command;

    public DetectiveBoardWindow()
    {
        Title = Loc.GetString("detective-board-title");
        HelpGuidebookIds = new List<ProtoId<GuideEntryPrototype>> { new("ArcaneDetectiveBoardGuide") };
        MinSize = new Vector2(680, 460);
        SetSize = new Vector2(1180, 680);
        var root = new BoxContainer { Margin = new Thickness(10), Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
        ContentsContainer.AddChild(root);
        root.AddChild(new ScrollContainer { MinHeight = 32, Children = { _tabs } });

        var inputRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        _input.PlaceHolder = Loc.GetString("detective-input");
        inputRow.AddChild(_input);
        inputRow.AddChild(_actions);
        root.AddChild(inputRow);
        var viewRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        viewRow.AddChild(new Label
        {
            Text = Loc.GetString("detective-instructions"),
            ClipText = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _paperStock.ToolTip = Loc.GetString("detective-take-paper");
        _paperStock.OnPressed += _ => Send(DetectiveCommand.TakeBlank);
        viewRow.AddChild(_paperStock);
        var viewActions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 0 };
        var zoomOut = ViewButton("−", "detective-zoom-out", StyleClass.ButtonOpenRight, () => _canvas.ZoomAtCenter(1f / 1.2f));
        var fit = new JoinedButton(StyleClass.ButtonOpenBoth)
        {
            MinWidth = 34,
            ToolTip = Loc.GetString("detective-fit-board"),
        };
        fit.AddChild(MakeIcon(NanoChemIcons + "fit_screen.png"));
        fit.OnPressed += _ => _canvas.FitView();
        var zoomIn = ViewButton("+", "detective-zoom-in", StyleClass.ButtonOpenLeft, () => _canvas.ZoomAtCenter(1.2f));
        viewActions.AddChild(zoomOut);
        viewActions.AddChild(fit);
        viewActions.AddChild(zoomIn);
        viewRow.AddChild(viewActions);
        root.AddChild(viewRow);

        var work = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, VerticalExpand = true, SeparationOverride = 8 };
        work.AddChild(_canvas);
        var detailScroll = new ScrollContainer
        {
            SetWidth = 312,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        detailScroll.AddChild(_detail);
        work.AddChild(detailScroll);
        root.AddChild(work);

        _canvas.Moved += (id, position) => Send(DetectiveCommand.Move, id, point: position);
        _canvas.Selected += OnSelect;
        ResetDetail();
    }

    private static Button Button(string key, Action action)
    {
        var button = new Button { Text = Loc.GetString(key) };
        button.OnPressed += _ => action();
        return button;
    }

    private static JoinedButton ViewButton(string text, string tooltip, string edge, Action action)
    {
        var button = new JoinedButton(edge) { Text = text, ToolTip = Loc.GetString(tooltip), MinWidth = 34 };
        button.OnPressed += _ => action();
        return button;
    }

    private Button AddAction(string key, string texture, string edge, Action action)
    {
        var button = new JoinedButton(edge) { Text = Loc.GetString(key), MinHeight = 28 };
        var contents = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 5,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        button.Label.Orphan();
        button.Label.MouseFilter = MouseFilterMode.Ignore;
        button.Label.VerticalAlignment = VAlignment.Center;
        contents.AddChild(MakeIcon(texture));
        contents.AddChild(button.Label);
        button.AddChild(contents);
        button.OnPressed += _ => action();
        _actions.AddChild(button);
        return button;
    }

    private static TextureRect MakeIcon(string texture) => new()
    {
        TexturePath = texture,
        SetSize = new Vector2(16, 16),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private sealed class JoinedButton : Button
    {
        private readonly bool _openLeft;
        private readonly bool _openRight;

        public JoinedButton(string edge)
        {
            _openLeft = edge != StyleClass.ButtonOpenRight;
            _openRight = edge != StyleClass.ButtonOpenLeft;
            StyleClasses.Add(edge);
        }

        protected override void StylePropertiesChanged()
        {
            base.StylePropertiesChanged();
            // The common theme reserves a pixel or two around each button. Keep only the outer padding.
            StyleBoxOverride = TryGetStyleProperty<StyleBox>(StylePropertyStyleBox, out var style) &&
                style is StyleBoxTexture texture
                ? new StyleBoxTexture(texture)
                {
                    PaddingLeft = _openLeft ? 0 : texture.PaddingLeft,
                    PaddingRight = _openRight ? 0 : texture.PaddingRight,
                }
                : null;
        }
    }

    private void Send(DetectiveCommand command, int card = 0, int other = 0, Vector2i point = default, string text = "")
        => Command?.Invoke(new DetectiveBoardCommandMessage(command, _selected, card, other, point, text));

    private void SendInput(DetectiveCommand action, int max)
    {
        if (_input.Text.Length > max)
        {
            ResetDetail();
            _detail.AddChild(new Label { Text = Loc.GetString("detective-input-too-long", ("limit", max)) });
            return;
        }
        Send(action, text: _input.Text);
        _input.Text = "";
    }

    public void UpdateBoard(DetectiveBoardSnapshot snapshot)
    {
        _snapshot = snapshot;
        if (_selected != snapshot.Selected)
        {
            _selected = snapshot.Selected;
            _card = null;
            _pin = null;
            ClearTextures();
            ResetDetail();
        }

        _tabs.RemoveAllChildren();
        foreach (var entry in snapshot.Cases)
        {
            var tab = new Button { Text = entry.Name, Pressed = entry.Folder == _selected };
            tab.OnPressed += _ => Command?.Invoke(new DetectiveBoardCommandMessage(DetectiveCommand.SelectCase, entry.Folder));
            _tabs.AddChild(tab);
        }

        if (snapshot.IsBoard)
            _tabs.AddChild(Button("detective-new", () => SendInput(DetectiveCommand.NewCase, DetectiveBoardRules.TitleLimit)));

        foreach (var id in new List<int>(_previews.Keys))
        {
            if (Array.Exists(snapshot.Cards, card => card.Id == id))
                continue;
            _previews[id].Dispose();
            _previews.Remove(id);
        }

        if (_card is { } selected && !Array.Exists(snapshot.Cards, entry => entry.Id == selected))
        {
            _card = null;
            ResetDetail();
        }
        if (_pin is { } pin && !Array.Exists(snapshot.Cards, entry => entry.Id == pin))
            _pin = null;

        _actions.RemoveAllChildren();
        _paperStock.Visible = _selected != NetEntity.Invalid;
        _paperStock.Text = Loc.GetString("detective-paper-stock", ("count", snapshot.BlankPaper));
        _paperStock.Disabled = snapshot.BlankPaper == 0;
        if (_selected != NetEntity.Invalid)
        {
            AddAction("detective-rename", "/Textures/Interface/pencil.png", StyleClass.ButtonOpenRight,
                () => SendInput(DetectiveCommand.Rename, DetectiveBoardRules.TitleLimit));
            var note = AddAction("detective-note", NanoChemIcons + "menu_book.png", StyleClass.ButtonOpenBoth,
                () => SendInput(DetectiveCommand.Note, DetectiveBoardRules.NoteLimit));
            note.Disabled = snapshot.BlankPaper == 0;
            if (note.Disabled)
                note.ToolTip = Loc.GetString("detective-note-needs-paper");
            AddAction("detective-attach", "/Textures/Interface/Bwoink/pinned.png", StyleClass.ButtonOpenBoth,
                () => Send(DetectiveCommand.AttachHeld));
            if (snapshot.IsBoard)
                AddAction("detective-take", VerbIcons + "pickup.svg.192dpi.png", StyleClass.ButtonOpenBoth,
                    () => Send(DetectiveCommand.TakeCase));
            AddAction("detective-delete-case", VerbIcons + "close.svg.192dpi.png", StyleClass.ButtonOpenLeft, ConfirmDelete);
        }

        _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin, updatePositions: true);
    }

    private void ConfirmDelete()
    {
        ResetDetail();
        AddDetailText(Loc.GetString("detective-delete-warning"));
        _detail.AddChild(Button("detective-delete-confirm", () => Send(DetectiveCommand.DeleteCase)));
    }

    private void OnSelect(int id)
    {
        _card = id;
        if (_pin is { } first && id != first && _snapshot is { } scene)
        {
            var match = new DetectiveLink(first, id);
            var remove = Array.Exists(scene.Links, link => link.First == match.First && link.Second == match.Second);
            _pin = null;
            Send(remove ? DetectiveCommand.Unlink : DetectiveCommand.Link, first, id);
            return;
        }

        if (_snapshot is { } snapshot)
            _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin);
        Send(DetectiveCommand.Inspect, id);
    }

    public void SetPreview(DetectivePhotoPreview preview)
    {
        if (preview.Folder != _selected || _snapshot is not { } snapshot ||
            preview.Pixels.Length != DetectivePhotoPreview.Size ||
            !Array.Exists(snapshot.Cards, card => card.Id == preview.Card && card.Kind == DetectiveEvidenceKind.Photo))
            return;

        var texture = ScenePhotoTexture.Create(preview.Pixels, DetectivePhotoPreview.Side);
        if (_previews.Remove(preview.Card, out var old))
            old.Dispose();
        _previews.Add(preview.Card, texture);
        _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin);
    }

    public void ShowDetail(DetectiveEvidenceDetail detail)
    {
        if (detail.Folder != _selected || detail.Card != _card)
            return;

        ResetDetail();
        AddDetailText(detail.Title);
        if (detail.Pixels is { Length: ScenePhotoRules.PixelBytes } pixels)
        {
            _fullImage = ScenePhotoTexture.Create(pixels);
            _detail.AddChild(new TextureRect
            {
                SetSize = new Vector2(256, 256),
                HorizontalAlignment = HAlignment.Center,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Texture = _fullImage,
            });
        }

        if (detail.Drawing is { } drawing && drawing.Width <= DetectiveBoardRules.DrawingSizeLimit &&
            drawing.Height <= DetectiveBoardRules.DrawingSizeLimit && drawing.IsValid())
        {
            _fullImage = PaintTextures.Create(IoCManager.Resolve<IClyde>(), drawing, "detective-evidence-drawing");
            _detail.AddChild(new TextureRect
            {
                SetSize = new Vector2(256, 256),
                HorizontalAlignment = HAlignment.Center,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Texture = _fullImage,
            });
        }

        if (detail.Paper != null)
            _detail.AddChild(Button("detective-open-paper", () => OpenPaper(detail)));
        else if (!string.IsNullOrEmpty(detail.Text))
            AddDetailText(detail.Text);

        if (detail.Pages > 1)
        {
            var navigation = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
            var back = Button("detective-prev", () => Send(DetectiveCommand.Inspect, detail.Card, detail.Page - 1));
            var next = Button("detective-next", () => Send(DetectiveCommand.Inspect, detail.Card, detail.Page + 1));
            back.Disabled = detail.Page == 0;
            next.Disabled = detail.Page >= detail.Pages - 1;
            navigation.AddChild(back);
            navigation.AddChild(new Label { Text = $"{detail.Page + 1} / {detail.Pages}" });
            navigation.AddChild(next);
            _detail.AddChild(navigation);
        }

        _detail.AddChild(Button("detective-link", () =>
        {
            _pin = _pin == detail.Card ? null : detail.Card;
            if (_snapshot is { } state)
                _canvas.SetCards(state.Cards, state.Links, _previews, _card, _pin);
        }));
        _detail.AddChild(Button("detective-remove", () => Send(DetectiveCommand.Remove, detail.Card)));
    }

    private void AddDetailText(string text)
    {
        var label = new RichTextLabel();
        var message = new FormattedMessage();
        message.AddText(text);
        label.SetMessage(message, tagsAllowed: Array.Empty<Type>());
        _detail.AddChild(label);
    }

    private void OpenPaper(DetectiveEvidenceDetail detail)
    {
        if (detail.Paper is not { } state)
            return;

        _paperWindow?.Close();
        var window = new ArcanePaperWindow { ReadOnlyPreview = true };
        if (detail.PaperPrototype is { } id &&
            IoCManager.Resolve<IPrototypeManager>().TryIndex<EntityPrototype>(id, out var prototype) &&
            prototype.TryGetComponent<PaperVisualsComponent>(out var visuals, IoCManager.Resolve<IComponentFactory>()))
            window.InitVisuals(new EntityUid(detail.Card), visuals);

        window.Populate(state);
        _paperWindow = window;
        window.OnClose += () =>
        {
            if (_paperWindow == window)
                _paperWindow = null;
            window.Dispose();
        };
        window.OpenCentered();
    }

    private void ResetDetail()
    {
        _paperWindow?.Close();
        _detail.RemoveAllChildren();
        _fullImage?.Dispose();
        _fullImage = null;
    }

    public void ClearTextures()
    {
        _canvas.ClearCards();
        foreach (var image in _previews.Values)
            image.Dispose();
        _previews.Clear();
        ResetDetail();
    }
}
