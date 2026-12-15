using Content.Arcane.Shared.Forensics;
using Content.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Forensics;

public sealed class ArcaneForensicSpooferWindow : FancyWindow
{
    private readonly BoxContainer _entries = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3 };
    private readonly Button _read = new() { ToggleMode = true, HorizontalExpand = true };
    private readonly Button _apply = new() { ToggleMode = true, HorizontalExpand = true };
    private readonly LineEdit _note = new() { HorizontalExpand = true };
    private readonly Button _save = new();
    private readonly Label _empty = new();
    private int _selected;
    private bool _applying;

    public event Action<ForensicSpooferCommand>? Command;

    public ArcaneForensicSpooferWindow()
    {
        Title = Loc.GetString("arcane-forensic-spoof-title");
        SetSize = new Vector2(365, 375);
        MinSize = new Vector2(305, 245);

        var root = new BoxContainer { Margin = new Thickness(8), Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        ContentsContainer.AddChild(root);

        var modes = new BoxContainer { SeparationOverride = 4 };
        _read.Text = Loc.GetString("arcane-forensic-spoof-read");
        _apply.Text = Loc.GetString("arcane-forensic-spoof-apply");
        _read.OnPressed += _ => RequestMode(false);
        _apply.OnPressed += _ => RequestMode(true);
        modes.AddChild(_read);
        modes.AddChild(_apply);
        root.AddChild(modes);

        _empty.Text = Loc.GetString("arcane-forensic-spoof-empty");
        root.AddChild(_empty);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_entries);
        root.AddChild(scroll);

        var editor = new BoxContainer { SeparationOverride = 4 };
        _note.PlaceHolder = Loc.GetString("arcane-forensic-spoof-note");
        _note.Editable = false;
        _save.Text = Loc.GetString("arcane-forensic-spoof-save");
        _save.Disabled = true;
        _save.OnPressed += _ => SaveNote();
        _note.OnTextEntered += _ => SaveNote();
        _note.OnTextChanged += _ => UpdateSave();
        editor.AddChild(_note);
        editor.AddChild(_save);
        root.AddChild(editor);
    }

    private void UpdateSave()
        => _save.Disabled = _selected == 0 || _note.Text.Length > ForensicSpooferCommand.MaxNoteLength;

    private void RequestMode(bool applying)
    {
        _read.Pressed = !_applying;
        _apply.Pressed = _applying;
        if (_applying != applying)
            Command?.Invoke(new ForensicSpooferCommand(applying ? ForensicSpooferAction.Apply : ForensicSpooferAction.Read));
    }

    private void SaveNote()
    {
        if (_selected != 0 && _note.Text.Length <= ForensicSpooferCommand.MaxNoteLength)
            Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Rename, _selected, _note.Text));
    }

    public void Refresh(ForensicSpooferState state)
    {
        _applying = state.Applying;
        _read.Pressed = !state.Applying;
        _apply.Pressed = state.Applying;
        _empty.Visible = state.Slots.Length == 0;
        _entries.RemoveAllChildren();

        _selected = state.Selected;
        _note.Editable = _selected != 0;
        _note.Text = string.Empty;

        foreach (var slot in state.Slots)
        {
            var selected = slot.Number == state.Selected;
            var button = new Button
            {
                Text = slot.Note is { Length: > 0 } note
                    ? Loc.GetString("arcane-forensic-spoof-named-slot", ("note", note), ("slot", slot.Number))
                    : Loc.GetString(slot.Fiber ? "arcane-forensic-spoof-fiber" : "arcane-forensic-spoof-print",
                        ("slot", slot.Number)),
                ToggleMode = true,
                Pressed = selected,
            };
            button.OnPressed += _ =>
            {
                button.Pressed = slot.Number == _selected;
                if (!button.Pressed)
                    Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Select, slot.Number));
            };
            _entries.AddChild(button);

            if (selected)
                _note.Text = slot.Note ?? string.Empty;
        }

        UpdateSave();
    }
}
