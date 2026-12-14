using System.Globalization;
using Content.Shared.Guidebook;
using Content.Arcane.Shared.Photography;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using JetBrains.Annotations;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Arcane.Client.Photography;

[UsedImplicitly]
public sealed partial class ScenePhotoBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private DynamicLocalizationManager _localization = default!;
    private FancyWindow? _window;
    private RichTextLabel? _disclaimer;
    private TextureRect? _picture;
    private OwnedTexture? _texture;

    protected override void Open()
    {
        base.Open();

        var window = _window = this.CreateWindow<FancyWindow>();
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
        _disclaimer = ScenePhotoTexture.Disclaimer();
        content.AddChild(_disclaimer);
        window.ContentsContainer.AddChild(content);
        _localization.CultureChanged += OnCultureChanged;
        SendMessage(new ScenePhotoLoadMessage());
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after)
    {
        if (!IsOpened || _window == null || _disclaimer == null)
            return;

        _window.Title = Loc.GetString("scene-photo-title");
        ScenePhotoTexture.SetDisclaimer(_disclaimer);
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
            _localization.CultureChanged -= OnCultureChanged;
            _window = null;
            _disclaimer = null;
            if (_picture != null)
                _picture.Texture = null;
            _picture = null;
            _texture?.Dispose();
            _texture = null;
        }
        base.Dispose(disposing);
    }
}

public static class ScenePhotoTexture
{
    public static RichTextLabel Disclaimer()
    {
        var label = new RichTextLabel { MaxWidth = 300 };
        SetDisclaimer(label);
        return label;
    }

    internal static void SetDisclaimer(RichTextLabel label)
    {
        var message = new FormattedMessage();
        message.AddText(Loc.GetString("scene-photo-credit"));
        label.SetMessage(message, tagsAllowed: Array.Empty<Type>());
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
