using System.Numerics;
using Content.Arcane.Common.Ghost;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

/// <summary>
/// Renders once when a card is first drawn, then reuses that texture until the warp menu closes.
/// </summary>
internal sealed class GhostWarpPortraitView : Control
{
    private static readonly Vector2i RenderSize = new(64, 64);
    private readonly GhostWarpPortraitCache _cache;
    private readonly Control _viewport;
    private readonly NetEntity _netEntity;
    private readonly GhostWarpPortrait _portrait;
    private readonly bool _dead;
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private Texture? _fallback;
    private bool _requested;
    private bool _sourceReady;
    private EntityUid? _sprite;
    private EntityUid? _doll;

    public GhostWarpPortraitView(GhostWarpPortraitCache cache, Control viewport, NetEntity entity, GhostWarpPortrait portrait,
        Texture? fallback, bool dead)
    {
        _cache = cache;
        _viewport = viewport;
        _netEntity = entity;
        _portrait = portrait;
        _fallback = fallback;
        _dead = dead;
        MinSize = new Vector2(42);
        MaxSize = MinSize;
        VerticalAlignment = VAlignment.Center;
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_requested)
            return;

        if (!GlobalPixelRect.Intersects(_viewport.GlobalPixelRect))
        {
            // A card can scroll away between preparing its doll and capturing the texture.
            ReleaseSource();
            _requested = false;
            _sourceReady = false;
            return;
        }

        if (_sourceReady || _cache.Contains(_netEntity) || !_cache.TryPrepare())
            return;

        _sourceReady = true;
        if (_portrait.Humanoid is { } humanoid && _prototypes.TryIndex<SpeciesPrototype>(humanoid.Species, out var species))
        {
            var doll = _entities.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);
            _doll = doll;
            _sprite = doll;
            ApplyAppearance(doll, humanoid);
        }
        else if (_entities.TryGetEntity(_netEntity, out var entity) && _entities.HasComponent<SpriteComponent>(entity.Value))
        {
            _sprite = entity.Value;
        }
        else if (_portrait.Prototype is { } id && _prototypes.TryIndex<EntityPrototype>(id, out var proto))
        {
            _fallback = _entities.System<SpriteSystem>().GetPrototypeIcon(proto).Default;
        }
    }

    private void ApplyAppearance(EntityUid doll, GhostWarpHumanoidPortrait humanoid)
    {
        var visuals = _entities.System<SharedVisualBodySystem>();
        if (humanoid.EarsAboveHair)
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(humanoid.Species);
            profile.Appearance.EarsAboveHair = true;
            visuals.ApplyProfileTo(doll, profile);
        }

        var profiles = new Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>();
        var markings = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var organ in humanoid.Organs)
        {
            var category = new ProtoId<OrganCategoryPrototype>(organ.Category);
            profiles[category] = new OrganProfileData { Sex = (Sex) organ.Sex, SkinColor = organ.SkinColor, EyeColor = organ.EyeColor };
            var layers = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            foreach (var mark in organ.Markings)
            {
                var layer = (HumanoidVisualLayers) mark.Layer;
                if (!layers.TryGetValue(layer, out var list))
                    layers[layer] = list = new List<Marking>();
                list.Add(new Marking(mark.Id, mark.Colors) { IsChildMarking = mark.IsChild });
            }
            markings[category] = layers;
        }
        if (humanoid.HasCompleteOrganList)
        {
            var body = _entities.System<BodySystem>();
            foreach (var organ in body.GetOrgans<VisualOrganComponent>(doll))
            {
                if (body.GetCategory(organ.Owner) is { } category &&
                    !profiles.ContainsKey(category) &&
                    body.RemoveOrgan(doll, organ.Owner))
                    _entities.QueueDeleteEntity(organ.Owner);
            }
        }

        visuals.ApplyProfiles(doll, profiles);
        visuals.ApplyMarkings(doll, markings);

        // The template organ provides the layer key, not the appearance of an actual replacement.
        // Set the sprite after applying the profile, before equipped items hide any body layers.
        var bodyParts = _entities.System<BodySystem>();
        var sprites = _entities.System<SpriteSystem>();
        foreach (var organ in humanoid.Organs)
        {
            var category = new ProtoId<OrganCategoryPrototype>(organ.Category);
            if (organ.Sprite is not { } sprite ||
                !_entities.TryGetComponent<VisualOrganComponent>(bodyParts.GetOrgan(doll, category), out var visual) ||
                !sprites.LayerMapTryGet(doll, visual.Layer, out var layer, false))
                continue;

            sprites.LayerSetSprite(doll, layer, sprite);
            if (organ.Tint is { } tint)
                sprites.LayerSetColor(doll, layer, tint);
        }

        var inventory = _entities.System<InventorySystem>();
        if (!inventory.TryGetSlots(doll, out var slots))
            return;

        // The template order also equips dependent slots (e.g. suit storage) after their parents.
        foreach (var slot in slots)
        {
            if (!humanoid.Clothing.TryGetValue(slot.Name, out var id) || !_prototypes.TryIndex<EntityPrototype>(id, out _))
                continue;
            var item = _entities.SpawnEntity(id, MapCoordinates.Nullspace);
            if (!inventory.TryEquip(doll, item, slot.Name, silent: true, force: true))
                _entities.QueueDeleteEntity(item);
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (!GlobalPixelRect.Intersects(_viewport.GlobalPixelRect))
            return;

        _requested = true;
        // Leave the cached pixels transparent so changing UI themes also changes existing portrait backgrounds.
        handle.DrawRect(PixelSizeBox, GhostWarpPalettes.Resolve(this).Primary.BackgroundDark);
        if (_cache.TryGet(_netEntity, out var texture))
            handle.DrawTextureRect(texture.Texture, PixelSizeBox);
        else if (_fallback != null)
        {
            var size = new Vector2(22 * UIScale);
            handle.DrawTextureRect(_fallback, UIBox2.FromDimensions((PixelSize - size) / 2, size));
        }
    }

    protected override void PreRenderChildren(ref ControlRenderArguments args)
    {
        if (!_requested || !GlobalPixelRect.Intersects(_viewport.GlobalPixelRect) || _cache.Contains(_netEntity) ||
            _sprite is not { } source || !_entities.TryGetComponent<SpriteComponent>(source, out var sprite) || !_cache.TryCapture())
            return;

        var renderHandle = args.Handle;
        var handle = renderHandle.DrawingHandleScreen;
        var texture = _clyde.CreateRenderTarget(RenderSize, RenderTargetColorFormat.Rgba8Srgb,
            new TextureSampleParameters { Filter = false }, name: nameof(GhostWarpPortraitView));
        var transform = handle.GetTransform();
        // Clear the offscreen target without clipping based on the outer scroller's screen coordinates.
        renderHandle.SetScissor(null);
        try
        {
            renderHandle.RenderInRenderTarget(texture, () =>
            {
                handle.SetTransform(Matrix3x2.Identity);
                handle.DrawEntity(source, new Vector2(32), new Vector2(1.35f), _doll == null ? null : Angle.Zero,
                    _dead && _doll != null ? new Angle(Math.PI / 2) : Angle.Zero,
                    overrideDirection: Direction.South, sprite: sprite);
            }, Color.Transparent);
            _cache.Add(_netEntity, texture);
        }
        catch
        {
            texture.Dispose();
            throw;
        }
        finally
        {
            renderHandle.SetScissor(args.ScissorBox);
            handle.SetTransform(transform);
            ReleaseSource();
        }
    }

    private void ReleaseSource()
    {
        if (_doll is { } doll)
            _entities.QueueDeleteEntity(doll);
        _doll = null;
        _sprite = null;
    }

    protected override void ExitedTree()
    {
        ReleaseSource();
        _requested = false;
        _sourceReady = false;
        base.ExitedTree();
    }
}

/// <summary>
/// Budget portrait creation separately from drawing the already-cached cards.
/// </summary>
internal sealed class GhostWarpPortraitCache
{
    private const int WorkPerFrame = 3;
    private int _prepareLeft;
    private int _captureLeft;
    private readonly Dictionary<NetEntity, IRenderTexture> _textures = new();

    public void BeginFrame() => _prepareLeft = _captureLeft = WorkPerFrame;
    public bool TryPrepare() => _prepareLeft > 0 && _prepareLeft-- > 0;
    public bool TryCapture() => _captureLeft > 0 && _captureLeft-- > 0;
    public bool Contains(NetEntity entity) => _textures.ContainsKey(entity);
    public bool TryGet(NetEntity entity, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IRenderTexture? texture) =>
        _textures.TryGetValue(entity, out texture);
    public void Add(NetEntity entity, IRenderTexture texture) => _textures.Add(entity, texture);

    public void Clear()
    {
        foreach (var texture in _textures.Values)
            texture.Dispose();
        _textures.Clear();
    }
}
