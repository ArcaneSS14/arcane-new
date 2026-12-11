using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.Administration.UI;

/// <summary>
/// Shows a transparent icon beside a native admin button label without intercepting input.
/// </summary>
public sealed class AdminActionIcon : TextureRect
{
    /// <summary>
    /// Path to a texture or an RSI in the game resources.
    /// </summary>
    public string? Asset { get; set; }

    /// <summary>
    /// Optional RSI state. The menu displays only its first frame.
    /// </summary>
    public string? State { get; set; }

    public AdminActionIcon()
    {
        HorizontalAlignment = HAlignment.Left;
        VerticalAlignment = VAlignment.Center;
        SetSize = new(28, 28);
        Margin = new Thickness(5, 0, 0, 0);
        Stretch = StretchMode.KeepAspectCentered;
        CanShrink = true;
        MouseFilter = MouseFilterMode.Ignore;
    }

    private (float Height, bool Expand, HAlignment Alignment, Thickness Margin)? _compactStyle;

    internal void ApplyStyle(Button button, bool showIcon)
    {
        _compactStyle ??= (button.MinHeight, button.HorizontalExpand, button.Label.HorizontalAlignment, button.Label.Margin);
        var compact = _compactStyle.Value;
        Visible = showIcon;
        if (!showIcon)
        {
            button.MinHeight = compact.Height;
            button.HorizontalExpand = compact.Expand;
            button.Label.HorizontalAlignment = compact.Alignment;
            button.Label.Margin = compact.Margin;
            return;
        }

        if (Texture == null && Asset is { } asset)
        {
            if (State is { } state)
            {
                var sprites = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();
                Texture = sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath(asset), state));
            }
            else if (IoCManager.Resolve<IResourceCache>().TryGetResource<TextureResource>(asset, out var texture))
            {
                Texture = texture.Texture;
            }
        }

        button.MinHeight = 36;
        button.HorizontalExpand = true;
        button.Label.HorizontalAlignment = HAlignment.Left;
        button.Label.Margin = new Thickness(38, 0, 5, 0);
    }
}
