using Content.Client.Graphics;
using Content.Shared.Light.Components; // Arcane
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components; // Arcane

namespace Content.Client.Light;

/// <summary>
/// Essentially handles blurring for content-side light overlays.
/// </summary>
public sealed partial class LightBlurOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.BeforeLighting;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IEntityManager _entManager = default!; // Arcane

    public const int ContentZIndex = TileEmissionOverlay.ContentZIndex + 1;

    private readonly OverlayResourceCache<CachedResources> _resources = new();

    public LightBlurOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = ContentZIndex;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null)
            return;

        // Arcane-Start: The default black target is unchanged when neither light producer can draw.
        if (!_entManager.HasComponent<MapLightComponent>(args.MapUid) &&
            _entManager.Count<TileEmissionComponent>() == 0)
            return;
        // Arcane-End

        var beforeOverlay = _overlay.GetOverlay<BeforeLightTargetOverlay>();
        var beforeLightRes = beforeOverlay.GetCachedForViewport(args.Viewport);
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());

        var size = beforeLightRes.EnlargedLightTarget.Size;

        if (res.BlurTarget?.Size != size)
        {
            res.BlurTarget?.Dispose(); // Arcane
            res.BlurTarget = _clyde
                .CreateRenderTarget(size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "enlarged-light-blur");
        }

        var target = beforeLightRes.EnlargedLightTarget;
        // Yeah that's all this does keep walkin.
        _clyde.BlurRenderTarget(args.Viewport, target, res.BlurTarget, args.Viewport.Eye, 14f * 5f);
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();

        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTarget? BlurTarget;

        public void Dispose()
        {
            BlurTarget?.Dispose();
        }
    }
}
