using System.Collections.Generic;
using Content.Client.IconSmoothing;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.IconSmooth;

[TestFixture]
public sealed class IconSmoothTest : GameTest
{
    private static readonly ProtoId<ContentTileDefinition> TileRef = "Plating";

    [SidedDependency(Side.Server)] private ITileDefinitionManager _tileDefMan = default!;
    [SidedDependency(Side.Client)] private IconSmoothSystem _iconSmooth = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _xform = default!;
    [SidedDependency(Side.Client)] private SpriteSystem _sprite = default!;

    private List<EntityUid> _spawned = new ();

    /// <summary>
    /// Every diagonal window with the window it is cut from. Plain glass is the control, its key was always in the mask.
    /// </summary>
    private static readonly (string Diagonal, string Window)[] DiagonalWindows =
    [
        ("WindowDiagonal", "Window"),
        ("ReinforcedWindowDiagonal", "ReinforcedWindow"),
        ("PlasmaWindowDiagonal", "PlasmaWindow"),
        ("ReinforcedPlasmaWindowDiagonal", "ReinforcedPlasmaWindow"),
        ("UraniumWindowDiagonal", "UraniumWindow"),
        ("ReinforcedUraniumWindowDiagonal", "ReinforcedUraniumWindow"),
        ("ShuttleWindowDiagonal", "ShuttleWindow"),
        ("PlastitaniumWindowDiagonal", "PlastitaniumWindow"),
    ];

    /// <summary>
    /// A diagonal window joins windows of its own kind on all three sides of its corner (south, south-east, east),
    /// and stays unjoined once one of those sides is empty.
    /// </summary>
    [Test]
    public async Task DiagonalWindowsJoinTheirOwnKind()
    {
        await Pair.CreateTestMap();
        await Pair.SyncTicks();

        var diagonals = new List<EntityUid>();
        var east = new List<EntityUid>();

        await Server.WaitPost(() =>
        {
            var grid = TestMap!.Grid;
            var plating = new Tile(_tileDefMan[TileRef].TileId);

            EntityUid Place(string proto, int x, int y)
            {
                var coordinates = new EntityCoordinates(grid, x + 0.5f, y + 0.5f);
                var uid = SEntMan.SpawnAttachedTo(proto, coordinates);
                Assert.That(SComp<TransformComponent>(uid).Coordinates, Is.EqualTo(coordinates), proto);
                _spawned.Add(uid);
                return uid;
            }

            // Keep the grid connected; only the windows are separated by an empty column.
            for (var x = 0; x < DiagonalWindows.Length * 3 - 1; x++)
            {
                _map.SetTile(grid, grid, new Vector2i(x, 0), plating);
                _map.SetTile(grid, grid, new Vector2i(x, 1), plating);
            }

            for (var i = 0; i < DiagonalWindows.Length; i++)
            {
                var (diagonal, window) = DiagonalWindows[i];
                var x = i * 3;

                diagonals.Add(Place(diagonal, x, 1));
                Place(window, x, 0);
                Place(window, x + 1, 0);
                east.Add(Place(window, x + 1, 1));
            }
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => AssertDiagonalStates(diagonals, "state1"));

        await Server.WaitPost(() =>
        {
            foreach (var uid in east)
            {
                SEntMan.DeleteEntity(uid);
            }
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => AssertDiagonalStates(diagonals, "state0"));

        await Server.WaitPost(DeleteAll);
        await Pair.RunUntilSynced();
    }

    [Test]
    public async Task MiningWallsJoinAcrossSmallGridChunks()
    {
        await Pair.CreateTestMap();
        await Pair.SyncTicks();

        EntityUid west = default;
        EntityUid east = default;
        Entity<MapGridComponent> grid = default;
        await Server.WaitPost(() =>
        {
            // Lavaland maps use 4x4 grid chunks, but the client smoothing cache uses 16x16.
            grid = _map.CreateGridEntity(TestMap!.MapId, new GridCreateOptions(ChunkSize: 4));
            var plating = new Tile(_tileDefMan[TileRef].TileId);
            _map.SetTile(grid, grid, new Vector2i(3, 0), plating);
            _map.SetTile(grid, grid, new Vector2i(4, 0), plating);
            west = SEntMan.SpawnAttachedTo("WallMining", new EntityCoordinates(grid, 3.5f, 0.5f));
            east = SEntMan.SpawnAttachedTo("WallMining", new EntityCoordinates(grid, 4.5f, 0.5f));
            Assert.That(SComp<TransformComponent>(west).Anchored, Is.True);
            Assert.That(SComp<TransformComponent>(east).Anchored, Is.True);
        });

        void AssertWestCorner(string state)
        {
            _iconSmooth.FrameUpdate(0f);
            var uid = Pair.ToClientUid(west);
            var sprite = CComp<SpriteComponent>(uid);
            Assert.That(_sprite.LayerMapTryGet((uid, sprite), "cornerSouthEast", out var layer, false), Is.True);
            Assert.That(sprite[layer].RsiState.Name, Is.EqualTo(state));
        }

        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => AssertWestCorner("mining4"));

        await Server.WaitPost(() => SEntMan.DeleteEntity(east));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            AssertWestCorner("mining0");
            var clientGrid = Pair.ToClientUid(grid.Owner);
            var cache = CComp<IconSmoothGridComponent>(clientGrid);
            Assert.That(_iconSmooth.GetCachedKeys((clientGrid, cache), new Vector2i(4, 0)), Is.Null);
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(grid.Owner));
        await Pair.RunUntilSynced();
    }

    private void AssertDiagonalStates(List<EntityUid> diagonals, string expected)
    {
        // Sprites are updated on frame updates, which integration tests don't run on their own.
        _iconSmooth.FrameUpdate(0f);

        for (var i = 0; i < diagonals.Count; i++)
        {
            var uid = Pair.ToClientUid(diagonals[i]);
            var sprite = CComp<SpriteComponent>(uid);
            var name = DiagonalWindows[i].Diagonal;

            Assert.That(_sprite.LayerMapTryGet((uid, sprite), "corner", out var layer, false), Is.True, $"{name} has no corner layer");
            Assert.That(CComp<TransformComponent>(uid).Coordinates,
                Is.EqualTo(new EntityCoordinates(TestMap!.CGridUid, i * 3 + 0.5f, 1.5f)), name);
            Assert.That(sprite[layer].RsiState.Name, Is.EqualTo(expected), name);
        }
    }

    /// <summary>
    /// Every pair of these keys is its own key set: 276 of them, more than a byte could index.
    /// </summary>
    private const int StressKeys = 24;

    [TestPrototypes]
    private const string StressPrototypes = @"
- type: entity
  id: IconSmoothStressBase
  abstract: true
  components:
  - type: Transform
    anchored: true
  - type: Sprite

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress0
  components:
  - type: IconSmooth
    key: stress0

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress1
  components:
  - type: IconSmooth
    key: stress1

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress2
  components:
  - type: IconSmooth
    key: stress2

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress3
  components:
  - type: IconSmooth
    key: stress3

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress4
  components:
  - type: IconSmooth
    key: stress4

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress5
  components:
  - type: IconSmooth
    key: stress5

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress6
  components:
  - type: IconSmooth
    key: stress6

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress7
  components:
  - type: IconSmooth
    key: stress7

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress8
  components:
  - type: IconSmooth
    key: stress8

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress9
  components:
  - type: IconSmooth
    key: stress9

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress10
  components:
  - type: IconSmooth
    key: stress10

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress11
  components:
  - type: IconSmooth
    key: stress11

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress12
  components:
  - type: IconSmooth
    key: stress12

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress13
  components:
  - type: IconSmooth
    key: stress13

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress14
  components:
  - type: IconSmooth
    key: stress14

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress15
  components:
  - type: IconSmooth
    key: stress15

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress16
  components:
  - type: IconSmooth
    key: stress16

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress17
  components:
  - type: IconSmooth
    key: stress17

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress18
  components:
  - type: IconSmooth
    key: stress18

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress19
  components:
  - type: IconSmooth
    key: stress19

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress20
  components:
  - type: IconSmooth
    key: stress20

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress21
  components:
  - type: IconSmooth
    key: stress21

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress22
  components:
  - type: IconSmooth
    key: stress22

- type: entity
  parent: IconSmoothStressBase
  id: IconSmoothStress23
  components:
  - type: IconSmooth
    key: stress23
";

    /// <summary>
    /// Fills the key cache with more different key sets than a byte index can tell apart, and checks that every tile
    /// still resolves to its own keys instead of one that wrapped around onto it.
    /// </summary>
    [Test]
    public async Task ManyKeySetsKeepTheirOwnCache()
    {
        await Pair.CreateTestMap();
        await Pair.SyncTicks();

        var pairs = new List<(int A, int B)>();
        for (var a = 0; a < StressKeys; a++)
        {
            for (var b = a + 1; b < StressKeys; b++)
            {
                pairs.Add((a, b));
            }
        }

        var side = (int) Math.Ceiling(Math.Sqrt(pairs.Count));
        Assert.That(pairs.Count, Is.GreaterThan(256));

        await Server.WaitPost(() =>
        {
            for (var i = 0; i < pairs.Count; i++)
            {
                var tile = new Vector2i(i % side, i / side);
                _map.SetTile(TestMap!.Grid, TestMap!.Grid, tile, new Tile(_tileDefMan[TileRef].TileId));

                var coords = new EntityCoordinates(TestMap!.Grid, tile.X + 0.5f, tile.Y + 0.5f);
                _spawned.Add(SEntMan.SpawnAtPosition($"IconSmoothStress{pairs[i].A}", coords));
                _spawned.Add(SEntMan.SpawnAtPosition($"IconSmoothStress{pairs[i].B}", coords));
            }
        });
        await Pair.RunUntilSynced();

        var grid = TestMap!.CGridUid;
        await Client.WaitAssertion(() =>
        {
            var cache = CComp<IconSmoothGridComponent>(grid);
            for (var i = 0; i < pairs.Count; i++)
            {
                var keys = _iconSmooth.GetCachedKeys((grid, cache), new Vector2i(i % side, i / side));
                Assert.That(keys, Is.EquivalentTo(new[] { $"stress{pairs[i].A}", $"stress{pairs[i].B}" }), $"Tile {i}");
            }

            Assert.That(_iconSmooth.CountTracked(), Is.EqualTo(pairs.Count));
        });

        await Server.WaitPost(DeleteAll);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(_iconSmooth.CountTracked(), Is.Zero);
        });
    }

    [Test]
    public async Task PreventIconSmoothCacheLeaks()
    {
        await Pair.CreateTestMap();
        await Pair.SyncTicks();

        await Server.WaitPost(() =>
        {
            var grid = TestMap!.Grid;
            var plating = new Tile(_tileDefMan[TileRef].TileId);
            for (var x = 0; x < 3; x++)
                _map.SetTile(grid, grid, new Vector2i(x, 0), plating);

            PlaceCacheEntities();
        });
        await Pair.RunUntilSynced();

        // Ensure client is aware of the entities and has cached them.
        await Client.WaitAssertion(() =>
        {
            ValidateCache(3);
        });

        // Disable and Re-Enable IconSmooth on all entities.
        await Client.WaitPost(() =>
        {
            SetEnabled(false);
        });
        await Client.WaitAssertion(() =>
        {
            ValidateCache(0);
        });
        await Client.WaitPost(() =>
        {
            SetEnabled(true);
        });
        await Client.WaitAssertion(() =>
        {
            ValidateCache(3);
        });

        // Anchor and then unanchor all entities.
        await Server.WaitPost(UnanchorAll);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            ValidateCache(0);
        });
        await Server.WaitPost(AnchorAll);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            ValidateCache(3);
        });

        // Delete and then respawn all entities.
        await Server.WaitPost(DeleteAll);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            ValidateCache(0);
        });
        await Server.WaitPost(PlaceCacheEntities);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            ValidateCache(3);
        });

        // Delete the grid.
        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(TestMap.Grid);
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(_iconSmooth.CountTracked(), Is.Zero));
    }

    private void ValidateCache(int occupiedTiles)
    {
        var gridUid = TestMap!.CGridUid;
        var grid = CComp<MapGridComponent>(gridUid);
        var cache = CComp<IconSmoothGridComponent>(gridUid);
        var clientMap = Client.System<SharedMapSystem>();

        // The cache counts occupied tiles, not calls to Spawn. Prototypes can spawn other entities.
        var expected = new Dictionary<Vector2i, HashSet<string>>();
        var entities = CEntMan.EntityQueryEnumerator<IconSmoothComponent, TransformComponent>();
        while (entities.MoveNext(out _, out var smooth, out var xform))
        {
            if (!smooth.Enabled || !xform.Anchored || xform.GridUid != gridUid)
                continue;

            var tile = clientMap.TileIndicesFor(gridUid, grid, xform.Coordinates);
            if (!expected.TryGetValue(tile, out var keys))
                expected.Add(tile, keys = new HashSet<string>());
            keys.Add(smooth.Key);
        }

        Assert.That(expected, Has.Count.EqualTo(occupiedTiles), "Occupied tiles in the fixture");

        foreach (var (tile, keys) in expected)
            Assert.That(_iconSmooth.GetCachedKeys((gridUid, cache), tile), Is.EquivalentTo(keys), $"Tile {tile}");

        var cached = 0;
        foreach (var chunk in cache.Chunks.Values)
        {
            foreach (var tile in chunk.Tiles)
            {
                if (tile != null)
                    cached++;
            }
        }

        Assert.That(cached, Is.EqualTo(expected.Count), "Cached tile count");
        Assert.That(_iconSmooth.CountTracked(), Is.EqualTo(expected.Count), "Global cache reference count");
    }

    private void UnanchorAll()
    {
        foreach (var uid in _spawned)
        {
            _xform.Unanchor(uid);
        }
    }

    private void AnchorAll()
    {
        foreach (var uid in _spawned)
        {
            _xform.AnchorEntity(uid);
        }
    }

    private void SetEnabled(bool enabled)
    {
        var iconEnumerator = CEntMan.EntityQueryEnumerator<IconSmoothComponent, TransformComponent>();
        while (iconEnumerator.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.GridUid == TestMap!.CGridUid)
                _iconSmooth.SetEnabled((uid, comp), enabled);
        }
    }

    private void PlaceCacheEntities()
    {
        // Two tiles share a key set; the third holds a different set.
        var grid = TestMap!.Grid;
        for (var x = 0; x < 2; x++)
        {
            var coordinates = new EntityCoordinates(grid, x + 0.5f, 0.5f);
            _spawned.Add(SEntMan.SpawnAttachedTo("IconSmoothStress0", coordinates));
            _spawned.Add(SEntMan.SpawnAttachedTo("IconSmoothStress1", coordinates));
        }

        _spawned.Add(SEntMan.SpawnAttachedTo("IconSmoothStress2", new EntityCoordinates(grid, 2.5f, 0.5f)));
    }

    private void DeleteAll()
    {
        foreach (var uid in _spawned)
        {
            SEntMan.DeleteEntity(uid);
        }
        _spawned.Clear();
    }
}
