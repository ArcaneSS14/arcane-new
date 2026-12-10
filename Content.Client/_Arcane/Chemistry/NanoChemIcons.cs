using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Material Icons used for NanoChem controls, not for reagent or machine sprites.
/// </summary>
internal static class NanoChemIcons
{
    private const string Root = "/Textures/_Arcane/Interface/NanoChem/";
    private static readonly Color Ink = Color.FromHex("#FFD08B");

    public static string Path(string name) => Root + name + ".png";

    public static TextureRect Glyph(string name, float size = 20, Color? color = null) => new()
    {
        TexturePath = Path(name),
        SetSize = new(size, size),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        HorizontalAlignment = Control.HAlignment.Center,
        VerticalAlignment = Control.VAlignment.Center,
        MouseFilter = Control.MouseFilterMode.Ignore,
        ModulateSelfOverride = color ?? Ink,
    };

    internal sealed class IconButton : ContainerButton
    {
        private readonly TextureRect _icon;
        private readonly Label? _label;

        public string? LabelText
        {
            set
            {
                if (_label != null)
                    _label.Text = value;
            }
        }

        public IconButton(string icon, string? tooltip = null, float size = 18, string? label = null)
        {
            AddStyleClass(StyleClassButton);
            ToolTip = tooltip;
            _icon = Glyph(icon, size);

            if (label == null)
                AddChild(_icon);
            else
            {
                _label = new Label { Text = label, VerticalAlignment = VAlignment.Center, MouseFilter = MouseFilterMode.Ignore };
                AddChild(new BoxContainer
                {
                    SeparationOverride = 4,
                    HorizontalAlignment = HAlignment.Center,
                    VerticalAlignment = VAlignment.Center,
                    MouseFilter = MouseFilterMode.Ignore,
                    Children =
                    {
                        _icon,
                        _label,
                    },
                });
            }
        }

        public void SetIcon(string name) => _icon.TexturePath = Path(name);

        public void SetIconSize(float size) => _icon.SetSize = new(size, size);

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            if (_icon != null)
                _icon.ModulateSelfOverride = DrawMode == DrawModeEnum.Disabled ? Color.FromHex("#8C8279") : Ink;
        }
    }
}
