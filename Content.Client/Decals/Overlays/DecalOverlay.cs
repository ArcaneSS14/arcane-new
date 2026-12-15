using System.Numerics;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Enumerators;
using Robust.Shared.Prototypes;
// Arcane-Start
using Robust.Shared.Log;
using Robust.Shared.Timing;
// Arcane-End

namespace Content.Client.Decals.Overlays;

// Trauma - completely rewrote decals to be entity based
public sealed class DecalOverlay : GridOverlay
{
    private readonly SpriteSystem _sprites;
    private readonly IEntityManager _entMan;
    private readonly IPrototypeManager _prototypeManager;
    private readonly ISawmill _log; // Arcane

    private readonly Dictionary<string, (Texture Texture, bool SnapCardinals)?> _cachedTextures = new(64); // Arcane-Edit: non-nullable cache > nullable cache with missing-prototype sentinel

    private readonly List<Decal> _decals = new();
    private readonly Dictionary<EntityUid, Dictionary<Vector2i, DecalRenderIndex>> _renderIndexes = new(); // Arcane

    public DecalOverlay(
        SpriteSystem sprites,
        IEntityManager entManager,
        // Arcane-Edit-Start: accept sawmill to warn once per missing decal prototype
        IPrototypeManager prototypeManager,
        ISawmill log)
        // Arcane-Edit-End
    {
        _sprites = sprites;
        _entMan = entManager;
        _prototypeManager = prototypeManager;
        _log = log; // Arcane
    }

    // Arcane-Start
    /// <summary>
    /// Clears cached decal textures and missing-prototype entries after a prototype reload.
    /// </summary>
    public void ClearCache()
    {
        _cachedTextures.Clear();
    }

    internal bool TryGetDecalTexture(string decalId, out (Texture Texture, bool SnapCardinals) cached)
    {
        if (!_cachedTextures.TryGetValue(decalId, out var entry))
        {
            if (!_prototypeManager.TryIndex<DecalPrototype>(decalId, out var decalProto))
            {
                _log.Warning($"Skipping decal with unknown prototype '{decalId}'.");
                _cachedTextures[decalId] = null;
                cached = default;
                return false;
            }

            entry = (_sprites.Frame0(decalProto.Sprite), decalProto.SnapCardinals);
            _cachedTextures[decalId] = entry;
        }

        if (entry is { } found)
        {
            cached = found;
            return true;
        }

        cached = default;
        return false;
    }
    // Arcane-End

    internal void OnGridShutdown(EntityUid grid) => _renderIndexes.Remove(grid); // Arcane

    // Arcane-Start: Release sparse caches even when their grid or chunk is not drawn.
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_renderIndexes.Count == 0)
            return;

        foreach (var (grid, gridIndexes) in _renderIndexes)
        {
            foreach (var (chunk, index) in gridIndexes)
            {
                if (!index.IsWorthRetaining)
                    gridIndexes.Remove(chunk);
            }

            if (gridIndexes.Count == 0)
                _renderIndexes.Remove(grid);
        }
    }
    // Arcane-End

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var owner = Grid.Owner;

        if (!_entMan.TryGetComponent(owner, out DecalGridComponent? decalGrid) ||
            !_entMan.TryGetComponent(owner, out TransformComponent? xform))
        {
            return;
        }

        if (xform.MapID != args.MapId)
            return;

        // Shouldn't need to clear cached textures unless the prototypes get reloaded.
        var handle = args.WorldHandle;
        var xformSystem = _entMan.System<TransformSystem>();
        var eyeAngle = args.Viewport.Eye?.Rotation ?? Angle.Zero;

        var bounds = args.WorldBounds.Enlarged(1f);
        var gridAABB = xformSystem.GetInvWorldMatrix(xform).TransformBox(bounds); // Arcane-Edit: Reuse the enlarged viewport bounds.
        var chunkEnumerator = new ChunkIndicesEnumerator(gridAABB, SharedDecalSystem.ChunkSize);
        _decals.Clear();
        _renderIndexes.TryGetValue(owner, out var gridIndex); // Arcane
        while (chunkEnumerator.MoveNext(out var index))
        {
            // Arcane-Edit-Start: Discard render indices for absent chunks
            if (!decalGrid.ChunkCollection.ChunkCollection.TryGetValue(index.Value, out var chunk))
            {
                gridIndex?.Remove(index.Value);
                continue;
            }
            // Arcane-Edit-End

            // Arcane-Edit-Start: Index large chunks and release sparse ones
            var origin = (Vector2) index.Value * SharedDecalSystem.ChunkSize;
            if (!DecalRenderIndex.WorthIndexing(chunk, origin, gridAABB))
            {
                // Retain the index when only the viewport changed.
                if (gridIndex != null && !DecalRenderIndex.IsDense(chunk))
                    gridIndex.Remove(index.Value);

                DecalRenderIndex.CollectUnindexed(chunk, gridAABB, _decals);
                continue;
            }

            if (gridIndex == null)
                _renderIndexes[owner] = gridIndex = new();

            if (!gridIndex.TryGetValue(index.Value, out var renderIndex))
                gridIndex[index.Value] = renderIndex = new();

            renderIndex.Collect(chunk, origin, gridAABB, _decals);
            // Arcane-Edit-End
        }

        if (_decals.Count == 0)
            return;

        _decals.Sort((x, y) =>
        {
            var zComp = x.ZIndex.CompareTo(y.ZIndex);

            if (zComp != 0)
                return zComp;

            return x.Ent.Owner.CompareTo(y.Ent.Owner);
        });

        var (_, worldRot, worldMatrix) = xformSystem.GetWorldPositionRotationMatrix(xform);
        handle.SetTransform(worldMatrix);

        foreach (var decal in _decals)
        {
            // Arcane-Edit-Start: cache missing prototypes and warn once instead of spamming Resolve stack traces every frame
            if (!TryGetDecalTexture(decal.Id, out var cache))
                continue;
            // Arcane-Edit-End

            var cardinal = Angle.Zero;

            if (cache.SnapCardinals)
            {
                var worldAngle = eyeAngle + worldRot;
                cardinal = worldAngle.GetCardinalDir().ToAngle();
            }

            var angle = decal.Angle - cardinal;

            if (angle.Equals(Angle.Zero))
                handle.DrawTexture(cache.Texture, decal.Coordinates, decal.Color);
            else
                handle.DrawTexture(cache.Texture, decal.Coordinates, angle, decal.Color);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
