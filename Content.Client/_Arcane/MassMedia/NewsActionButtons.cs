using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.MassMedia;

/// <summary>
/// Keeps news actions on the same baseline while retaining the native button and confirmation styles.
/// </summary>
internal static class NewsActionButtons
{
    internal const int Height = 30;
    internal const int DeleteWidth = 132;
    internal const string Discuss = "/Textures/Interface/VerbIcons/bubbles.svg.192dpi.png";
    internal const string Delete = "/Textures/Interface/VerbIcons/delete_transparent.svg.192dpi.png";
    internal const string Create = "/Textures/Interface/VerbIcons/plus.svg.192dpi.png";
    internal const string Send = "/Textures/Interface/Nano/triangle_right.png";
    internal const string Lock = "/Textures/Interface/VerbIcons/lock.svg.192dpi.png";
    internal const string Unlock = "/Textures/Interface/VerbIcons/unlock.svg.192dpi.png";

    internal static Texture GetIcon(string path)
    {
        return IoCManager.Resolve<IResourceCache>().GetResource<TextureResource>(path).Texture;
    }

    internal static TextureRect AddIcon(Button button, string path, bool showText = true)
    {
        button.MinHeight = Height;
        var content = new BoxContainer
        {
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
            SeparationOverride = 6
        };
        var icon = new TextureRect
        {
            Texture = GetIcon(path),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = Control.VAlignment.Center
        };
        icon.SetSize = new(16, 16);

        button.Label.Orphan();
        content.AddChild(icon);
        button.Label.Visible = showText;
        content.AddChild(button.Label);

        button.AddChild(content);
        return icon;
    }
}
