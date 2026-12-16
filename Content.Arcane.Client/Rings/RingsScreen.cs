using Content.Arcane.Shared.Rings;
using System.Linq;
using Content.Client._Arcane.PDA;
using Content.Client.PDA;
using Content.Shared.CartridgeLoader;

namespace Content.Arcane.Client.Rings;

/// <summary>
/// One-column layout shared by portrait and landscape PDAs. Notes are plain labels, never markup.
/// </summary>
internal sealed class RingsScreen : ScrollContainer
{
    private static readonly Dictionary<RingsColor, Color> Palette = new()
    {
        [RingsColor.Gold] = Color.FromHex("#F7C450"),
        [RingsColor.Green] = Color.FromHex("#52DBA0"),
        [RingsColor.Blue] = Color.FromHex("#60B5FC"),
        [RingsColor.Violet] = Color.FromHex("#B592FF"),
        [RingsColor.Coral] = Color.FromHex("#FF847A"),
        [RingsColor.Silver] = Color.FromHex("#CBD4E4"),
    };

    private readonly Action<CartridgeMessageEvent> _send;
    private readonly BoxContainer _page = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        SeparationOverride = 8,
        Margin = new Thickness(8),
    };

    private readonly Texture _bell = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>()
        .Frame0(new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Misc/desk_bell.rsi"), "icon-bell"));

    private RingsUiState _state = new(true, new());
    private RingsEntry? _editing;

    internal RingsScreen(Action<CartridgeMessageEvent> send)
    {
        _send = send;
        HorizontalExpand = true;
        VerticalExpand = true;
        HScrollEnabled = false;
        AddChild(_page);
    }

    internal void Display(RingsUiState state)
    {
        _state = state;
        if (_editing != null && state.Entries.Contains(_editing))
            return;

        ShowList();
    }

    private void ShowList()
    {
        _editing = null;
        _page.RemoveAllChildren();
        _page.AddChild(new Label { Text = Loc.GetString("rings-list"), StyleClasses = { "LabelHeading" } });
        if (!_state.Enabled)
            _page.AddChild(new Label { Text = Loc.GetString("rings-muted") });

        if (_state.Entries.Count == 0)
        {
            _page.AddChild(new TextureRect
            {
                Texture = _bell,
                TextureScale = new Vector2(2),
                HorizontalAlignment = HAlignment.Center,
                Margin = new Thickness(0, 20, 0, 8),
            });
            var hint = new RichTextLabel { HorizontalExpand = true };
            hint.SetMessage(Loc.GetString("rings-hint"));
            _page.AddChild(hint);
            return;
        }

        foreach (var entry in _state.Entries)
        {
            var row = new Button { HorizontalExpand = true, MinHeight = 58, ToolTip = entry.Label() };
            row.OnPressed += _ => ShowEditor(entry);
            var contents = new BoxContainer { SeparationOverride = 8, HorizontalExpand = true };
            contents.AddChild(Accent(entry.Color));
            contents.AddChild(new TextureRect { Texture = _bell, VerticalAlignment = VAlignment.Center });
            var labels = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
            labels.AddChild(Title(entry));
            var status = !entry.Available
                ? Loc.GetString("rings-unavailable")
                : !entry.Enabled ? Loc.GetString("rings-off") : Loc.GetString("rings-on");
            labels.AddChild(new Label { Text = status, ClipText = true });
            contents.AddChild(labels);
            contents.AddChild(new Label { Text = "›", VerticalAlignment = VAlignment.Center });
            row.AddChild(contents);
            _page.AddChild(row);
        }

        ApplyTheme();
    }

    private static BoxContainer Title(RingsEntry entry)
    {
        // Keep the number visible even if a long personal note has to be clipped.
        var title = new BoxContainer { HorizontalExpand = true, SeparationOverride = 4 };
        title.AddChild(new Label
        {
            Text = entry.Note.Length > 0 ? entry.Note : Loc.GetString("rings-bell"),
            RectClipContent = true,
            MaxWidth = 240,
        });
        title.AddChild(new Label { Text = $"({entry.Number})" });
        return title;
    }

    private static PanelContainer Accent(RingsColor color)
    {
        return new PanelContainer
        {
            MinWidth = 5,
            PanelOverride = new StyleBoxFlat(Palette[color]),
            StyleClasses = { PdaInteriorTheme.SkipAutoThemeClass },
        };
    }

    private void ShowEditor(RingsEntry entry)
    {
        _editing = entry;
        _page.RemoveAllChildren();

        var header = new BoxContainer { SeparationOverride = 8 };
        var back = new Button { Text = Loc.GetString("rings-back") };
        back.OnPressed += _ => ShowList();
        header.AddChild(back);
        header.AddChild(Accent(entry.Color));
        header.AddChild(Title(entry));
        _page.AddChild(header);

        if (entry.Available)
            AddSettings(entry);
        else
            _page.AddChild(new Label { Text = Loc.GetString("rings-unavailable") });

        var unlink = new Button { Text = Loc.GetString("rings-unlink") };
        unlink.OnPressed += _ => _send(new RingsUnlinkMessage(entry.Id));
        unlink.AddStyleClass("negative");
        _page.AddChild(unlink);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        this.GetSelfAndLogicalAncestors().OfType<PdaMenu>().FirstOrDefault()?.ThemeProgramView();
    }

    private void AddSettings(RingsEntry entry)
    {
        _page.AddChild(new Label { Text = Loc.GetString("rings-note") });
        var note = new LineEdit
        {
            Text = entry.Note,
            PlaceHolder = Loc.GetString("rings-bell"),
            IsValid = text => text.Length <= RingsEntry.MaxNoteLength && !text.Any(char.IsControl),
        };
        _page.AddChild(note);

        _page.AddChild(new Label { Text = Loc.GetString("rings-color") });
        var palette = new BoxContainer { SeparationOverride = 4 };
        var selected = entry.Color;
        var group = new ButtonGroup();
        var marker = new Label
        {
            Text = "●",
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            FontColorOverride = Color.Black,
        };
        foreach (var color in Palette.Keys)
        {
            var choice = new Button
            {
                HorizontalExpand = true,
                ToggleMode = true,
                Group = group,
                Pressed = entry.Color == color,
                ToolTip = Loc.GetString($"rings-color-{color.ToString().ToLowerInvariant()}"),
                MinHeight = 32,
            };
            var chip = Accent(color);
            chip.MinHeight = 16;
            chip.Margin = new Thickness(1, 4);
            choice.AddChild(chip);
            if (selected == color)
                chip.AddChild(marker);

            choice.OnPressed += _ =>
            {
                selected = color;
                marker.Orphan();
                chip.AddChild(marker);
            };
            palette.AddChild(choice);
        }

        _page.AddChild(palette);
        _page.AddChild(new Label { Text = Loc.GetString("rings-sound") });
        var tone = new OptionButton();
        tone.AddItem(Loc.GetString("rings-sound-bell"), (int) RingsTone.Bell);
        tone.AddItem(Loc.GetString("rings-sound-pda"), (int) RingsTone.Pda);
        tone.SelectId((int) entry.Tone);
        tone.OnItemSelected += args => tone.SelectId(args.Id);
        _page.AddChild(tone);

        var enabled = new CheckBox { Text = Loc.GetString("rings-receive"), Pressed = entry.Enabled };
        _page.AddChild(enabled);
        var save = new Button { Text = Loc.GetString("rings-save") };
        save.OnPressed += _ =>
        {
            _editing = null;
            _send(new RingsEditMessage(entry.Id, note.Text, selected, (RingsTone) tone.SelectedId, enabled.Pressed));
        };
        _page.AddChild(save);
    }
}
