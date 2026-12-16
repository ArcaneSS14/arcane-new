using System.Globalization;
using Content.Arcane.Shared.Clipboard;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Robust.Client.ResourceManagement;
using Robust.Shared.Input;

namespace Content.Arcane.Client.Clipboard;

public sealed partial class PaperClipboardWindow : FancyWindow
{
    private const string ReadIcon = "/Textures/_Arcane/Interface/Paper/Clipboard/material_read.png";
    private const string WriteIcon = "/Textures/_Arcane/Interface/Paper/Clipboard/material_write.png";
    private const string SignIcon = "/Textures/_Arcane/Interface/Paper/Clipboard/material_sign.png";
    private const string RenameIcon = "/Textures/_Arcane/Interface/Paper/Clipboard/material_rename.png";
    private const string EjectIcon = "/Textures/Interface/VerbIcons/eject.svg.192dpi.png";

    private static readonly Color Ink = Color.FromHex("#2F241A");
    private static readonly Color Paper = Color.FromHex("#F5E9CE");
    private static readonly Color PaperAlternate = Color.FromHex("#EADBB8");
    private static readonly Color PenCream = Color.FromHex("#FFF0D5");
    private static readonly Color Board = Color.FromHex("#805734");
    private static readonly Color Frame = Color.FromHex("#533821");

    [Dependency] private DynamicLocalizationManager _locale = default!;
    [Dependency] private IResourceCache _resources = default!;

    private readonly RichTextLabel _pen = new() { HorizontalExpand = true };
    private readonly PaperGlyphButton _ejectPen;
    private readonly Label _heading = new() { FontColorOverride = PenCream, StyleClasses = { "LabelHeading" } };
    private readonly RichTextLabel _legend = new();
    private readonly ScrollContainer _scroll = new() { HorizontalExpand = true, VerticalExpand = true, HScrollEnabled = false };
    private readonly BoxContainer _documents = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3 };
    private readonly RichTextLabel _renameHeader = new();
    private readonly BoxContainer _rename = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4, Visible = false };
    private readonly LineEdit _titleInput = new() { HorizontalExpand = true };
    private readonly Button _save = new();
    private readonly Button _cancel = new();
    private readonly List<(NetEntity Paper, PaperClipboardAction Action, PaperGlyphButton Button)> _actionButtons = [];
    private PaperClipboardState? _state;
    private NetEntity? _selected;

    public event Action<PaperClipboardMessage>? Command;

    public PaperClipboardWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(510, 325);
        _ejectPen = new PaperGlyphButton(Texture(EjectIcon),
            () => Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.EjectPen)), FocusNext);

        var backing = new PanelContainer { PanelOverride = Surface(Board, Frame, 2) };
        XamlChildren.Add(backing);
        var layout = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, Margin = new Thickness(10) };
        backing.AddChild(layout);

        var penPanel = new PanelContainer { PanelOverride = Surface(Frame, Color.FromHex("#A3774E")) };
        var penRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8, Margin = new Thickness(7) };
        penRow.AddChild(_pen);
        penRow.AddChild(_ejectPen);
        penPanel.AddChild(penRow);
        layout.AddChild(penPanel);

        layout.AddChild(_heading);
        layout.AddChild(_legend);
        var tray = new PanelContainer { PanelOverride = Surface(Color.FromHex("#684627"), Color.FromHex("#A37854")), VerticalExpand = true };
        _documents.Margin = new Thickness(5);
        _scroll.Margin = new Thickness(3);
        _scroll.AddChild(_documents);
        tray.AddChild(_scroll);
        layout.AddChild(tray);

        _rename.AddChild(_titleInput);
        _rename.AddChild(_save);
        _rename.AddChild(_cancel);
        layout.AddChild(_renameHeader);
        layout.AddChild(_rename);

        OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.TextTabComplete || _titleInput.HasKeyboardFocus())
                return;

            FocusNext(null);
            args.Handle();
        };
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
            : Loc.GetString("paper-clipboard-no-pen"), PenCream);
        _legend.SetMessage(Loc.GetString("paper-clipboard-action-legend"), PenCream);
        _ejectPen.ToolTip = Loc.GetString(_state?.Pen == null ? "paper-clipboard-no-pen" : "paper-clipboard-eject-pen");
        _ejectPen.Disabled = _state?.Pen == null;
        _renameHeader.SetMessage(Loc.GetString("paper-clipboard-rename-hint", ("limit", PaperClipboardComponent.TitleLimit)), PenCream);
        _renameHeader.Visible = _selected != null;
        _titleInput.PlaceHolder = Loc.GetString("paper-clipboard-new-title");
        _save.Text = Loc.GetString("paper-clipboard-save");
        _cancel.Text = Loc.GetString("paper-clipboard-cancel");
        UpdateSave();
        var focused = _actionButtons.Find(entry => entry.Button.HasKeyboardFocus());
        _actionButtons.Clear();
        _documents.RemoveAllChildren();

        if (_state is not { Papers.Length: > 0 } state)
        {
            var hint = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(4) };
            hint.SetMessage(Loc.GetString("paper-clipboard-empty"), PenCream);
            _documents.AddChild(hint);
            return;
        }

        for (var index = 0; index < state.Papers.Length; index++)
        {
            var paper = state.Papers[index];
            var surface = index % 2 == 0 ? Paper : PaperAlternate;
            var panel = new PanelContainer
            {
                PanelOverride = Surface(surface, Color.FromHex("#CCB18B")),
                HorizontalExpand = true,
            };
            var row = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 8,
                Margin = new Thickness(6, 2),
            };

            row.AddChild(new Label
            {
                Text = paper.Name,
                ToolTip = paper.Name,
                FontColorOverride = Ink,
                ClipText = true,
                HorizontalExpand = true,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Pass,
            });

            var actions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 2 };
            actions.AddChild(ActionButton("paper-clipboard-read", ReadIcon, PaperClipboardAction.Read, paper, false));
            actions.AddChild(ActionButton("paper-clipboard-write", WriteIcon, PaperClipboardAction.Write, paper, state.Pen == null));
            actions.AddChild(ActionButton("paper-clipboard-sign", SignIcon, PaperClipboardAction.Sign, paper, state.Pen == null));
            actions.AddChild(ActionButton("paper-clipboard-rename", RenameIcon, PaperClipboardAction.Rename, paper, state.Pen == null));
            actions.AddChild(ActionButton("paper-clipboard-eject", EjectIcon, PaperClipboardAction.Eject, paper, false));
            row.AddChild(actions);
            panel.AddChild(row);
            _documents.AddChild(panel);
        }

        if (focused.Button is not null)
        {
            var restored = _actionButtons.Find(entry => entry.Paper == focused.Paper && entry.Action == focused.Action).Button;
            if (restored is { Disabled: false })
                restored.GrabKeyboardFocus();
        }
    }

    private PaperGlyphButton ActionButton(string key, string icon, PaperClipboardAction action, PaperClipboardRow paper, bool needsPen)
    {
        var notPaper = !paper.IsPaper && action != PaperClipboardAction.Eject;
        var title = Loc.GetString(key);
        var hint = notPaper ? "paper-clipboard-non-paper" : needsPen && action != PaperClipboardAction.Read ? "paper-clipboard-attach-first" : null;
        var button = new PaperGlyphButton(Texture(icon), () =>
        {
            if (action == PaperClipboardAction.Rename)
                SetRename(paper);
            else
                Send(action, paper);
        }, FocusNext)
        {
            ToolTip = hint is null ? title : Loc.GetString("paper-clipboard-disabled-action", ("action", title), ("reason", Loc.GetString(hint))),
            Disabled = hint is not null,
        };
        _actionButtons.Add((paper.Entity, action, button));
        return button;
    }

    private Texture Texture(string path) => _resources.GetResource<TextureResource>(new ResPath(path)).Texture;

    private static StyleBoxFlat Surface(Color fill, Color edge, float thickness = 1)
        => new(fill) { BorderColor = edge, BorderThickness = new Thickness(thickness) };

    private void FocusNext(PaperGlyphButton? current)
    {
        var options = new List<PaperGlyphButton>(_actionButtons.Count + 1);
        if (!_ejectPen.Disabled)
            options.Add(_ejectPen);
        foreach (var (_, _, button) in _actionButtons)
            if (!button.Disabled)
                options.Add(button);

        if (options.Count == 0)
            return;

        var next = options[(options.IndexOf(current!) + 1) % options.Count];
        if (next != _ejectPen)
        {
            var top = next.GlobalPosition.Y - _scroll.GlobalPosition.Y;
            if (top < 0)
                _scroll.VScroll += top;
            else if (top + next.Size.Y > _scroll.Size.Y)
                _scroll.VScroll += top + next.Size.Y - _scroll.Size.Y;
        }

        next.GrabKeyboardFocus();
    }

    private void Send(PaperClipboardAction action, PaperClipboardRow row)
        => Command?.Invoke(new PaperClipboardMessage(action, row.Entity));

    private void SetRename(PaperClipboardRow? row)
    {
        _selected = row?.Entity;
        _rename.Visible = row != null;
        _renameHeader.Visible = row != null;
        _titleInput.Text = row?.Name ?? string.Empty;
        if (row != null)
            _titleInput.GrabKeyboardFocus();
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

    private sealed class PaperGlyphButton : ContainerButton
    {
        public PaperGlyphButton(Texture texture, Action activate, Action<PaperGlyphButton> focusNext)
        {
            MinSize = new Vector2(27);
            SetSize = new Vector2(27);
            VerticalAlignment = VAlignment.Center;
            CanKeyboardFocus = true;
            KeyboardFocusOnClick = true;
            AddChild(new TextureRect
            {
                Texture = texture,
                SetSize = new Vector2(16),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
            OnPressed += _ => activate();
            OnKeyBindDown += args =>
            {
                if (args.Function == EngineKeyFunctions.TextTabComplete)
                {
                    focusNext(this);
                    args.Handle();
                }
                else if (args.Function == EngineKeyFunctions.TextSubmit && !Disabled && HasKeyboardFocus())
                {
                    activate();
                    args.Handle();
                }
            };
        }

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            UpdateStyle(HasKeyboardFocus());
        }

        protected override void KeyboardFocusEntered()
        {
            base.KeyboardFocusEntered();
            UpdateStyle(true);
        }

        protected override void KeyboardFocusExited()
        {
            base.KeyboardFocusExited();
            UpdateStyle(false);
        }

        private void UpdateStyle(bool focused)
        {
            var fill = DrawMode switch
            {
                DrawModeEnum.Disabled => Color.FromHex("#60564A"),
                DrawModeEnum.Pressed => Color.FromHex("#1E3D53"),
                DrawModeEnum.Hover => Color.FromHex("#447DA3"),
                _ => Color.FromHex("#2F5976"),
            };
            var border = focused && !Disabled ? Color.FromHex("#FFE7A0") : Color.FromHex("#D3BA96");
            StyleBoxOverride = Surface(fill, border, 2);
        }
    }

}
