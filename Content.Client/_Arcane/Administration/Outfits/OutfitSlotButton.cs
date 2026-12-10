using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Administration.Outfits;

/// <summary>
/// An inventory-themed button with a prototype icon layered over the standard slot texture.
/// </summary>
public sealed class OutfitSlotButton : ContainerButton
{
    private readonly string _emptyTexture;
    private readonly TextureRect _background;

    public OutfitSlotButton(string emptyTexture, string filledTexture, Texture? icon)
    {
        _emptyTexture = icon == null ? "Slots/" + emptyTexture : filledTexture;
        MinSize = new(50, 50);
        MouseFilter = MouseFilterMode.Stop;
        _background = new TextureRect { Stretch = TextureRect.StretchMode.KeepAspectCentered, MouseFilter = MouseFilterMode.Ignore };
        AddChild(_background);
        if (icon != null)
        {
            AddChild(new TextureRect
            {
                Texture = icon,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Margin = new(7),
                MouseFilter = MouseFilterMode.Ignore,
            });
        }
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _background.Texture = Theme.ResolveTextureOrNull(_emptyTexture)?.Texture;
    }
}
