using Content.Client.Stylesheets;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.Administration.UI;

/// <summary>
/// Adds an icon to a standard admin button without changing its input, command, or confirmation handling.
/// </summary>
public sealed class AdminActionIcon : PanelContainer
{
    private readonly TextureRect _icon;

    public AdminActionIcon()
    {
        AddStyleClass(StyleClass.PanelInsetDeep);
        HorizontalAlignment = HAlignment.Left;
        VerticalAlignment = VAlignment.Center;
        SetWidth = 42;
        SetHeight = 42;
        Margin = new Thickness(5, 0, 0, 0);
        MouseFilter = MouseFilterMode.Ignore;

        _icon = new TextureRect
        {
            CanShrink = true,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            Margin = new Thickness(5),
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_icon);
    }

    /// <summary>
    /// Path to a texture or RSI from the game.
    /// </summary>
    public string? Asset { get; set; }

    /// <summary>
    /// Optional RSI state. Only its first frame is used in the menu.
    /// </summary>
    public string? State { get; set; }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        if (Parent is not Button button)
            return;

        if (_icon.Texture == null && Asset is { } asset)
        {
            if (State is { } state)
            {
                var sprites = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();
                _icon.Texture = sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath(asset), state));
            }
            else if (IoCManager.Resolve<IResourceCache>().TryGetResource<TextureResource>(asset, out var texture))
            {
                _icon.Texture = texture.Texture;
            }
        }

        button.MinHeight = 54;
        button.HorizontalExpand = true;
        button.Label.HorizontalAlignment = HAlignment.Left;
        button.Label.Margin = new Thickness(58, 0, 8, 0);
    }
}
