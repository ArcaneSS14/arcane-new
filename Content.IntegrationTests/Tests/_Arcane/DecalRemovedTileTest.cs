using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DecalRemovedTileTest : GameTest
{
    [Test]
    public async Task RemovingTilesPreservesDecalsOnAdjacentTiles()
    {
        var map = await Pair.CreateTestMap();
        var positive = new Vector2i(18, 1);
        var origin = new Vector2i(0, 0);
        var negative = new Vector2i(-33, 1);
        var chunkSize = SharedDecalSystem.ChunkSize;
        var positiveBoundary = new Vector2i(chunkSize, 0);
        var negativeBoundary = new Vector2i(-chunkSize, 0);
        var lattice = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Lattice"].TileId);
        EntityUid single = default, batch = default, atOrigin = default;
        EntityUid acrossPositiveBoundary = default, acrossNegativeBoundary = default, offsetAdjacent = default;
        EntityUid adjacentPositive = default, adjacentNegative = default;

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var decals = Server.System<DecalSystem>();
            var grid = map.Grid;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -34; x <= chunkSize; x++)
            for (var y = -1; y <= 2; y++)
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            maps.SetTiles(grid.Owner, grid.Comp, tiles);

            EntityUid Place(Vector2i at, float originOffset = 0.25f)
            {
                var coords = new EntityCoordinates(grid.Owner, (Vector2) at + new Vector2(originOffset));
                Assert.That(decals.TryAddDecal("line", coords, out var decal), Is.True);
                return decal;
            }

            single = Place(positive);
            batch = Place(negative);
            atOrigin = Place(origin);
            adjacentPositive = Place(positive + new Vector2i(0, 1));
            adjacentNegative = Place(negative + new Vector2i(0, 1));
            offsetAdjacent = Place(positive, 0.75f);

            // Crayons subtract half a tile from the click before storing the decal.
            acrossPositiveBoundary = Place(positiveBoundary, -0.25f);
            acrossNegativeBoundary = Place(negativeBoundary, -0.25f);

            maps.SetTile(grid, positive, Tile.Empty);
            maps.SetTiles(grid.Owner, grid.Comp, [(negative, Tile.Empty)]);
            maps.SetTile(grid, origin, Tile.Empty);

            // Unlike Tile.Empty, lattice does not detach the decal through the transform system.
            maps.SetTile(grid, positiveBoundary - new Vector2i(1, 1), lattice);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.EntityExists(single), Is.False);
                Assert.That(SEntMan.EntityExists(batch), Is.False);
                Assert.That(SEntMan.EntityExists(atOrigin), Is.False);
                Assert.That(SEntMan.EntityExists(adjacentPositive), Is.True);
                Assert.That(SEntMan.EntityExists(adjacentNegative), Is.True);
                Assert.That(SEntMan.EntityExists(offsetAdjacent), Is.True);
                Assert.That(SEntMan.EntityExists(acrossPositiveBoundary), Is.True);
                Assert.That(SEntMan.EntityExists(acrossNegativeBoundary), Is.True);
            });

            var maps = Server.System<SharedMapSystem>();
            maps.SetTiles(map.Grid.Owner, map.Grid.Comp, [(positiveBoundary, lattice), (negativeBoundary, lattice)]);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.EntityExists(acrossPositiveBoundary), Is.False);
                Assert.That(SEntMan.EntityExists(acrossNegativeBoundary), Is.False);
            });
        });
    }
}
