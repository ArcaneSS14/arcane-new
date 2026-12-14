using Content.Arcane.Client.Photography;
using Content.Arcane.Shared.DetectiveBoard;
using Content.Arcane.Shared.Photography;
using Content.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Arcane.Client.DetectiveBoard;

public sealed class DetectiveBoardWindow : FancyWindow
{
    private readonly BoxContainer _tabs = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
    private readonly BoxContainer _actions = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
    private readonly BoxContainer _detail = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, MinWidth = 250 };
    private readonly LineEdit _input = new() { HorizontalExpand = true };
    private readonly BoardCanvas _canvas = new();
    private readonly Dictionary<int, OwnedTexture> _previews = new();
    private OwnedTexture? _fullImage;
    private NetEntity _selected = NetEntity.Invalid;
    private int? _card;
    private int? _pin;
    private int? _detailId;
    private DetectiveBoardSnapshot? _snapshot;

    public event Action<DetectiveBoardCommandMessage>? Command;

    public DetectiveBoardWindow()
    {
        Title = Loc.GetString("detective-board-title");
        MinSize = new Vector2(570, 430);
        SetSize = new Vector2(1040, 620);
        var root = new BoxContainer { Margin = new Thickness(10), Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
        ContentsContainer.AddChild(root);
        root.AddChild(new ScrollContainer { MinHeight = 32, Children = { _tabs } });

        var inputRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        _input.PlaceHolder = Loc.GetString("detective-input");
        inputRow.AddChild(_input);
        inputRow.AddChild(_actions);
        root.AddChild(inputRow);
        root.AddChild(new Label { Text = Loc.GetString("detective-instructions") });

        var work = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, VerticalExpand = true, SeparationOverride = 8 };
        var pan = new ScrollContainer { HorizontalExpand = true, VerticalExpand = true };
        pan.AddChild(_canvas);
        work.AddChild(pan);
        var detailScroll = new ScrollContainer { MinWidth = 254, VerticalExpand = true };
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
        if (_selected != NetEntity.Invalid)
        {
            _actions.AddChild(Button("detective-rename", () => SendInput(DetectiveCommand.Rename, DetectiveBoardRules.TitleLimit)));
            _actions.AddChild(Button("detective-note", () => SendInput(DetectiveCommand.Note, DetectiveBoardRules.NoteLimit)));
            _actions.AddChild(Button("detective-attach", () => Send(DetectiveCommand.AttachHeld)));
            if (snapshot.IsBoard)
                _actions.AddChild(Button("detective-take", () => Send(DetectiveCommand.TakeCase)));
            _actions.AddChild(Button("detective-delete-case", ConfirmDelete));
        }

        _canvas.SetCards(snapshot.Cards, snapshot.Links, _previews, _card, _pin);
    }

    private void ConfirmDelete()
    {
        ResetDetail();
        _detail.AddChild(new Label { Text = Loc.GetString("detective-delete-warning") });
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
        _detailId = detail.Card;
        _detail.AddChild(new Label { Text = detail.Title });
        if (detail.Pixels is { Length: ScenePhotoRules.PixelBytes } pixels)
        {
            _fullImage = ScenePhotoTexture.Create(pixels);
            _detail.AddChild(new TextureRect
            {
                MinSize = new Vector2(192, 192),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Texture = _fullImage,
            });
        }

        var content = new RichTextLabel { MaxWidth = 245 };
        var message = new FormattedMessage();
        message.AddText(detail.Text);
        content.SetMessage(message, tagsAllowed: Array.Empty<Type>());
        _detail.AddChild(content);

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

    private void ResetDetail()
    {
        _detailId = null;
        _detail.RemoveAllChildren();
        _fullImage?.Dispose();
        _fullImage = null;
    }

    public void ClearTextures()
    {
        _canvas.RemoveAllChildren();
        foreach (var image in _previews.Values)
            image.Dispose();
        _previews.Clear();
        ResetDetail();
    }
}
