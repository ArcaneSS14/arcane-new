using System.Numerics;
using Content.Arcane.Common.Ghost;
using Content.Client.Stylesheets.Palette;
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

/// <summary>Renders once when a card is first drawn, then reuses that texture until the warp menu closes.</summary>
internal sealed class GhostWarpPortraitView : Control
{
    private static readonly Vector2i RenderSize = new(64, 64);
    private readonly Dictionary<NetEntity, IRenderTexture> _cache;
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

    public GhostWarpPortraitView(Dictionary<NetEntity, IRenderTexture> cache, Control viewport, NetEntity entity, GhostWarpPortrait portrait,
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
        if (!_requested || _sourceReady || _cache.ContainsKey(_netEntity))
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
        visuals.ApplyProfiles(doll, profiles);
        visuals.ApplyMarkings(doll, markings);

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

    protected override void Draw(IRenderHandle renderHandle)
    {
        if (!GlobalPixelRect.Intersects(_viewport.GlobalPixelRect))
            return;

        var handle = renderHandle.DrawingHandleScreen;
        _requested = true;
        if (!_cache.TryGetValue(_netEntity, out var texture) && _sprite is { } source &&
            _entities.TryGetComponent<SpriteComponent>(source, out var sprite))
        {
            texture = _clyde.CreateRenderTarget(RenderSize, RenderTargetColorFormat.Rgba8Srgb,
                new TextureSampleParameters { Filter = false }, name: nameof(GhostWarpPortraitView));
            try
            {
                renderHandle.RenderInRenderTarget(texture, () =>
                {
                    // The surrounding scroller is clipped in screen coordinates, not portrait coordinates.
                    renderHandle.SetScissor(null);
                    handle.SetTransform(Matrix3x2.Identity);
                    handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, RenderSize), Palettes.Navy.BackgroundDark);
                    handle.DrawEntity(source, new Vector2(32), new Vector2(1.35f), _doll == null ? null : Angle.Zero,
                        _dead && _doll != null ? new Angle(Math.PI / 2) : Angle.Zero,
                        overrideDirection: Direction.South, sprite: sprite);
                }, null);
                _cache.Add(_netEntity, texture);
            }
            catch
            {
                texture.Dispose();
                throw;
            }
            finally
            {
                ReleaseSource();
            }
        }

        if (texture != null)
            handle.DrawTextureRect(texture.Texture, PixelSizeBox);
        else if (_fallback != null)
        {
            var size = new Vector2(22 * UIScale);
            handle.DrawTextureRect(_fallback, UIBox2.FromDimensions((PixelSize - size) / 2, size));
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
