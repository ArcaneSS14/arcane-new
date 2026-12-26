using Content.Arcane.Shared.Blob;
using Content.Trauma.Shared.Areas;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Arcane.Client.Blob;

public sealed partial class BlobVictoryCaptureOverlay : GridOverlay
{
    // The existing StrongBlobTile uses this same shield state.
    private static readonly SpriteSpecifier.Rsi BlobShield = new(new ResPath("/Textures/_Goobstation/Blob/Mobs/blob.rsi"), "blob_shield");

    private readonly IEntityManager _entities;
    private readonly SpriteSystem _sprites;
    private readonly TransformSystem _transform;
    private readonly SharedMapSystem _map;
    private readonly EntityLookupSystem _lookup;
    private readonly MapAreaSystem _areas;
    private readonly IGameTiming _timing;

    public BlobVictoryCaptureOverlay(IEntityManager entities)
    {
        _entities = entities;
        _sprites = entities.System<SpriteSystem>();
        _transform = entities.System<TransformSystem>();
        _map = entities.System<SharedMapSystem>();
        _lookup = entities.System<EntityLookupSystem>();
        _areas = entities.System<MapAreaSystem>();
        _timing = IoCManager.Resolve<IGameTiming>();
        ZIndex = (int) DrawDepth.BlobTiles;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var owner = Grid.Owner;
        if (args.MapId == MapId.Nullspace ||
            !_entities.TryGetComponent(owner, out BlobCapturedGridComponent? capture) || capture.Color.A == 0 ||
            !_entities.TryGetComponent(owner, out TransformComponent? xform) || xform.MapID != args.MapId ||
            !_entities.TryGetComponent(owner, out AreaGridComponent? areaGrid))
            return;

        Entity<AreaGridComponent?> areas = (owner, areaGrid);
        var bounds = _transform.GetInvWorldMatrix(xform).TransformBox(args.WorldBounds);
        var tiles = _map.GetLocalTilesIntersecting(owner, Grid.Comp, bounds);
        var texture = _sprites.GetFrame(BlobShield, _timing.CurTime);
        var handle = args.WorldHandle;
        handle.SetTransform(_transform.GetWorldMatrix(xform));

        while (tiles.MoveNext(out var tile))
        {
            if (tile.Tile.IsEmpty)
                continue;

            var local = _lookup.GetLocalBounds(tile, Grid.Comp.TileSize);
            // Areas already arrive through PVS; do not replicate or spawn a new entity per tile.
            if (_areas.GetArea(areas, local.Center) is not { } area || !_entities.HasComponent<StationAreaComponent>(area))
                continue;

            handle.DrawTextureRect(texture, local, capture.Color);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
