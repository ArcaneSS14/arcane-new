using System.Globalization;
using System.Numerics;
using Content.Arcane.Shared.NoticeBoard;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Content.Shared.Paper;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.NoticeBoard;

public sealed partial class NoticeBoardWindow : FancyWindow
{
    private const int MaxPreviewLength = 240;
    private const float CardWidth = 246;
    private const float NoteTextWidth = CardWidth - 27; // Slip shadow (3 px) and horizontal padding (12 px each).

    private static readonly StyleBoxFlat Cork = new(Color.FromHex("#77502F"))
    {
        BorderColor = Color.FromHex("#48301F"),
        BorderThickness = new Thickness(3),
    };

    private static readonly StyleBoxFlat Shadow = new(Color.FromHex("#563923"));
    private static readonly StyleBoxFlat Paper = new(Color.FromHex("#F6ECD6"));
    private static readonly StyleBoxFlat PaperHover = new(Color.FromHex("#FFF7E5"));
    private static readonly StyleBoxFlat Pin = new(Color.FromHex("#C7333C"))
    {
        BorderColor = Color.FromHex("#84232C"),
        BorderThickness = new Thickness(1),
    };

    private static readonly Color Ink = Color.FromHex("#3A2719");

    [Dependency] private DynamicLocalizationManager _localization = default!;

    private readonly Label _hint = new() { StyleClasses = { "LabelSubText" } };
    private readonly GridContainer _grid = new() { Columns = 2 };
    private NoticeBoardEntry[] _entries = [];

    public event Action<NetEntity>? ReadRequested;
    public event Action<NetEntity>? TakeRequested;

    public NoticeBoardWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(584, 376);
        XamlChildren.Add(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            SeparationOverride = 8,
            Children =
            {
                _hint,
                new PanelContainer
                {
                    PanelOverride = Cork,
                    VerticalExpand = true,
                    Children =
                    {
                        new ScrollContainer
                        {
                            Margin = new Thickness(12),
                            HScrollEnabled = false,
                            Children = { _grid },
                        },
                    },
                },
            },
        });

        Redraw();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        Redraw();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    internal void SetEntries(NoticeBoardEntry[] entries)
    {
        _entries = entries;
        Redraw();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after) => Redraw();

    private void Redraw()
    {
        Title = Loc.GetString("arcane-notice-board-title");
        _hint.Text = Loc.GetString(_entries.Length == 0 ? "arcane-notice-board-empty" : "arcane-notice-board-hint");
        _grid.RemoveAllChildren();

        foreach (var entry in _entries)
            _grid.AddChild(CreateCard(entry));
    }

    private Control CreateCard(NoticeBoardEntry entry)
    {
        var title = new RichTextLabel
        {
            MaxWidth = NoteTextWidth,
            MaxHeight = 42,
            RectClipContent = true,
            MouseFilter = MouseFilterMode.Ignore,
        };
        title.SetMessage(WithInk(entry.Name, bold: true));

        var note = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(12, 8),
            SeparationOverride = 7,
            MouseFilter = MouseFilterMode.Ignore,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = Pin,
                    HorizontalAlignment = HAlignment.Center,
                    MinSize = new Vector2(9, 8),
                    MouseFilter = MouseFilterMode.Ignore,
                },
                title,
                new NoticePreview(entry.Item)
                {
                    MaxWidth = NoteTextWidth,
                    MinHeight = 112,
                    MaxHeight = 112,
                    RectClipContent = true,
                    MouseFilter = MouseFilterMode.Ignore,
                },
            },
        };

        Control slip;
        if (entry.Readable)
        {
            note.AddChild(new Label
            {
                Text = Loc.GetString("arcane-notice-board-read"),
                HorizontalAlignment = HAlignment.Right,
                FontColorOverride = Ink,
                MouseFilter = MouseFilterMode.Ignore,
            });
            var open = new ContainerButton
            {
                StyleBoxOverride = Paper,
                DefaultCursorShape = CursorShape.Hand,
                ToolTip = entry.Name,
                Children = { note },
            };
            open.OnMouseEntered += _ => open.StyleBoxOverride = PaperHover;
            open.OnMouseExited += _ => open.StyleBoxOverride = Paper;
            open.OnPressed += _ => ReadRequested?.Invoke(entry.Item);
            slip = open;
        }
        else
        {
            slip = new PanelContainer { PanelOverride = Paper, ToolTip = entry.Name, Children = { note } };
        }
        slip.MinHeight = 200;
        slip.Margin = new Thickness(0, 0, 3, 4);

        var take = new Button
        {
            Text = Loc.GetString("arcane-notice-board-take"),
            HorizontalAlignment = HAlignment.Right,
        };
        take.OnPressed += _ => TakeRequested?.Invoke(entry.Item);

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            MinWidth = CardWidth,
            MaxWidth = CardWidth,
            Margin = new Thickness(5),
            SeparationOverride = 5,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = Shadow,
                    Children = { slip },
                },
                take,
            },
        };
    }

    private static FormattedMessage WithInk(string text, bool bold = false)
    {
        var message = new FormattedMessage();
        message.PushColor(Ink);
        if (bold)
            message.PushTag(new MarkupNode("bold", default, null));
        message.AddText(text);
        if (bold)
            message.Pop();
        message.Pop();
        return message;
    }

    internal static string GetPreviewText(string? content)
    {
        if (string.IsNullOrEmpty(content))
            return string.Empty;

        // Like PaperWindow, allow malformed markup to remain readable. Only plain text is drawn on the card.
        var text = FormattedMessage.RemoveMarkupPermissive(content).Trim();
        if (text.Length <= MaxPreviewLength)
            return text;

        var end = MaxPreviewLength;
        // Don't retain a lone high surrogate if the limit cuts through a UTF-16 pair.
        if (text[end - 1] is >= '\uD800' and <= '\uDBFF')
            end--;

        return text.Substring(0, end).TrimEnd() + "…";
    }

    private sealed class NoticePreview(NetEntity item) : RichTextLabel
    {
        private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
        private string? _lastContent;

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);

            // The original paper is already replicated by the engine. A board snapshot carries no body text.
            var content = _entities.TryGetEntity(item, out var entity) &&
                _entities.TryGetComponent<PaperComponent>(entity, out var paper) ? paper.Content : null;
            if (ReferenceEquals(content, _lastContent))
                return;

            _lastContent = content;
            SetMessage(WithInk(GetPreviewText(content)));
        }
    }
}
