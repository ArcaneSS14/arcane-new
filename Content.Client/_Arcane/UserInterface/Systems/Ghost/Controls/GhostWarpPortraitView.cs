using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Ghost;
using Content.Client.Clothing;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

/// <summary>
/// Renders visible cards on demand and reuses their textures while the snapshot appearance is unchanged.
/// </summary>
internal sealed class GhostWarpPortraitView : Control
{
    private static readonly TimeSpan SourceRetryInterval = TimeSpan.FromMilliseconds(250);
    private static readonly Vector2i RenderSize = new(64, 64);
    private readonly GhostWarpPortraitCache _cache;
    private readonly Control _viewport;
    private readonly NetEntity _netEntity;
    private readonly GhostWarpPortrait _portrait;
    private readonly bool _dead;
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private Texture? _fallback;
    private bool _requested;
    private bool _prototypeFallbackResolved;
    private TimeSpan _nextSourceAttempt;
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
            return;
        }

        if (_cache.Contains(_netEntity) || _sprite is { } source && _entities.HasComponent<SpriteComponent>(source) ||
            _timing.RealTime < _nextSourceAttempt || !_cache.TryPrepare())
            return;

        ReleaseSource();
        _nextSourceAttempt = _timing.RealTime + SourceRetryInterval;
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
        else if (!_prototypeFallbackResolved)
        {
            _prototypeFallbackResolved = true;
            if (_portrait.Prototype is { } id && _prototypes.TryIndex<EntityPrototype>(id, out var proto))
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

        var bodyParts = _entities.System<BodySystem>();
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
            // A foreign limb may have a sprite, but not the Arcana anatomy of the template limb.
            if (humanoid.Species == "Demon" &&
                bodyParts.GetOrgan(doll, category) is { } templateOrgan &&
                _entities.TryGetComponent<VisualOrganMarkingsComponent>(templateOrgan, out var template) &&
                template.ShapeLayer is { } shape && DemonLegShape.IsShapeLayer(shape) && organ.ShapeLayer != (byte) shape)
            {
                template.ShapeLayer = null;
                layers[shape] = new List<Marking>();
                visuals.SetOrganMarkings((templateOrgan, template), layers, template.MarkingsDisplacement);
            }
            markings[category] = layers;
        }
        var containers = _entities.System<SharedContainerSystem>();
        if (humanoid.HasCompleteOrganList &&
            containers.TryGetContainer(doll, BodyComponent.ContainerID, out var bodyContainer))
        {
            foreach (var organ in bodyParts.GetOrgans<VisualOrganComponent>(doll))
            {
                if (bodyParts.GetCategory(organ.Owner) is { } category &&
                    !profiles.ContainsKey(category) &&
                    containers.Remove(organ.Owner, bodyContainer, reparent: false))
                    _entities.QueueDeleteEntity(organ.Owner); // Keep the removed part's children attached until deletion.
            }
        }

        if (humanoid.Species == "Demon")
        {
            visuals.ApplyArcanaPreviewLegs(doll, humanoid.ArcanaLegs is { } form
                ? new ArcanaLegAppearance(form.Hoofed, form.LeftHoof, form.RightHoof)
                : null);
        }

        visuals.ApplyProfiles(doll, profiles);
        visuals.ApplyMarkings(doll, markings);

        // The template organ provides the layer key, not the appearance of an actual replacement.
        // Set the sprite after applying the profile, before equipped items hide any body layers.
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

        // Clothing displacement uses body sex, not the sex of individual replacement organs.
        _entities.EnsureComponent<HumanoidProfileComponent>(doll).Sex = (Sex) humanoid.BodySex;
        // The card can be captured in this frame, before the usual queued clothing update.
        if (humanoid.Species == "Demon")
            _entities.System<ClientClothingSystem>().RefreshHoofFit(doll);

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
            _cache.Add(_netEntity, texture, _portrait, _dead);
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
        _nextSourceAttempt = TimeSpan.Zero;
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
    private readonly Dictionary<NetEntity, CachedPortrait> _textures = new();

    private readonly record struct CachedPortrait(IRenderTexture Texture, GhostWarpPortrait Portrait, bool Dead);

    public void BeginFrame() => _prepareLeft = _captureLeft = WorkPerFrame;
    public bool TryPrepare() => _prepareLeft > 0 && _prepareLeft-- > 0;
    public bool TryCapture() => _captureLeft > 0 && _captureLeft-- > 0;
    public bool Contains(NetEntity entity) => _textures.ContainsKey(entity);
    public bool TryGet(NetEntity entity, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IRenderTexture? texture)
    {
        texture = _textures.TryGetValue(entity, out var cached) ? cached.Texture : null;
        return texture != null;
    }

    public void Add(NetEntity entity, IRenderTexture texture, GhostWarpPortrait portrait, bool dead) =>
        _textures.Add(entity, new CachedPortrait(texture, portrait, dead));

    /// <summary>
    /// Drops only changed or removed portraits when the server snapshot is replaced, not when cards are filtered.
    /// </summary>
    public void Reconcile(Dictionary<NetEntity, (GhostWarpPortrait Portrait, bool Dead)> current)
    {
        foreach (var (entity, cached) in _textures)
        {
            if (current.TryGetValue(entity, out var next) && cached.Dead == next.Dead &&
                SameAppearance(cached.Portrait, next.Portrait))
                continue;

            cached.Texture.Dispose();
            _textures.Remove(entity);
        }
    }

    private static bool SameAppearance(GhostWarpPortrait previous, GhostWarpPortrait current)
    {
        if (previous.Prototype != current.Prototype)
            return false;

        var oldBody = previous.Humanoid;
        var newBody = current.Humanoid;
        if (ReferenceEquals(oldBody, newBody))
            return true;

        // Wire snapshots allocate fresh collections, so record equality alone is not sufficient.
        if (oldBody == null || newBody == null || oldBody.Species != newBody.Species || oldBody.BodySex != newBody.BodySex ||
            oldBody.EarsAboveHair != newBody.EarsAboveHair || oldBody.HasCompleteOrganList != newBody.HasCompleteOrganList ||
            oldBody.ArcanaLegs != newBody.ArcanaLegs ||
            oldBody.Organs.Count != newBody.Organs.Count || oldBody.Clothing.Count != newBody.Clothing.Count)
            return false;

        foreach (var (slot, item) in oldBody.Clothing)
        {
            if (!newBody.Clothing.TryGetValue(slot, out var next) || next != item)
                return false;
        }

        for (var i = 0; i < oldBody.Organs.Count; i++)
        {
            var a = oldBody.Organs[i];
            var b = newBody.Organs[i];
            if (a.Category != b.Category || a.Sex != b.Sex || a.SkinColor != b.SkinColor ||
                a.EyeColor != b.EyeColor || !Equals(a.Sprite, b.Sprite) || a.Tint != b.Tint || a.ShapeLayer != b.ShapeLayer ||
                a.Markings.Count != b.Markings.Count)
                return false;

            for (var j = 0; j < a.Markings.Count; j++)
            {
                var oldMarking = a.Markings[j];
                var newMarking = b.Markings[j];
                if (oldMarking.Layer != newMarking.Layer || oldMarking.Id != newMarking.Id ||
                    oldMarking.IsChild != newMarking.IsChild || !oldMarking.Colors.SequenceEqual(newMarking.Colors))
                    return false;
            }
        }

        return true;
    }

    public void Clear()
    {
        foreach (var texture in _textures.Values)
            texture.Texture.Dispose();
        _textures.Clear();
    }
}
