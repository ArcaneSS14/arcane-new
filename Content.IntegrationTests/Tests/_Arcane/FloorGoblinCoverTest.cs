using System.Numerics;
using Content.Goobstation.Shared.FloorGoblin;
using Content.IntegrationTests.Fixtures;
using Content.Shared.ActionBlocker;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class FloorGoblinCoverTest : GameTest
{
    [Test]
    public async Task MeleeProtectionFollowsFloorCover()
    {
        var map = await Pair.CreateTestMap();
        var definitions = Server.ResolveDependency<ITileDefinitionManager>();
        var covered = new Tile(definitions["FloorSteel"].TileId);
        var exposed = new Tile(definitions["Plating"].TileId);

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            maps.SetTile(map.Grid, Vector2i.Zero, covered);
            var position = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var goblin = SSpawnAtPosition("MobFloorGoblin", position);
            var attacker = SSpawnAtPosition("MobHuman", position);
            var blocker = Server.System<ActionBlockerSystem>();

            Assert.That(SEntMan.GetComponent<CrawlUnderFloorComponent>(goblin).Enabled, Is.True);
            Assert.That(blocker.CanAttack(attacker, goblin), Is.False);

            maps.SetTile(map.Grid, Vector2i.Zero, exposed);
            Assert.That(blocker.CanAttack(attacker, goblin), Is.True);

            maps.SetTile(map.Grid, Vector2i.Zero, covered);
            Assert.That(blocker.CanAttack(attacker, goblin), Is.False);
        });
    }
}
