using System.Globalization;
using Content.Arcane.Shared.Photography;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Content.Shared.Guidebook;
using JetBrains.Annotations;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

namespace Content.Arcane.Client.Photography;

[UsedImplicitly]
public sealed partial class ScenePhotoBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private const int LoadRetryIntervalMs = 500;
    private const int MaxLoadAttempts = 20;

    [Dependency] private DynamicLocalizationManager _localization = default!;
    private FancyWindow? _window;
    private RichTextLabel? _disclaimer;
    private TextureRect? _picture;
    private OwnedTexture? _texture;
    private CancellationTokenSource? _loadRetry;
    private int _loadAttempts;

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
        window.OnClose += StopLoadRetry;
        _localization.CultureChanged += OnCultureChanged;
        _loadAttempts = 0;
        _loadRetry = new CancellationTokenSource();
        Timer.SpawnRepeating(LoadRetryIntervalMs, RequestImage, _loadRetry.Token);
        RequestImage();
    }

    private void RequestImage()
    {
        if (!IsOpened || _texture != null || _loadAttempts >= MaxLoadAttempts)
        {
            StopLoadRetry();
            return;
        }

        _loadAttempts++;
        SendMessage(new ScenePhotoLoadMessage());
    }

    private void StopLoadRetry()
    {
        _loadRetry?.Cancel();
        _loadRetry?.Dispose();
        _loadRetry = null;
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

        StopLoadRetry();
        var texture = ScenePhotoTexture.Create(image.Pixels);
        _picture.Texture = texture;
        _texture?.Dispose();
        _texture = texture;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopLoadRetry();
            _localization.CultureChanged -= OnCultureChanged;
            if (_window != null)
                _window.OnClose -= StopLoadRetry;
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
