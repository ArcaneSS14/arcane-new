using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Administration.Outfits;

/// <summary>
/// An inventory-themed button with a prototype icon layered over the standard slot texture.
/// </summary>
public sealed class OutfitSlotButton : ContainerButton
{
    public const int SlotSize = 64;

    private static readonly StyleBoxEmpty EmptyButtonStyle = new();
    private readonly string _backgroundTexture;
    private readonly TextureRect _background;
    private readonly TextureRect? _highlight;

    public OutfitSlotButton(string emptyTexture, string filledTexture, Texture? icon)
    {
        _backgroundTexture = icon == null ? "Slots/" + emptyTexture : filledTexture;
        MinSize = new(SlotSize, SlotSize);
        StyleBoxOverride = EmptyButtonStyle;
        MouseFilter = MouseFilterMode.Stop;
        _background = new TextureRect { Stretch = TextureRect.StretchMode.KeepAspectCentered, MouseFilter = MouseFilterMode.Ignore };
        AddChild(_background);
        _highlight = new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
            Visible = false,
        };
        AddChild(_highlight);
        if (icon != null)
        {
            AddChild(new TextureRect
            {
                Texture = icon,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Margin = new(10),
                MouseFilter = MouseFilterMode.Ignore,
            });
        }
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _background.Texture = Theme.ResolveTextureOrNull(_backgroundTexture)?.Texture;
        if (_highlight != null)
            _highlight.Texture = Theme.ResolveTextureOrNull("slot_highlight")?.Texture;
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (_highlight != null)
            _highlight.Visible = !Disabled && IsHovered;
    }
}
