using Content.Shared.Guidebook;
using Content.Arcane.Shared.Photography;
using Content.Client.UserInterface.Controls;
using JetBrains.Annotations;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Arcane.Client.Photography;

[UsedImplicitly]
public sealed class ScenePhotoBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private TextureRect? _picture;
    private OwnedTexture? _texture;

    protected override void Open()
    {
        base.Open();

        var window = this.CreateWindow<FancyWindow>();
        window.Title = Loc.GetString("scene-photo-title");
        window.HelpGuidebookIds = new List<ProtoId<GuideEntryPrototype>> { new("ArcaneScenePhotography") };
        window.MinSize = new Vector2(306, 340);
        var content = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(10) };
        _picture = new TextureRect
        {
            MinSize = new Vector2(288, 288),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        content.AddChild(_picture);
        content.AddChild(ScenePhotoTexture.Disclaimer());
        window.ContentsContainer.AddChild(content);
        SendMessage(new ScenePhotoLoadMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is not ScenePhotoImageMessage image || _picture == null || !ScenePhotoRules.ValidImage(image.Pixels))
            return;

        var texture = ScenePhotoTexture.Create(image.Pixels);
        _picture.Texture = texture;
        _texture?.Dispose();
        _texture = texture;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_picture != null)
                _picture.Texture = null;
            _texture?.Dispose();
        }
        base.Dispose(disposing);
    }
}

public static class ScenePhotoTexture
{
    public static RichTextLabel Disclaimer()
    {
        var label = new RichTextLabel { MaxWidth = 300 };
        var message = new FormattedMessage();
        message.AddText(Loc.GetString("scene-photo-credit"));
        label.SetMessage(message, tagsAllowed: Array.Empty<Type>());
        return label;
    }

    public static OwnedTexture Create(byte[] pixels, int side = ScenePhotoRules.Side)
    {
        if (side is < 1 or > ScenePhotoRules.Side || pixels.Length != side * side * 3)
            throw new ArgumentException("Invalid photograph dimensions.", nameof(pixels));
        using var image = new Image<Rgba32>(side, side);
        for (var y = 0; y < side; y++)
        for (var x = 0; x < side; x++)
        {
            var i = (x + y * side) * 3;
            image[x, y] = new Rgba32(pixels[i], pixels[i + 1], pixels[i + 2]);
        }

        return IoCManager.Resolve<IClyde>().LoadTextureFromImage(image, nameof(ScenePhotoTexture));
    }
}
