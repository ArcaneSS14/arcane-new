using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Decals;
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
        EntityUid single = default, batch = default, atOrigin = default;
        EntityUid adjacentPositive = default, adjacentNegative = default;

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var decals = Server.System<DecalSystem>();
            var grid = map.Grid;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -34; x <= 20; x++)
            for (var y = 0; y <= 2; y++)
                tiles.Add((new Vector2i(x, y), map.Tile.Tile));
            maps.SetTiles(grid.Owner, grid.Comp, tiles);

            EntityUid Place(Vector2i at)
            {
                var coords = new EntityCoordinates(grid.Owner, (Vector2) at + new Vector2(0.25f));
                Assert.That(decals.TryAddDecal("line", coords, out var decal), Is.True);
                return decal;
            }

            single = Place(positive);
            batch = Place(negative);
            atOrigin = Place(origin);
            adjacentPositive = Place(positive + new Vector2i(0, 1));
            adjacentNegative = Place(negative + new Vector2i(0, 1));

            maps.SetTile(grid, positive, Tile.Empty);
            maps.SetTiles(grid.Owner, grid.Comp, [(negative, Tile.Empty)]);
            maps.SetTile(grid, origin, Tile.Empty);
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
            });
        });
    }
}
