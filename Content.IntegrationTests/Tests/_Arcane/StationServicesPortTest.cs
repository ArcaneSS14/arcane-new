// Arcane-Start
#nullable enable
using System.Linq;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.GameTicking;
using Content.Arcane.Server.StationGoal;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class StationServicesPortTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    [TestPrototypes]
    private const string Prototypes = """
- type: floorCleaning
  id: TestArcaneFloorCleanup
  interval: 1
  warning: 1
  tags: [Trash, Cartridge]
  excludedTags: [Syringe]

- type: entity
  parent: Paper
  id: TestArcaneFloorTrash
  components:
  - type: Tag
    tags: [Trash]

- type: entity
  parent: BaseCartridge
  id: TestArcaneFloorCartridge

- type: entity
  parent: Syringe
  id: TestArcaneProtectedTrash
  components:
  - type: Tag
    tags: [Trash, Syringe]

- type: entity
  parent: ResearchAndDevelopmentServer
  id: TestArcaneAnchoredTrash
  components:
  - type: Tag
    tags: [Trash]

- type: entity
  parent: Paper
  id: TestArcaneRottenObject
  components:
  - type: Perishable
    molsPerSecondPerUnitMass: 0
  - type: Rotting
    totalRotTime: 601
    rotUpdateRate: 0.1
    dealDamage: false

- type: entity
  parent: TestArcaneRottenObject
  id: TestArcaneFrozenRottenObject
  components:
  - type: Temperature
    temperature: 270
    heatCapacity: 10000

- type: entity
  parent: MobHuman
  id: TestArcaneRottenHuman
  components:
  - type: MobState
    currentState: Dead
  - type: Rotting
    totalRotTime: 601
    rotUpdateRate: 0.1
    dealDamage: false
""";

    [Test]
    public async Task CleaningWarnsProtectsContainersAndCancelsOnDisableAndRoundEnd()
    {
        var map = await Pair.CreateTestMap();
        var cfg = Server.Resolve<IConfigurationManager>();
        var original = cfg.GetCVar(ArcaneCVars.AutoCleaningEnabled);
        var preset = cfg.GetCVar(ArcaneCVars.AutoCleaningPreset);
        var step = (int) Math.Ceiling(1.1 / SGameTiming.TickPeriod.TotalSeconds);
        EntityUid trash = default, cartridge = default, held = default, protectedItem = default, anchored = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(original, Is.False);
                Assert.That(cfg.GetCVar(ArcaneCVars.AutoVotingPresetHistory), Is.False);
                trash = SSpawnAtPosition("TestArcaneFloorTrash", map.GridCoords);
                cartridge = SSpawnAtPosition("TestArcaneFloorCartridge", map.GridCoords);
                held = SSpawnAtPosition("TestArcaneFloorTrash", map.GridCoords);
                protectedItem = SSpawnAtPosition("TestArcaneProtectedTrash", map.GridCoords);
                anchored = SSpawnAtPosition("TestArcaneAnchoredTrash", map.GridCoords);
                Assert.That(SComp<TransformComponent>(anchored).Anchored, Is.True);
                var bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
                Assert.That(Server.System<SharedContainerSystem>().Insert(held, SComp<StorageComponent>(bag).Container), Is.True);
                cfg.SetCVar(ArcaneCVars.AutoCleaningPreset, "TestArcaneFloorCleanup");
                cfg.SetCVar(ArcaneCVars.AutoCleaningEnabled, true);
                SEntMan.EventBus.RaiseEvent(EventSource.Local,
                    new GameRunLevelChangedEvent(GameRunLevel.PreRoundLobby, GameRunLevel.InRound));
            });
            await Pair.RunTicksSync(step);
            await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(trash), Is.True, "Warning must precede removal."));
            await Pair.RunTicksSync(step);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(trash), Is.False);
                Assert.That(SEntMan.EntityExists(cartridge), Is.False);
                Assert.That(SEntMan.EntityExists(held), Is.True);
                Assert.That(SEntMan.EntityExists(protectedItem), Is.True);
                Assert.That(SEntMan.EntityExists(anchored), Is.True);
                trash = SSpawnAtPosition("TestArcaneFloorTrash", map.GridCoords);
            });
            await Pair.RunTicksSync(step);
            await Server.WaitPost(() => cfg.SetCVar(ArcaneCVars.AutoCleaningEnabled, false));
            await Pair.RunTicksSync(step * 2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(trash), Is.True);
                cfg.SetCVar(ArcaneCVars.AutoCleaningEnabled, true);
            });
            await Pair.RunTicksSync(step);
            await Server.WaitPost(() => SEntMan.EventBus.RaiseEvent(EventSource.Local,
                new GameRunLevelChangedEvent(GameRunLevel.InRound, GameRunLevel.PostRound)));
            await Pair.RunTicksSync(step * 2);
            await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(trash), Is.True));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                cfg.SetCVar(ArcaneCVars.AutoCleaningEnabled, original);
                cfg.SetCVar(ArcaneCVars.AutoCleaningPreset, preset);
                SEntMan.EventBus.RaiseEvent(EventSource.Local,
                    new GameRunLevelChangedEvent(GameRunLevel.PostRound, Server.System<ServerGameTicker>().RunLevel));
            });
        }
    }

    [Test]
    public async Task RotExpiryRespectsHumanoidsColdAndAntiRotContainers()
    {
        var map = await Pair.CreateTestMap();
        EntityUid rotten = default, cold = default, stored = default, human = default;
        await Server.WaitAssertion(() =>
        {
            rotten = SSpawnAtPosition("TestArcaneRottenObject", map.GridCoords);
            cold = SSpawnAtPosition("TestArcaneFrozenRottenObject", map.GridCoords);
            stored = SSpawnAtPosition("TestArcaneRottenObject", map.GridCoords);
            human = SSpawnAtPosition("TestArcaneRottenHuman", map.GridCoords);
            Assert.That(SComp<MobStateComponent>(human).CurrentState, Is.EqualTo(MobState.Dead));
            Assert.That(SEntMan.HasComponent<RottingComponent>(human), Is.True);
            var bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            SEntMan.EnsureComponent<AntiRottingContainerComponent>(bag);
            Assert.That(Server.System<SharedContainerSystem>().Insert(stored, SComp<StorageComponent>(bag).Container), Is.True);
        });
        await Pair.RunTicksSync(70);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(rotten), Is.False);
            Assert.That(SEntMan.EntityExists(cold), Is.True);
            Assert.That(SEntMan.EntityExists(stored), Is.True);
            Assert.That(SEntMan.EntityExists(human), Is.True);
        });
    }

    [Test]
    public async Task WackyLawUsesStationRecipientsAndProducesStampedLockedPaper()
    {
        var a = await Pair.CreateTestMap();
        var b = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var station = SSpawnAtPosition(null, a.GridCoords);
            var other = SSpawnAtPosition(null, b.GridCoords);
            SEntMan.EnsureComponent<StationDataComponent>(station);
            SEntMan.EnsureComponent<StationDataComponent>(other);
            SEntMan.EnsureComponent<StationEventEligibleComponent>(station);
            var stations = Server.System<ServerStationSystem>();
            stations.AddGridToStation(station, a.GridCoords.EntityId);
            stations.AddGridToStation(other, b.GridCoords.EntityId);
            var ownFax = SSpawnAtPosition("FaxMachineCaptain", a.GridCoords);
            var foreignFax = SSpawnAtPosition("FaxMachineCaptain", b.GridCoords);
            var allFax = SSpawnAtPosition("FaxMachineCentcom", b.GridCoords);
            SComp<FaxMachineComponent>(ownFax).PrintingQueue.Clear();
            SComp<FaxMachineComponent>(foreignFax).PrintingQueue.Clear();
            SComp<FaxMachineComponent>(allFax).PrintingQueue.Clear();
            EntProtoId rule = "WackyCentComLaw";
            Assert.That(Server.System<ServerGameTicker>().StartGameRule(rule), Is.True);
            Assert.That(SComp<FaxMachineComponent>(ownFax).PrintingQueue.Count, Is.EqualTo(1));
            Assert.That(SComp<FaxMachineComponent>(foreignFax).PrintingQueue, Is.Empty);
            var printout = SComp<FaxMachineComponent>(allFax).PrintingQueue.Single();
            Assert.That(printout.Locked, Is.True);
            Assert.That(printout.StampedBy, Is.Not.Empty);
            Assert.That(printout.Content, Is.Not.Empty);
        });
    }

    [Test]
    public void ClearingPresetHistoryAlsoRemovesThePreviousRoundPenalty()
    {
        var history = new GamePresetHistory { Capacity = 8 };
        ProtoId<Content.Shared.GameTicking.Prototypes.GamePresetPrototype> preset = "Survival";
        history.Record(preset);
        Assert.That(history.GetWeight(preset, 0.5f, 0.5f), Is.LessThan(1f));
        history.Clear();
        Assert.That(history.GetWeight(preset, 0.5f, 0.5f), Is.EqualTo(1f));
    }
}
// Arcane-End
