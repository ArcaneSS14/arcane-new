using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Coordinates;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
// Arcane-Start
using Content.Goobstation.Server.SlaughterDemon;
using Content.Goobstation.Shared.SlaughterDemon;
// Arcane-End

namespace Content.IntegrationTests.Tests.Fluids
{
    [TestFixture]
    [TestOf(typeof(PuddleComponent))]
    public sealed class PuddleTest : GameTest
    {
        // Arcane-Start
        [TestCase("Blood", true)]
        [TestCase("AmmoniaBlood", true)]
        [TestCase("InsectBlood", true)]
        [TestCase("CopperBlood", true)]
        [TestCase("ZombieBlood", true)]
        [TestCase("AlienBlood", true)]
        [TestCase("BlackBlood", true)]
        [TestCase("BloodChangeling", true)]
        [TestCase("Sap", true)]
        [TestCase("Water", false)]
        public async Task BloodCrawlExitChecksPuddle(string reagent, bool allowed)
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var coords = new EntityCoordinates(map.Grid, 0.01f, 0.01f);
                var demon = SSpawnAtPosition("PolymorphBloodCrawlJaunt", coords);
                var crawl = SEntMan.GetComponent<BloodCrawlComponent>(demon);
                Assert.That(crawl.IsCrawling, Is.True);
                var solution = new Solution(reagent, FixedPoint2.New(20));
                var tile = Server.System<SharedMapSystem>().GetTileRef(map.Grid.Owner, map.Grid.Comp, coords);
                Assert.That(Server.System<PuddleSystem>().TrySpillAt(tile, solution, out _, tileReact: false), Is.True);
                Assert.That(Server.System<BloodCrawlSystem>().IsStandingOnBlood((demon, crawl)), Is.EqualTo(allowed));
                var adjacent = SSpawnAtPosition("PolymorphBloodCrawlJaunt", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
                Assert.That(Server.System<BloodCrawlSystem>().IsStandingOnBlood(
                    (adjacent, SEntMan.GetComponent<BloodCrawlComponent>(adjacent))), Is.False);
            });
        }
        // Arcane-End

        [Test]
        public async Task TilePuddleTest()
        {
            var pair = Pair;
            var server = pair.Server;

            var testMap = await pair.CreateTestMap();

            var spillSystem = server.System<PuddleSystem>();

            await server.WaitAssertion(() =>
            {
                var solution = new Solution("Water", FixedPoint2.New(20));
                var tile = testMap.Tile;
                var gridUid = tile.GridUid;
                var (x, y) = tile.GridIndices;
                var coordinates = new EntityCoordinates(gridUid, x, y);

                Assert.That(spillSystem.TrySpillAt(coordinates, solution, out _), Is.True);
            });
        }

        [Test]
        public async Task SpaceNoPuddleTest()
        {
            var pair = Pair;
            var server = pair.Server;

            var testMap = await pair.CreateTestMap();
            var grid = testMap.Grid;

            var spillSystem = server.System<PuddleSystem>();
            var mapSystem = server.System<SharedMapSystem>();

            // Remove all tiles
            await server.WaitPost(() =>
            {
                var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
                var tileEnumerator = mapSystem.GetAllTiles(grid.Owner, grid.Comp);

                foreach (var tile in tileEnumerator)
                {
                    tiles.Add((tile.GridIndices, Tile.Empty));
                }

                mapSystem.SetTiles(grid, tiles);
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                var coordinates = grid.Owner.ToCoordinates();
                var solution = new Solution("Water", FixedPoint2.New(20));

                Assert.That(spillSystem.TrySpillAt(coordinates, solution, out _), Is.False);
            });
        }
    }
}
