using System.Collections.Generic;
using Content.Arcane.Server.Doors;
using Content.Client.IconSmoothing;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Construction;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class MultiTileAirlockTest : GameTest
{
    [SidedDependency(Side.Server)] private SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _xform = default!;
    [SidedDependency(Side.Server)] private ITileDefinitionManager _tiles = default!;
    [SidedDependency(Side.Server)] private AirtightSystem _airtight = default!;
    [SidedDependency(Side.Server)] private AtmosphereSystem _atmos = default!;
    [SidedDependency(Side.Server)] private ConstructionSystem _construction = default!;
    [SidedDependency(Side.Client)] private IconSmoothSystem _smoothing = default!;

    private readonly record struct DoorCase(EntityUid Door, Vector2i Origin, Vector2i Direction, int Width);

    [Test]
    public async Task ExtraTilesBlockGasAndJoinWallsInEveryDirection()
    {
        await Pair.CreateTestMap();
        var doors = new List<DoorCase>();
        await Server.WaitAssertion(() =>
        {
            var grid = TestMap!.Grid;
            var floor = new Tile(_tiles["Plating"].TileId);
            for (var x = -12; x <= 12; x++)
            for (var y = -6; y <= 6; y++)
                _map.SetTile(grid, grid, new Vector2i(x, y), floor);

            Vector2i[] directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];
            for (var size = 0; size < 2; size++)
            for (var rotation = 0; rotation < directions.Length; rotation++)
            {
                var origin = new Vector2i(-9 + rotation * 6, -3 + size * 6);
                var prototype = size == 0 ? "DoubleGlassAirlock" : "TripleGlassAirlock";
                var uid = SEntMan.SpawnAttachedTo(prototype, new EntityCoordinates(grid, origin.X + 0.5f, origin.Y + 0.5f));
                _xform.Unanchor(uid);
                _xform.SetLocalRotationNoLerp(uid, Angle.FromDegrees(rotation * 90));
                Assert.That(_xform.AnchorEntity(uid), Is.True);
                doors.Add(new(uid, origin, directions[rotation], size + 2));
            }
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => AssertGasBlocked(doors, true));
        await Client.WaitAssertion(() => AssertDoorKeys(doors, true));

        await Server.WaitPost(() =>
        {
            foreach (var door in doors)
                _airtight.SetAirblocked((door.Door, SComp<AirtightComponent>(door.Door)), false);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => AssertGasBlocked(doors, false));
        await Client.WaitAssertion(() => AssertDoorKeys(doors, true));

        await Server.WaitPost(() =>
        {
            foreach (var door in doors)
                _airtight.SetAirblocked((door.Door, SComp<AirtightComponent>(door.Door)), true);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => AssertGasBlocked(doors, true));

        await Server.WaitPost(() =>
        {
            foreach (var door in doors)
                _xform.Unanchor(door.Door);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            foreach (var door in doors)
                Assert.That(SComp<MultiTileAirlockAirtightComponent>(door.Door).Phantoms, Is.Empty);
        });
        await Client.WaitAssertion(() => AssertDoorKeys(doors, false));

        await Server.WaitPost(() =>
        {
            foreach (var door in doors)
                Assert.That(_xform.AnchorEntity(door.Door), Is.True);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => AssertGasBlocked(doors, true));
        await Client.WaitAssertion(() => AssertDoorKeys(doors, true));

        await Server.WaitPost(() =>
        {
            foreach (var door in doors)
                SEntMan.DeleteEntity(door.Door);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => AssertGasBlocked(doors, false, false));
        await Client.WaitAssertion(() => AssertDoorKeys(doors, false));
    }

    private void AssertGasBlocked(List<DoorCase> doors, bool blocked, bool checkPhantoms = true)
    {
        foreach (var door in doors)
        {
            if (checkPhantoms)
                Assert.That(SComp<MultiTileAirlockAirtightComponent>(door.Door).Phantoms, Has.Count.EqualTo(door.Width - 1));
            for (var tile = 0; tile < door.Width; tile++)
                Assert.That(_atmos.IsTileAirBlocked(TestMap!.Grid, door.Origin + door.Direction * tile),
                    Is.EqualTo(blocked), $"Width {door.Width}, direction {door.Direction}, tile {tile}");
        }
    }

    private void AssertDoorKeys(List<DoorCase> doors, bool joined)
    {
        var grid = TestMap!.CGridUid;
        var cache = CComp<IconSmoothGridComponent>(grid);
        foreach (var door in doors)
        for (var tile = 0; tile < door.Width; tile++)
        {
            var keys = _smoothing.GetCachedKeys((grid, cache), door.Origin + door.Direction * tile);
            Assert.That(keys?.Contains("doors") ?? false, Is.EqualTo(joined),
                $"Width {door.Width}, direction {door.Direction}, tile {tile}");
        }
    }

    [Test]
    public async Task RebuildingKeepsTheAirlockAndAssemblyWidths()
    {
        await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            var grid = TestMap!.Grid;
            var floor = new Tile(_tiles["Plating"].TileId);
            for (var x = 0; x < 3; x++)
                _map.SetTile(grid, grid, new Vector2i(x, 0), floor);
        });
        foreach (var (prototype, assembly) in new[]
                 {
                     ("DoubleGlassAirlock", "DoubleGlassAirlockAssembly"),
                     ("TripleGlassAirlock", "TripleGlassAirlockAssembly"),
                     ("AirlockGlass", "AirlockAssembly"),
                 })
        {
            EntityUid current = default;
            await Server.WaitPost(() => current = SEntMan.SpawnAttachedTo(prototype, TestMap!.GridCoords));
            await Pair.RunUntilSynced();
            foreach (var node in new[] { "medSecurityUnfinished", "glassAirlock", "glassElectronics", "wired", "assembly", "wired", "glassElectronics", "glassAirlock" })
            {
                var expected = node is "medSecurityUnfinished" or "glassAirlock" ? prototype : assembly;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(_construction.ChangeNode(current, null, node, false), Is.True);
                    var entities = _map.GetAnchoredEntities(TestMap!.Grid, Vector2i.Zero);
                    EntityUid? found = null;
                    while (entities.MoveNext(out var uid))
                    {
                        if (SComp<MetaDataComponent>(uid.Value).EntityPrototype?.ID == expected)
                            found = uid;
                    }
                    Assert.That(found, Is.Not.Null, $"{prototype} at {node} should be {expected}");
                    current = found!.Value;
                });
                await Pair.RunUntilSynced();
            }
            await Server.WaitPost(() => SEntMan.DeleteEntity(current));
            await Pair.RunUntilSynced();
        }
    }
}
