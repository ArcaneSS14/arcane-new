using System.Globalization;
using Content.Arcane.Shared.Clipboard;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Clipboard;

public sealed partial class PaperClipboardWindow : FancyWindow
{
    [Dependency] private DynamicLocalizationManager _locale = default!;

    private readonly RichTextLabel _pen = new() { HorizontalExpand = true };
    private readonly Button _ejectPen = new();
    private readonly Label _heading = new() { StyleClasses = { "LabelHeading" } };
    private readonly BoxContainer _documents = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 5 };
    private readonly RichTextLabel _renameHeader = new();
    private readonly BoxContainer _rename = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4, Visible = false };
    private readonly LineEdit _titleInput = new() { HorizontalExpand = true };
    private readonly Button _save = new();
    private readonly Button _cancel = new();
    private PaperClipboardState? _state;
    private NetEntity? _selected;

    public event Action<PaperClipboardMessage>? Command;

    public PaperClipboardWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(640, 300);

        var layout = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, Margin = new Thickness(10) };
        XamlChildren.Add(layout);

        var penRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        penRow.AddChild(_pen);
        penRow.AddChild(_ejectPen);
        layout.AddChild(penRow);

        layout.AddChild(_heading);
        var scroll = new ScrollContainer { HorizontalExpand = true, VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_documents);
        layout.AddChild(scroll);

        _rename.AddChild(_titleInput);
        _rename.AddChild(_save);
        _rename.AddChild(_cancel);
        layout.AddChild(_renameHeader);
        layout.AddChild(_rename);

        _ejectPen.OnPressed += _ => Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.EjectPen));
        _titleInput.OnTextEntered += _ => SaveTitle();
        _titleInput.OnTextChanged += _ => UpdateSave();
        _save.OnPressed += _ => SaveTitle();
        _cancel.OnPressed += _ => SetRename(null);
        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += OnCultureChanged;
        Refresh();
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    /// <summary>
    ///     Refreshes the paper list without discarding a rename draft for a sheet still in the clipboard.
    /// </summary>
    public void SetState(PaperClipboardState state)
    {
        _state = state;
        if (_selected is { } selected && !Array.Exists(state.Papers, row => row.Entity == selected))
            SetRename(null);

        Refresh();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after) => Refresh();

    private void Refresh()
    {
        Title = Loc.GetString("paper-clipboard-title");
        _heading.Text = Loc.GetString("paper-clipboard-documents");
        _pen.SetMessage(_state?.Pen is { } pen
            ? Loc.GetString("paper-clipboard-pen", ("name", pen))
            : Loc.GetString("paper-clipboard-no-pen"));
        _ejectPen.Text = Loc.GetString("paper-clipboard-eject-pen");
        _ejectPen.Disabled = _state?.Pen == null;
        _renameHeader.SetMessage(Loc.GetString("paper-clipboard-rename-hint", ("limit", PaperClipboardComponent.TitleLimit)));
        _renameHeader.Visible = _selected != null;
        _titleInput.PlaceHolder = Loc.GetString("paper-clipboard-new-title");
        _save.Text = Loc.GetString("paper-clipboard-save");
        _cancel.Text = Loc.GetString("paper-clipboard-cancel");
        UpdateSave();
        _documents.RemoveAllChildren();

        if (_state is not { Papers.Length: > 0 } state)
        {
            var hint = new RichTextLabel { HorizontalExpand = true };
            hint.SetMessage(Loc.GetString("paper-clipboard-empty"));
            _documents.AddChild(hint);
            return;
        }

        foreach (var paper in state.Papers)
        {
            var panel = new PanelContainer { StyleClasses = { "PanelInsetDark" }, HorizontalExpand = true };
            var row = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                SeparationOverride = 4,
                Margin = new Thickness(6),
            };
            var title = new RichTextLabel { HorizontalExpand = true };
            title.SetMessage(paper.Name);
            row.AddChild(title);

            var actions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
            var notWritable = !paper.IsPaper || state.Pen == null;
            actions.AddChild(ActionButton("paper-clipboard-read", () => Send(PaperClipboardAction.Read, paper), !paper.IsPaper));
            actions.AddChild(ActionButton("paper-clipboard-write", () => Send(PaperClipboardAction.Write, paper), notWritable));
            actions.AddChild(ActionButton("paper-clipboard-sign", () => Send(PaperClipboardAction.Sign, paper), notWritable));
            actions.AddChild(ActionButton("paper-clipboard-rename", () => SetRename(paper), notWritable));
            actions.AddChild(ActionButton("paper-clipboard-eject", () => Send(PaperClipboardAction.Eject, paper)));
            row.AddChild(actions);

            panel.AddChild(row);
            _documents.AddChild(panel);
        }
    }

    private static Button ActionButton(string key, Action command, bool disabled = false)
    {
        var button = new Button { Text = Loc.GetString(key), Disabled = disabled };
        button.OnPressed += _ => command();
        return button;
    }

    private void Send(PaperClipboardAction action, PaperClipboardRow row)
        => Command?.Invoke(new PaperClipboardMessage(action, row.Entity));

    private void SetRename(PaperClipboardRow? row)
    {
        _selected = row?.Entity;
        _rename.Visible = row != null;
        _renameHeader.Visible = row != null;
        _titleInput.Text = row?.Name ?? string.Empty;
        UpdateSave();
    }

    private void UpdateSave()
    {
        _save.Disabled = _state?.Pen == null || string.IsNullOrWhiteSpace(_titleInput.Text) ||
            _titleInput.Text.Length > PaperClipboardComponent.TitleLimit;
    }

    private void SaveTitle()
    {
        if (_selected is not { } target || _save.Disabled)
            return;

        Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.Rename, target, _titleInput.Text));
        SetRename(null);
    }
}
