using System.Linq;
using Content.Arcane.Server.Research;
using Content.IntegrationTests.Fixtures;

namespace Content.IntegrationTests.Tests._Arcane.Research;

public sealed class PeriodicResearchAnomalyTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  parent: ResearchAndDevelopmentServer
  id: TestArcaneResearchHazard
  components:
  - type: PeriodicAnomalySpawner
    interval: 1
    chance: 1
    anomalySpawnerPrototype: TestArcaneResearchHazardMarker

- type: entity
  parent: Paper
  id: TestArcaneResearchHazardMarker
""";

    [Test]
    public async Task AnchoringControlsRepeatedAttemptsAndDeletionStopsThem()
    {
        var map = await Pair.CreateTestMap();
        EntityUid server = default;
        await Server.WaitAssertion(() =>
        {
            server = SSpawnAtPosition("TestArcaneResearchHazard", map.GridCoords);
            Assert.That(Server.System<SharedTransformSystem>().Unanchor(server), Is.False);
        });
        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() => Assert.That(Markers(), Is.Zero));
        await Server.WaitAssertion(() => Assert.That(Server.System<SharedTransformSystem>().AnchorEntity(server), Is.True));
        await Pair.RunTicksSync(150);
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            count = Markers();
            Assert.That(count, Is.GreaterThan(0));
            Assert.That(Server.System<SharedTransformSystem>().Unanchor(server), Is.False);
        });
        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Markers(), Is.EqualTo(count));
            SEntMan.DeleteEntity(server);
        });
        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() => Assert.That(Markers(), Is.EqualTo(count)));
    }

    [Test]
    public async Task ProductionServerRetainsSourceChanceAndDelay()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var server = SSpawnAtPosition("ResearchAndDevelopmentServer", map.GridCoords);
            var hazard = SComp<PeriodicAnomalySpawnerComponent>(server);
            Assert.That(hazard.Interval, Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(hazard.Chance, Is.EqualTo(0.04f));
            Assert.That(hazard.AnomalySpawnerPrototype, Is.EqualTo(new EntProtoId("RandomAnomalySpawner")));
        });
    }

    private int Markers() => SEntMan.AllEntities<MetaDataComponent>()
        .Count(e => e.Comp.EntityPrototype?.ID == "TestArcaneResearchHazardMarker");
}
