using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Station.Systems;
using Content.Shared.Roles;
using Content.Trauma.Shared.Jobs;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    private readonly EntProtoId<NeurodockComponent> _testLoadoutDock = "TestArcaneLoadoutDock";
    private readonly EntProtoId<NeurodockComponent> _testReplacementDock = "TestArcaneReplacementDock";
    private readonly EntProtoId _testLoadoutBody = "TestArcaneNeurodockLoadoutBody";
    private const string TestJob = "TestArcaneNeurodockJob";

    [TestPrototypes]
    private const string LoadoutPrototypes = """
- type: entity
  parent: [OrganNeurodockStandard]
  id: TestArcaneLoadoutDock
  components:
  - type: OrganChipContainer
    limit: 3

- type: entity
  parent: [OrganNeurodockStandard]
  id: TestArcaneReplacementDock
  components:
  - type: OrganChipContainer
    limit: 1

- type: playTimeTracker
  id: TestArcaneNeurodockJobTracker

- type: job
  id: TestArcaneNeurodockJob
  name: job-name-passenger
  playTimeTracker: TestArcaneNeurodockJobTracker
  setPreference: false
  special:
  - !type:NeurodockSpecial
    prototype: TestArcaneLoadoutDock
  - !type:OrganChipsSpecial
    chips: [TestArcaneNeurodockPositiveChip, TestArcaneNeurodockMedicalChip, TestArcaneNeurodockOtherChip]

- type: entity
  parent: [TestArcaneNeurodockHeadBody]
  id: TestArcaneNeurodockLoadoutBody
  components:
  - type: SkillLoadout
    neurodock: TestArcaneLoadoutDock
    chips: [TestArcaneNeurodockPositiveChip, TestArcaneNeurodockMedicalChip, TestArcaneNeurodockOtherChip]
""";

    [Test]
    public async Task JobSpecialsInstallTheConfiguredDockBeforeStartingChips()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SSpawn(_testHeadBody);
            SEntMan.System<StationSpawningSystem>().DoJobSpecials(TestJob, body);
            Assert.That(SPrototype(Dock(body))!.ID, Is.EqualTo(_testLoadoutDock.Id));
            var expected = SProtoMan.Index<JobPrototype>(TestJob).Special.OfType<OrganChipsSpecial>().Single().Chips;
            Assert.That(Chips(Dock(body)).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                Is.EquivalentTo(expected.Select(chip => chip.Id)));
        });
    }

    [Test]
    public async Task SpawnProfileInitializesItsDockBeforeChips()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SSpawnAtPosition(_testLoadoutBody, map.GridCoords);
            var settings = SComp<SkillLoadoutComponent>(body);
            Assert.That(SPrototype(Dock(body))!.ID, Is.EqualTo(settings.Neurodock!.Value.Id));
            Assert.That(Chips(Dock(body)).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                Is.EquivalentTo(settings.Chips.Select(chip => chip.Id)));
        });
    }
}
