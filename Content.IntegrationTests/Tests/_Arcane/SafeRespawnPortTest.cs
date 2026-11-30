// Arcane-Start
#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Respawn;
using Content.Shared.Atmos;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class SafeRespawnPortTest : GameTest
{
    [Test]
    public async Task RandomSafePositionMatchesItsCollisionAndAtmosphereChecks()
    {
        var map = await Pair.CreateTestMap();
        var gridUid = map.GridCoords.EntityId;
        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var grid = SComp<MapGridComponent>(gridUid);
            var floor = maps.GetTileRef(gridUid, grid, map.GridCoords).Tile;
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(gridUid, grid, new Vector2i(x, y), floor);
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int)Gas.Oxygen] = 21.824779f;
            moles[(int)Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(
                SComp<TransformComponent>(gridUid).MapUid!.Value, false,
                new GasMixture(moles, Atmospherics.T20C));
            SSpawnAtPosition("VendingMachineSnack", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var grid = SComp<MapGridComponent>(gridUid);
            var mapUid = SComp<TransformComponent>(gridUid).MapUid!.Value;
            var atmos = Server.System<AtmosphereSystem>();
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int)Gas.Oxygen] = 21.824779f;
            moles[(int)Gas.Nitrogen] = 82.10312f;
            var normal = new GasMixture(moles, Atmospherics.T20C);
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                var mixture = atmos.GetTileMixture(gridUid, mapUid, new Vector2i(x, y), true);
                Assert.That(mixture, Is.Not.Null);
                if (!mixture!.Immutable)
                    mixture.CopyFrom(normal);
            }
            var turf = Server.System<TurfSystem>();
            Assert.That(turf.IsTileBlocked(maps.GetTileRef(gridUid, grid, map.GridCoords), CollisionGroup.MobMask), Is.True);
            Server.Resolve<IRobustRandom>().SetSeed(30150);
            for (var i = 0; i < 100; i++)
            {
                Assert.That(Server.System<SpecialRespawnSystem>().TryFindRandomTile(gridUid, mapUid, 30, out var coords), Is.True);
                var tile = maps.GetTileRef(gridUid, grid, coords);
                Assert.That(turf.IsSpace(tile), Is.False);
                Assert.That(turf.IsTileBlocked(tile, CollisionGroup.MobMask), Is.False);
                Assert.That(atmos.IsTileMixtureProbablySafe(gridUid, mapUid, tile.GridIndices), Is.True);
            }
        });
    }
}
// Arcane-End
