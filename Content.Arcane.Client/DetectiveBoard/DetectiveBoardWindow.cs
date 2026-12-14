using System.Globalization;
using Content.Shared.Guidebook;
using Content.Arcane.Client.Paint;
using Content.Arcane.Client.Paper;
using Content.Arcane.Client.Photography;
using Content.Arcane.Shared.DetectiveBoard;
using Content.Arcane.Shared.Photography;
using Content.Client.Localizations;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Client.Paper.UI;
using Robust.Shared.Prototypes;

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
    private readonly Button _newCase = new() { Name = "NewCaseButton", Visible = false };
    private readonly Label _instructions = new()
    {
        ClipText = true,
        HorizontalExpand = true,
        VerticalAlignment = VAlignment.Center,
    };
    private readonly Button _zoomOut;
    private readonly Button _zoomIn;
    private readonly Button _fitView;
    private readonly DynamicLocalizationManager _localization = IoCManager.Resolve<DynamicLocalizationManager>();
    private Action? _refreshDetailLocalization;
    private readonly BoardCanvas _canvas = new();
    private readonly Dictionary<int, OwnedTexture> _previews = new();
    private NetEntity _selected = NetEntity.Invalid;
    private int? _card;
    private (int Card, bool Right)? _pin;
    private Popup? _context;
    private int? _contextCard;
    private bool _openRequested;
    private bool _renameRequested;
    private ArcanePaperWindow? _paperWindow;
    private FancyWindow? _viewer;
    private CardTitleEditor? _titleEditor;
    private RichTextLabel? _detailTitle;
    private BoxContainer? _viewerBody;
    private OwnedTexture? _viewerImage;
    private Action? _refreshViewerLocalization;
    private DetectiveBoardSnapshot? _snapshot;

    public event Action<DetectiveBoardCommandMessage>? Command;

    public DetectiveBoardWindow()
    {
        HelpGuidebookIds = new List<ProtoId<GuideEntryPrototype>> { new("ArcaneDetectiveBoardGuide") };
        MinSize = new Vector2(680, 460);
        SetSize = new Vector2(1180, 680);
        var root = new BoxContainer { Margin = new Thickness(10), Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
        ContentsContainer.AddChild(root);
        var caseRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        _newCase.OnPressed += _ => SendInput(DetectiveCommand.NewCase, DetectiveBoardRules.TitleLimit);
        caseRow.AddChild(_newCase);
        caseRow.AddChild(new ScrollContainer
        {
            HorizontalExpand = true,
            MinHeight = 32,
            VScrollEnabled = false,
            Children = { _tabs },
        });
        root.AddChild(caseRow);

        var inputRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        inputRow.AddChild(_input);
        inputRow.AddChild(_actions);
        root.AddChild(inputRow);
        var viewRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        viewRow.AddChild(_instructions);
        _paperStock.Visible = false;
        _paperStock.OnPressed += _ => Send(DetectiveCommand.TakeBlank);
        viewRow.AddChild(_paperStock);
        var viewActions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 0 };
        _zoomOut = ViewButton("−", StyleClass.ButtonOpenRight, () => _canvas.ZoomAtCenter(1f / 1.2f));
        _fitView = new JoinedButton(StyleClass.ButtonOpenBoth) { MinWidth = 34 };
        _fitView.AddChild(MakeIcon(NanoChemIcons + "fit_screen.png"));
        _fitView.OnPressed += _ => _canvas.FitView();
        _zoomIn = ViewButton("+", StyleClass.ButtonOpenLeft, () => _canvas.ZoomAtCenter(1.2f));
        viewActions.AddChild(_zoomOut);
        viewActions.AddChild(_fitView);
        viewActions.AddChild(_zoomIn);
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
        _canvas.CardResized += (id, position, size) => Send(DetectiveCommand.Resize, id, point: position, size: size);
        _canvas.Selected += OnSelect;
        _canvas.PinClicked += OnPinClicked;
        _canvas.ThreadCancelled += CancelThread;
        _canvas.ContextRequested += ShowContext;
        _canvas.OpenRequested += id => RequestOpen(id);
        _canvas.NameRequested += ShowFullName;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        RefreshLocalization();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        CloseContext();
        CancelThread();
        CloseEvidence();
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after) => RefreshLocalization();

    private void RefreshLocalization()
    {
        Title = Loc.GetString("detective-board-title");
        RefreshInstructions();
        _input.PlaceHolder = Loc.GetString("detective-input");
        _newCase.Text = Loc.GetString("detective-new");
        _paperStock.ToolTip = Loc.GetString("detective-take-paper");
        _zoomOut.ToolTip = Loc.GetString("detective-zoom-out");
        _fitView.ToolTip = Loc.GetString("detective-fit-board");
        _zoomIn.ToolTip = Loc.GetString("detective-zoom-in");

        if (_snapshot is { } snapshot)
            RefreshBoardControls(snapshot);

        _canvas.RefreshLocalization();
        _refreshDetailLocalization?.Invoke();
        _refreshViewerLocalization?.Invoke();
        RefreshCardTitle();
        CloseContext();
    }

    private void RefreshInstructions()
        => _instructions.Text = _pin == null ? "" : Loc.GetString("detective-thread-cancel");

    private static Button Button(string key, Action action)
    {
        var button = new Button { Text = Loc.GetString(key) };
        button.OnPressed += _ => action();
        return button;
    }

    private static JoinedButton ViewButton(string text, string edge, Action action)
    {
        var button = new JoinedButton(edge) { Text = text, MinWidth = 34 };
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

    private void Send(DetectiveCommand command, int card = 0, int other = 0, Vector2i point = default,
        string text = "", Vector2i size = default, bool firstRight = false, bool secondRight = false)
        => Command?.Invoke(new DetectiveBoardCommandMessage(command, _selected, card, other, point, text, size,
            firstRight: firstRight, secondRight: secondRight));

    private void SendInput(DetectiveCommand action, int max)
    {
        if (_input.Text.Length > max)
        {
            ResetDetail();
            AddLocalizedDetailText(() => Loc.GetString("detective-input-too-long", ("limit", max)));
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
            ClearTextures();
            ResetDetail();
        }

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
            CloseEvidence();
            ResetDetail();
        }
        if (_pin is { } pin && !Array.Exists(snapshot.Cards, entry => entry.Id == pin.Card))
            CancelThread();
        if (_contextCard is { } context && !Array.Exists(snapshot.Cards, entry => entry.Id == context))
            CloseContext();

        RefreshBoardControls(snapshot);
        _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin?.Card, updateGeometry: true);
        RefreshCardTitle();
    }

    private void RefreshBoardControls(DetectiveBoardSnapshot snapshot)
    {
        _tabs.RemoveAllChildren();
        foreach (var entry in snapshot.Cases)
        {
            var title = string.IsNullOrEmpty(entry.Name) ? Loc.GetString("detective-case-untitled") : entry.Name;
            var tab = new Button { Text = title, Pressed = entry.Folder == _selected };
            tab.OnPressed += _ => Command?.Invoke(new DetectiveBoardCommandMessage(DetectiveCommand.SelectCase, entry.Folder));
            _tabs.AddChild(tab);
        }

        // A board still accepts new cases when its last folder has been removed.
        _newCase.Visible = snapshot.IsBoard;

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
    }

    private void ConfirmDelete()
    {
        ResetDetail();
        AddLocalizedDetailText(() => Loc.GetString("detective-delete-warning"));
        _detail.AddChild(DetailButton("detective-delete-confirm", () => Send(DetectiveCommand.DeleteCase)));
    }

    private void OnSelect(int id)
        => Select(id, inspect: true);

    private void Select(int id, bool inspect)
    {
        if (_card != id)
        {
            CloseEvidence();
            ResetDetail();
        }
        _card = id;

        if (_snapshot is { } snapshot)
            _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin?.Card);
        if (inspect)
            Send(DetectiveCommand.Inspect, id);
    }

    private void OnPinClicked(int id, bool right)
    {
        if (_snapshot is not { } snapshot || !Array.Exists(snapshot.Cards, card => card.Id == id))
            return;

        if (_pin is not { } source)
        {
            StartThread(id, right);
            return;
        }

        if (source.Card == id)
        {
            CancelThread();
            return;
        }

        var first = source.Card;
        var firstRight = source.Right;
        var second = id;
        var secondRight = right;
        if (first > second)
        {
            (first, second) = (second, first);
            (firstRight, secondRight) = (secondRight, firstRight);
        }

        var remove = Array.Exists(snapshot.Links, link => link.First == first && link.Second == second);
        CancelThread();
        Select(id, inspect: false);
        _openRequested = false;
        _renameRequested = false;
        ResetDetail();
        Send(remove ? DetectiveCommand.Unlink : DetectiveCommand.Link, first, second,
            firstRight: firstRight, secondRight: secondRight);
        Send(DetectiveCommand.Inspect, id);
    }

    private void StartThread(int id, bool right)
    {
        _pin = (id, right);
        _canvas.SetThreadSource(id, right);
        RefreshInstructions();
        Select(id, inspect: true);
    }

    private void CancelThread()
    {
        _pin = null;
        _canvas.SetThreadSource(null, false);
        RefreshInstructions();
    }

    private void ShowContext(int id, Vector2 position)
    {
        if (FindCard(id) == null)
            return;

        var menu = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(4) };
        foreach (var (key, action) in new (string, Action)[]
        {
            ("detective-context-open", () => RequestOpen(id)),
            ("detective-context-link", () => StartThread(id, false)),
            ("detective-context-rename", () => RequestOpen(id, rename: true)),
            ("detective-remove", () => Send(DetectiveCommand.Remove, id)),
        })
        {
            menu.AddChild(Button(key, () =>
            {
                CloseContext();
                action();
            }));
        }
        OpenCardPopup(id, position, menu);
    }

    private void ShowFullName(int id, Vector2 position)
    {
        if (FindCard(id) is not { } card)
            return;

        var title = new RichTextLabel { MaxWidth = 360, Margin = new Thickness(8) };
        SetDetailText(title, CardTitle(card));
        OpenCardPopup(id, position, title);
    }

    private void OpenCardPopup(int id, Vector2 position, Control child)
    {
        CloseContext();
        if (Root is not { } root)
            return;

        var popup = new Popup();
        var panel = new PanelContainer { MinWidth = 160 };
        panel.AddStyleClass("BackgroundPanel");
        panel.AddChild(child);
        popup.AddChild(panel);
        _context = popup;
        _contextCard = id;
        popup.OnPopupHide += () =>
        {
            _context = null;
            _contextCard = null;
            popup.Orphan();
        };
        root.ModalRoot.AddChild(popup);
        popup.Open(UIBox2.FromDimensions(position, Vector2.One));
    }

    private void CloseContext() => _context?.Close();

    private void RequestOpen(int id, bool rename = false)
    {
        if (FindCard(id) == null)
            return;

        Select(id, inspect: false);
        if (_titleEditor != null && (_paperWindow != null || _viewer != null))
        {
            _paperWindow?.MoveToFront();
            _viewer?.MoveToFront();
            if (rename)
                _titleEditor.BeginEdit();
            return;
        }

        _openRequested = true;
        _renameRequested |= rename;
        Send(DetectiveCommand.Inspect, id);
    }

    private DetectiveCardEntry? FindCard(int id)
        => _snapshot == null ? null : Array.Find(_snapshot.Cards, card => card.Id == id);

    private static string DefaultTitle(DetectiveCardEntry card)
        => card.Kind == DetectiveEvidenceKind.Note ? Loc.GetString("detective-evidence-note") : card.Title;

    private static string CardTitle(DetectiveCardEntry card)
        => string.IsNullOrEmpty(card.CustomTitle) ? DefaultTitle(card) : card.CustomTitle;

    private void RefreshCardTitle()
    {
        if (_card is not { } id || FindCard(id) is not { } card)
            return;

        var title = CardTitle(card);
        if (_detailTitle != null)
            SetDetailText(_detailTitle, title);
        if (_viewer != null)
            _viewer.Title = title;
        _titleEditor?.Refresh(title, DefaultTitle(card), card.CustomTitle);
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
        _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin?.Card);
    }

    public void ShowDetail(DetectiveEvidenceDetail detail)
    {
        if (detail.Folder != _selected || detail.Card != _card)
            return;

        ResetDetail();
        var card = FindCard(detail.Card);
        _detailTitle = new RichTextLabel();
        _detail.AddChild(_detailTitle);
        SetDetailText(_detailTitle, card != null ? CardTitle(card) : detail.Title);

        if (detail.Paper != null)
            _detail.AddChild(DetailButton("detective-open-paper", () => OpenPaper(detail)));
        else if (card?.Kind == DetectiveEvidenceKind.Photo)
            AddLocalizedDetailText(() => Loc.GetString("scene-photo-credit"));
        else if (!string.IsNullOrEmpty(detail.Text))
            AddDetailText(detail.Text);

        if (detail.Pages > 1)
            _detail.AddChild(PageControls(detail, refresh => _refreshDetailLocalization += refresh));

        var open = _openRequested;
        var rename = _renameRequested;
        _openRequested = false;
        _renameRequested = false;
        if (detail.Paper != null)
        {
            if (open)
                OpenPaper(detail);
            if (rename)
                _titleEditor?.BeginEdit();
            return;
        }

        if (open || _viewer != null)
            OpenEvidenceViewer(detail, card?.Kind);
        if (rename)
            _titleEditor?.BeginEdit();
    }

    private BoxContainer PageControls(DetectiveEvidenceDetail detail, Action<Action> registerRefresh)
    {
        var navigation = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        var back = Button("detective-prev", () => Send(DetectiveCommand.Inspect, detail.Card, detail.Page - 1));
        var next = Button("detective-next", () => Send(DetectiveCommand.Inspect, detail.Card, detail.Page + 1));
        registerRefresh(() =>
        {
            back.Text = Loc.GetString("detective-prev");
            next.Text = Loc.GetString("detective-next");
        });
        back.Disabled = detail.Page == 0;
        next.Disabled = detail.Page >= detail.Pages - 1;
        navigation.AddChild(back);
        navigation.AddChild(new Label { Text = $"{detail.Page + 1} / {detail.Pages}" });
        navigation.AddChild(next);
        return navigation;
    }

    private void OpenEvidenceViewer(DetectiveEvidenceDetail detail, DetectiveEvidenceKind? kind)
    {
        if (_viewer == null)
        {
            var window = new FancyWindow { SetSize = new Vector2(560, 500), MinSize = new Vector2(360, 300) };
            var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
            _viewer = window;
            _viewerBody = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalExpand = true,
                Margin = new Thickness(10),
                SeparationOverride = 8,
            };
            scroll.AddChild(_viewerBody);
            var layout = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, VerticalExpand = true };
            layout.AddChild(CreateTitleEditor(detail.Card));
            layout.AddChild(scroll);
            window.ContentsContainer.AddChild(layout);
            window.OnClose += () =>
            {
                ResetViewerBody();
                _viewerBody = null;
                _viewer = null;
                _titleEditor = null;
                window.Dispose();
            };
            window.OpenCentered();
        }

        var viewer = _viewer!;
        var body = _viewerBody!;
        ResetViewerBody();
        RefreshCardTitle();

        if (detail.Pixels is { Length: ScenePhotoRules.PixelBytes } pixels)
            _viewerImage = ScenePhotoTexture.Create(pixels);
        else if (detail.Drawing is { } drawing && drawing.Width <= DetectiveBoardRules.DrawingSizeLimit &&
                 drawing.Height <= DetectiveBoardRules.DrawingSizeLimit && drawing.IsValid())
            _viewerImage = PaintTextures.Create(IoCManager.Resolve<IClyde>(), drawing, "detective-evidence-drawing");

        if (_viewerImage != null)
        {
            body.AddChild(new TextureRect
            {
                MinHeight = 400,
                HorizontalExpand = true,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Texture = _viewerImage,
            });
        }
        if (kind == DetectiveEvidenceKind.Photo)
        {
            var disclaimer = ScenePhotoTexture.Disclaimer();
            body.AddChild(disclaimer);
            _refreshViewerLocalization += () => ScenePhotoTexture.SetDisclaimer(disclaimer);
        }
        if (!string.IsNullOrEmpty(detail.Text))
        {
            var text = new RichTextLabel { HorizontalExpand = true };
            SetDetailText(text, detail.Text);
            body.AddChild(text);
        }
        if (detail.Pages > 1)
            body.AddChild(PageControls(detail, refresh => _refreshViewerLocalization += refresh));

        _refreshViewerLocalization?.Invoke();
        viewer.MoveToFront();
    }

    private Button DetailButton(string key, Action action)
    {
        var button = Button(key, action);
        _refreshDetailLocalization += () => button.Text = Loc.GetString(key);
        return button;
    }

    private void AddDetailText(string text)
    {
        var label = new RichTextLabel();
        SetDetailText(label, text);
        _detail.AddChild(label);
    }

    private void AddLocalizedDetailText(Func<string> getText)
    {
        var label = new RichTextLabel();
        void Refresh() => SetDetailText(label, getText());
        Refresh();
        _refreshDetailLocalization += Refresh;
        _detail.AddChild(label);
    }

    private static void SetDetailText(RichTextLabel label, string text)
    {
        var message = new FormattedMessage();
        message.AddText(text);
        label.SetMessage(message, tagsAllowed: Array.Empty<Type>());
    }

    private void OpenPaper(DetectiveEvidenceDetail detail)
    {
        if (detail.Paper is not { } state)
            return;

        if (_paperWindow is { } existing)
        {
            existing.MoveToFront();
            return;
        }

        var window = new ArcanePaperWindow { ReadOnlyPreview = true };
        if (detail.PaperPrototype is { } id &&
            IoCManager.Resolve<IPrototypeManager>().TryIndex<EntityPrototype>(id, out var prototype) &&
            prototype.TryGetComponent<PaperVisualsComponent>(out var visuals, IoCManager.Resolve<IComponentFactory>()))
            window.InitVisuals(new EntityUid(detail.Card), visuals);

        window.Populate(state);
        _paperWindow = window;
        var editor = CreateTitleEditor(detail.Card);
        window.FindControl<BoxContainer>("ContentsRoot").AddChild(editor);
        editor.SetPositionInParent(1);
        window.OnClose += () =>
        {
            if (_paperWindow == window)
            {
                _paperWindow = null;
                _titleEditor = null;
            }
            window.Dispose();
        };
        RefreshCardTitle();
        window.OpenCentered();
    }

    private CardTitleEditor CreateTitleEditor(int id)
    {
        var editor = new CardTitleEditor(value =>
        {
            if (_card == id && FindCard(id) != null)
                Send(DetectiveCommand.RenameCard, id, text: value);
        });
        _titleEditor = editor;
        return editor;
    }

    private sealed class CardTitleEditor : BoxContainer
    {
        private readonly RichTextLabel _title = new() { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        private readonly LineEdit _edit = new() { Visible = false, HorizontalExpand = true };
        private readonly Button _pencil = new() { MinSize = new Vector2(32, 28) };
        private readonly Button _save = new() { Visible = false };
        private readonly Label _error = new() { Visible = false };
        private string _customTitle = "";

        public CardTitleEditor(Action<string> submit)
        {
            Orientation = LayoutOrientation.Vertical;
            Margin = new Thickness(8, 4);
            SeparationOverride = 2;
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 5 };
            row.AddChild(_title);
            row.AddChild(_edit);
            var icon = MakeIcon("/Textures/Interface/pencil.png");
            icon.HorizontalAlignment = HAlignment.Center;
            _pencil.AddChild(icon);
            row.AddChild(_pencil);
            row.AddChild(_save);
            AddChild(row);
            AddChild(_error);

            _pencil.OnPressed += _ => BeginEdit();
            _edit.OnTextChanged += _ => RefreshValidation();
            _edit.OnTextEntered += _ => Save();
            _save.OnPressed += _ => Save();

            void Save()
            {
                if (!_edit.Visible || _save.Disabled)
                    return;

                var text = _edit.Text.Trim();
                _edit.Visible = false;
                _save.Visible = false;
                _error.Visible = false;
                _title.Visible = true;
                _pencil.Visible = true;
                submit(text);
            }
        }

        public void Refresh(string title, string defaultTitle, string customTitle)
        {
            _customTitle = customTitle;
            SetDetailText(_title, title);
            _pencil.ToolTip = Loc.GetString("detective-context-rename");
            _edit.PlaceHolder = string.IsNullOrEmpty(defaultTitle) ? Loc.GetString("detective-card-name") : defaultTitle;
            _save.Text = Loc.GetString("detective-card-name-save");
            _error.Text = Loc.GetString("detective-input-too-long", ("limit", DetectiveBoardRules.TitleLimit));
        }

        public void BeginEdit()
        {
            if (!_edit.Visible)
            {
                _title.Visible = false;
                _pencil.Visible = false;
                _edit.Text = _customTitle;
                _edit.CursorPosition = _edit.Text.Length;
                _edit.Visible = true;
                _save.Visible = true;
                RefreshValidation();
            }
            _edit.GrabKeyboardFocus();
        }

        private void RefreshValidation()
        {
            _save.Disabled = _edit.Text.Trim().Length > DetectiveBoardRules.TitleLimit;
            _error.Visible = _edit.Visible && _save.Disabled;
        }
    }

    private void ResetDetail()
    {
        _refreshDetailLocalization = null;
        _detailTitle = null;
        _detail.RemoveAllChildren();
    }

    private void ResetViewerBody()
    {
        _refreshViewerLocalization = null;
        _viewerBody?.RemoveAllChildren();
        _viewerImage?.Dispose();
        _viewerImage = null;
    }

    private void CloseEvidence()
    {
        _openRequested = false;
        _renameRequested = false;
        _paperWindow?.Close();
        _viewer?.Close();
    }

    public void ClearTextures()
    {
        CloseContext();
        CancelThread();
        CloseEvidence();
        _canvas.ClearCards();
        foreach (var image in _previews.Values)
            image.Dispose();
        _previews.Clear();
        ResetDetail();
    }
}
