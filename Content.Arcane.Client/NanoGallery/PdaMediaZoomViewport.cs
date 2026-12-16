using Content.Client._Arcane.PDA;
using Robust.Shared.Input;

namespace Content.Arcane.Client.NanoGallery;

/// <summary>A bounded, pannable preview used for both gallery originals and chat attachments.</summary>
internal sealed partial class PdaMediaZoomViewport : BoxContainer, IPdaThemeable
{
    private readonly ImageCanvas _canvas;
    private readonly Button _zoomOut = new() { Text = "−", SetSize = new Vector2(30, 26) };
    private readonly Button _zoomIn = new() { Text = "+", SetSize = new Vector2(30, 26) };
    private readonly ContainerButton _fit = new() { SetSize = new Vector2(30, 26) };
    private readonly TextureRect _fitIcon;

    public PdaMediaThumbnail Image => _canvas.Image;
    public BoxContainer Toolbar { get; }

    public PdaMediaZoomViewport(int height, bool embedToolbar = true)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        HorizontalExpand = true;
        _canvas = new ImageCanvas { SetHeight = height, HorizontalExpand = true };
        AddChild(_canvas);

        _fitIcon = new TextureRect
        {
            TexturePath = "/Textures/_Arcane/Interface/NanoChem/fit_screen.png",
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(16),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        _fit.AddChild(_fitIcon);
        Toolbar = new BoxContainer
        {
            SeparationOverride = 4,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        Toolbar.AddChild(_zoomOut);
        Toolbar.AddChild(_fit);
        Toolbar.AddChild(_zoomIn);
        if (embedToolbar)
            AddChild(Toolbar);

        _zoomOut.OnPressed += _ => _canvas.ZoomAtCenter(1f / 1.25f);
        _fit.OnPressed += _ => _canvas.Fit();
        _zoomIn.OnPressed += _ => _canvas.ZoomAtCenter(1.25f);
        _canvas.ZoomChanged += (atMin, atMax) =>
        {
            _zoomOut.Disabled = atMin;
            _zoomIn.Disabled = atMax;
        };
        RefreshLocalization();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (PdaInteriorTheme.TryGetAncestorPalette(this, out var palette))
            ApplyPdaTheme(palette);
    }

    public void ApplyPdaTheme(in PdaInteriorPalette palette)
    {
        var box = PdaInteriorTheme.CreateButtonStyleBox(palette, 4, 3);
        _zoomOut.StyleBoxOverride = _zoomIn.StyleBoxOverride = _fit.StyleBoxOverride = box;
        _zoomOut.Label.FontColorOverride = _zoomIn.Label.FontColorOverride = palette.Fg;
        _fitIcon.ModulateSelfOverride = palette.Fg;
    }

    public void RefreshLocalization()
    {
        _zoomOut.ToolTip = Loc.GetString("nano-gallery-zoom-out");
        _fit.ToolTip = Loc.GetString("nano-gallery-zoom-fit");
        _zoomIn.ToolTip = Loc.GetString("nano-gallery-zoom-in");
    }

    internal static Vector2 FitImage(Vector2 viewport, Vector2 image)
        => image * Math.Min(viewport.X / image.X, viewport.Y / image.Y);

    internal static Vector2 ClampPan(Vector2 viewport, Vector2 image, Vector2 pan)
    {
        var limit = Vector2.Max((image - viewport) * 0.5f, Vector2.Zero);
        return Vector2.Clamp(pan, -limit, limit);
    }

    private sealed class ImageCanvas : Control
    {
        private const float MinZoom = 0.64f;
        private const float MaxZoom = 4;
        private float _zoom = 1;
        private Vector2 _pan;
        private bool _dragging;

        public readonly PdaMediaThumbnail Image = new() { CanShrink = true, Stretch = TextureRect.StretchMode.Scale };

        public event Action<bool, bool>? ZoomChanged;

        public ImageCanvas()
        {
            RectClipContent = true;
            MouseFilter = MouseFilterMode.Stop;
            AddChild(Image);
        }

        public void ZoomAtCenter(float multiplier) => ZoomAt(Size * 0.5f, multiplier);

        public void Fit()
        {
            _zoom = 1;
            _pan = Vector2.Zero;
            UpdateZoom();
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            Image.Measure(availableSize);
            return Vector2.Zero;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var imageSize = Image.Texture is { } texture ? FitImage(finalSize, texture.Size) * _zoom : Vector2.Zero;
            _pan = ClampPan(finalSize, imageSize, _pan);
            Image.Arrange(UIBox2.FromDimensions((finalSize - imageSize) * 0.5f + _pan, imageSize));
            return finalSize;
        }

        protected override void MouseWheel(GUIMouseWheelEventArgs args)
        {
            if (args.Delta.Y == 0 || Image.Texture == null)
                return;

            ZoomAt(args.RelativePosition, args.Delta.Y > 0 ? 1.25f : 1f / 1.25f);
            args.Handle();
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick || Image.Texture == null)
                return;

            _dragging = true;
            UserInterfaceManager.ControlFocused = this;
            args.Handle();
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            if (args.Function != EngineKeyFunctions.UIClick || !_dragging)
                return;

            _dragging = false;
            args.Handle();
        }

        protected override void ControlFocusExited()
        {
            _dragging = false;
            base.ControlFocusExited();
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            if (!_dragging)
                return;

            _pan += args.Relative;
            InvalidateArrange();
        }

        private void ZoomAt(Vector2 point, float multiplier)
        {
            if (Image.Texture == null)
                return;

            var next = Math.Clamp(_zoom * multiplier, MinZoom, MaxZoom);
            var anchor = point - Size * 0.5f;
            _pan = anchor + (_pan - anchor) * (next / _zoom);
            _zoom = next;
            UpdateZoom();
        }

        private void UpdateZoom()
        {
            ZoomChanged?.Invoke(_zoom <= MinZoom, _zoom >= MaxZoom);
            InvalidateArrange();
        }
    }
}
