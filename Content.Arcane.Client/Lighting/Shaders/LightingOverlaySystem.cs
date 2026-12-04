using Content.Arcane.Common.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Client.Lighting.Shaders;

public sealed partial class LightingOverlaySystem : EntitySystem
{
    internal const int QualityStrong = 2;
    internal const string LampShader = "LightGlow";
    private const string StrongLampShader = "LightGlowCore";

    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private LightingOverlay? _lightingOverlay;
    private LightingHighlightsOverlay? _lightingHighlightsOverlay;
    private GlowHaloOverlay? _glowHaloOverlay;
    private ShaderInstance _plainLamp = default!;
    private ShaderInstance _strongLamp = default!;
    private bool _strong;

    public override void Initialize()
    {
        base.Initialize();

        _plainLamp = _prototypeManager.Index<ShaderPrototype>(LampShader).Instance();
        _strongLamp = _prototypeManager.Index<ShaderPrototype>(StrongLampShader).Instance();
        Subs.CVar(_configuration, ArcaneCCVars.LightingShaderQuality, OnLightingQualityChanged, true);
        EntityManager.EntityInitialized += OnEntityInitialized;
        EntityManager.EntityDeleted += OnEntityDeleted;
        SubscribeLocalEvent<PointLightComponent, PointLightToggleEvent>(OnLightToggled);
        SubscribeLocalEvent<SpriteComponent, AppearanceChangeEvent>(OnSpriteAppearanceChanged);

        _lightingHighlightsOverlay = new LightingHighlightsOverlay();
        _overlayManager.AddOverlay(_lightingHighlightsOverlay);

        _lightingOverlay = new LightingOverlay(EntityManager, _prototypeManager);
        _overlayManager.AddOverlay(_lightingOverlay);

        _glowHaloOverlay = new GlowHaloOverlay();
        _overlayManager.AddOverlay(_glowHaloOverlay);
    }

    private void OnEntityInitialized(Entity<MetaDataComponent> entity)
    {
        if (!_strong || !TryComp<SpriteComponent>(entity, out var sprite))
            return;

        ApplyLampShader(sprite, _strongLamp);
        _glowHaloOverlay?.QueueSourceRefresh(entity, sprite);
    }

    private void OnEntityDeleted(Entity<MetaDataComponent> entity)
    {
        _glowHaloOverlay?.RemoveSource(entity);
    }

    private void OnLightToggled(EntityUid uid, PointLightComponent light, PointLightToggleEvent args)
    {
        RefreshLightSource(uid);
    }

    private void OnSpriteAppearanceChanged(EntityUid uid, SpriteComponent sprite, ref AppearanceChangeEvent args)
    {
        if (_strong)
            _glowHaloOverlay?.QueueSourceRefresh(uid, sprite);
    }

    private void RefreshLightSource(EntityUid uid)
    {
        if (_strong && TryComp<SpriteComponent>(uid, out var sprite))
            _glowHaloOverlay?.QueueSourceRefresh(uid, sprite);
    }

    private void OnLightingQualityChanged(int quality)
    {
        var strong = quality == QualityStrong;
        if (_strong == strong)
            return;

        _strong = strong;
        var shader = strong ? _strongLamp : _plainLamp;
        var query = AllEntityQuery<SpriteComponent>();
        while (query.MoveNext(out _, out var sprite))
            ApplyLampShader(sprite, shader);
    }

    private static void ApplyLampShader(SpriteComponent sprite, ShaderInstance shader)
    {
        var index = -1;
        foreach (var layer in sprite.AllLayers)
        {
            index++;
            if (layer is SpriteComponent.Layer { ShaderPrototype: { } prototype } && prototype == LampShader)
                sprite.LayerSetShader(index, shader, LampShader);
        }
    }

    public override void Shutdown()
    {
        EntityManager.EntityInitialized -= OnEntityInitialized;
        EntityManager.EntityDeleted -= OnEntityDeleted;
        base.Shutdown();

        if (_lightingHighlightsOverlay != null)
        {
            _overlayManager.RemoveOverlay(_lightingHighlightsOverlay);
            _lightingHighlightsOverlay.Dispose();
            _lightingHighlightsOverlay = null;
        }

        if (_lightingOverlay != null)
        {
            _overlayManager.RemoveOverlay(_lightingOverlay);
            _lightingOverlay.Dispose();
            _lightingOverlay = null;
        }

        if (_glowHaloOverlay != null)
        {
            _overlayManager.RemoveOverlay(_glowHaloOverlay);
            _glowHaloOverlay.Dispose();
            _glowHaloOverlay = null;
        }
    }
}
