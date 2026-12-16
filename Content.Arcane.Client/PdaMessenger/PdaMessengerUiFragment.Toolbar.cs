using Content.Arcane.Client.Chemistry;
using Content.Arcane.Shared.PdaMessenger;
using Content.Client._Arcane.PDA;

namespace Content.Arcane.Client.PdaMessenger;

public sealed partial class PdaMessengerUiFragment
{
    private readonly ToolbarGlyph _presenceGlyph = new();
    private readonly ToolbarGlyph _groupGlyph = new() { IsAdd = true };
    private readonly TextureRect _findGlyph = NanoChemIcons.Glyph("search", 17);
    private StyleBoxFlat? _toolbarNormal;
    private StyleBoxFlat? _toolbarHover;
    private Popup? _presencePopup;

    private void WireToolbarIcons()
    {
        AddGlyph(GroupButton, _groupGlyph);
        AddGlyph(FindButton, _findGlyph);
        AddGlyph(ChatMenuButton, _menuGlyph);
        AddGlyph(PresenceButton, _presenceGlyph);
        UpdatePresenceIcon(PdaMessengerPresence.Active);

        void AddGlyph(Button button, Control icon)
        {
            button.MinSize = new Vector2(26);
            button.AddChild(icon);
            button.OnMouseEntered += _ =>
            {
                if (!button.Disabled)
                    button.StyleBoxOverride = _toolbarHover;
            };
            button.OnMouseExited += _ => button.StyleBoxOverride = _toolbarNormal;
        }
    }

    private void ApplyToolbarTheme(in PdaInteriorPalette palette)
    {
        if (_rowNormalBox is not { } normal || _rowSelectedBox is not { } selected)
            return;

        _toolbarNormal = ToolbarBox(normal);
        _toolbarHover = ToolbarBox(selected);
        GroupButton.StyleBoxOverride = FindButton.StyleBoxOverride =
            ChatMenuButton.StyleBoxOverride = PresenceButton.StyleBoxOverride = _toolbarNormal;
        _groupGlyph.Ink = palette.Fg;
        _findGlyph.ModulateSelfOverride = palette.Fg;
        UpdatePresenceIcon(_state?.Self?.Presence ?? PdaMessengerPresence.Active);
    }

    private static StyleBoxFlat ToolbarBox(StyleBoxFlat source) => new()
    {
        BackgroundColor = source.BackgroundColor,
        BorderColor = source.BorderColor,
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = 4,
        ContentMarginRightOverride = 4,
        ContentMarginTopOverride = 3,
        ContentMarginBottomOverride = 3,
    };

    private void UpdatePresenceIcon(PdaMessengerPresence presence)
    {
        _presenceGlyph.Presence = presence;
        _presenceGlyph.Ink = PresenceInk(presence);
        PresenceButton.ToolTip = PresenceText(presence);
    }

    private Color PresenceInk(PdaMessengerPresence presence) => presence switch
    {
        PdaMessengerPresence.Active => OnlineColor,
        PdaMessengerPresence.DoNotDisturb => DangerColor,
        _ => WarningColor,
    };

    private void ShowPresence()
    {
        if (_presencePopup is { Visible: true })
        {
            ClosePopup();
            return;
        }

        if (Root is not { } root)
            return;

        const float width = 151;
        var list = CreatePopup(width);
        if (_popup is not { } popup)
            return;
        _presencePopup = popup;
        popup.OnPopupHide += () =>
        {
            if (_presencePopup == popup)
                _presencePopup = null;
            popup.Orphan();
        };

        foreach (var status in Enum.GetValues<PdaMessengerPresence>())
        {
            var button = new ContainerButton { HorizontalExpand = true };
            button.StyleBoxOverride = _state?.Self?.Presence == status ? _toolbarHover : _toolbarNormal;
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
            row.AddChild(new ToolbarGlyph { Presence = status, Ink = PresenceInk(status) });
            row.AddChild(new Label { Text = PresenceText(status), FontColorOverride = _palette.Fg, VerticalAlignment = VAlignment.Center });
            button.AddChild(row);
            button.OnPressed += _ =>
            {
                ClosePopup();
                OnAction?.Invoke(new PdaMessengerSetPresence(status));
            };
            list.AddChild(button);
        }

        root.ModalRoot.AddChild(popup);
        var anchor = PresenceButton.GlobalPosition + new Vector2(PresenceButton.Width - width, PresenceButton.Height + 2);
        popup.Open(UIBox2.FromDimensions(anchor, new Vector2(width, 0)));
    }

    private sealed class ToolbarGlyph : Control
    {
        public PdaMessengerPresence Presence { get; set; }
        public Color Ink { get; set; } = Color.White;
        public bool IsAdd { get; init; }

        public ToolbarGlyph()
        {
            MinSize = new Vector2(16);
            HorizontalAlignment = HAlignment.Center;
            VerticalAlignment = VAlignment.Center;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var center = (Vector2) PixelSize / 2f;
            void Bar(float x, float y, float width, float height) =>
                handle.DrawRect(UIBox2.FromDimensions(center + new Vector2(x, y) * UIScale,
                    new Vector2(width, height) * UIScale), Ink);
            if (IsAdd)
            {
                Bar(-5, -1, 10, 2);
                Bar(-1, -5, 2, 10);
                return;
            }

            // In addition to color, each presence has a distinct silhouette.
            if (Presence == PdaMessengerPresence.Active)
            {
                handle.DrawCircle(center, 4.5f * UIScale, Ink);
                return;
            }

            handle.DrawCircle(center, 5.5f * UIScale, Ink, filled: false);
            if (Presence == PdaMessengerPresence.DoNotDisturb)
            {
                Bar(-3, -1, 6, 2);
                return;
            }

            Bar(-0.5f, -3, 1, 4);
            Bar(0, 0, 3, 1);
        }
    }
}
