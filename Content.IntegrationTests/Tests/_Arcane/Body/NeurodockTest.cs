using System.Linq;
using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Server.Medical;
using Content.Shared.Body;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Body;

[TestOf(typeof(NeurodockSystem))]
public sealed partial class NeurodockTest : GameTest
{
    private static readonly EntProtoId Shooting = "ShootingKnowledge";
    private readonly EntProtoId _testHeadBody = "TestArcaneNeurodockHeadBody";
    private readonly EntProtoId _testTorsoBody = "TestArcaneNeurodockTorsoBody";
    private readonly EntProtoId<OrganChipComponent> _positiveChip = "TestArcaneNeurodockPositiveChip";
    private readonly EntProtoId<OrganChipComponent> _medicalChip = "TestArcaneNeurodockMedicalChip";
    private readonly EntProtoId<OrganChipComponent> _otherChip = "TestArcaneNeurodockOtherChip";

    [TestPrototypes]
    private const string BodyPrototypes = """
- type: entity
  parent: [MobHuman]
  id: TestArcaneNeurodockHeadBody
  components:
  - type: NeurodockBody
    parent: Head

- type: entity
  parent: [MobHuman]
  id: TestArcaneNeurodockTorsoBody
  components:
  - type: NeurodockBody
    parent: Torso

- type: entity
  parent: [BaseArcaneSkillChip]
  id: TestArcaneNeurodockPositiveChip
  components:
  - type: OrganChip
    parents: [Neurodock]
  - type: SkillChipModifiers
    skills:
      ShootingKnowledge: 3

- type: entity
  parent: [BaseArcaneSkillChip]
  id: TestArcaneNeurodockMedicalChip
  components:
  - type: OrganChip
    parents: [Neurodock]
  - type: SkillChipModifiers
    debuffCategory: Medical
    skills:
      FirstAidKnowledge: 2
      ShootingKnowledge: -1

- type: entity
  parent: [BaseArcaneSkillChip]
  id: TestArcaneNeurodockOtherChip
  components:
  - type: OrganChip
    parents: [Neurodock]
  - type: SkillChipModifiers
    skills:
      ShieldKnowledge: 1
""";
    private static readonly EntProtoId<NeurodockComponent> Experimental = "OrganNeurodockExperimental";
    private static readonly EntProtoId<NeurodockComponent> Alien = "OrganNeurodockAbductor";
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly BodyPartSystem _parts = null!;
    [SidedDependency(Side.Server)] private readonly NeurodockSystem _docks = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly OrganChipSystem _chips = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;
    [SidedDependency(Side.Server)] private readonly SharedEmpSystem _emp = null!;

    private EntityUid Dock(EntityUid body) => _body.GetOrgan(body, NeurodockSystem.Category)!.Value;
    private OrganChipContainerComponent Chips(EntityUid dock) => SComp<OrganChipContainerComponent>(dock);
    private int Bonus(EntityUid body) => _knowledge.GetKnowledge(_knowledge.GetContainer(body)!.Value,
        Shooting)!.Value.Comp.TemporaryLevel;

    private int ChipBonus(EntityUid chip) => SComp<SkillChipModifiersComponent>(chip).Skills.GetValueOrDefault(Shooting);

    private EntityUid Install(EntityUid body, EntProtoId<OrganChipComponent> prototype)
    {
        _chips.InstallChip(body, prototype);
        return Chips(Dock(body)).Container.ContainedEntities.Single(chip =>
            SComp<MetaDataComponent>(chip).EntityPrototype!.ID == prototype.Id);
    }

    [Test]
    public async Task EverySkillChipTargetsOnlyTheDockAndHasNoIndependentEmpFailure()
    {
        await Server.WaitAssertion(() =>
        {
            var chips = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.Components.ContainsKey("SkillChipModifiers")).ToArray();
            Assert.That(chips, Is.Not.Empty);
            foreach (var prototype in chips)
            {
                var chip = (OrganChipComponent) prototype.Components["OrganChip"].Component;
                Assert.That(chip.Parents, Is.EqualTo(new[] { NeurodockSystem.Category }), prototype.ID);
                Assert.That(prototype.Components.ContainsKey("Cybernetics"), Is.False, prototype.ID);
            }
        });
    }

    [Test]
    public async Task ConfiguredHumanoidBodyGetsAnEmptyDockInItsAnatomicalPart()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var prototype in new[] { _testHeadBody, _testTorsoBody })
            {
                var body = SSpawn(prototype);
                var dock = Dock(body);
                var config = SComp<NeurodockBodyComponent>(body);
                var parent = _body.GetOrgan(body, config.Parent)!.Value;
                Assert.Multiple(() =>
                {
                    Assert.That(SComp<MetaDataComponent>(dock).EntityPrototype!.ID, Is.EqualTo(NeurodockSystem.Standard.Id), prototype.Id);
                    Assert.That(Chips(dock).Container.Count, Is.Zero, prototype.Id);
                    Assert.That(_parts.GetParentPart(dock), Is.EqualTo(parent), prototype.Id);
                    Assert.That(_parts.HasOrganSlot(parent, NeurodockSystem.Category), Is.True, prototype.Id);
                    Assert.That(_body.GetOrgans<NeurodockComponent>(body), Has.Count.EqualTo(1));
                    if (_knowledge.GetContainer(body) is { } knowledge)
                        Assert.That(SEntMan.HasComponent<OrganChipContainerComponent>(knowledge), Is.False);
                });
                SDel(body);
            }
        });
    }

    [Test]
    public async Task BodyWithoutOptInCannotReceiveADockEvenWithAnOrganSlot()
    {
        await Server.WaitAssertion(() =>
        {
            var unconfigured = new EntProtoId[] { "MobMonkey", "MobMouse", "MobDragon", "BorgChassisGeneric" }
                .FirstOrDefault(id => !SProtoMan.Index(id).Components.ContainsKey("NeurodockBody"));
            if (unconfigured.Id is not null)
            {
                var bareBody = SSpawn(unconfigured);
                Assert.That(_body.GetOrgan(bareBody, NeurodockSystem.Category), Is.Null);
            }

            var body = SSpawn(_testHeadBody);
            var dock = Dock(body);
            Assert.That(_body.RemoveOrgan(body, dock), Is.True);
            SEntMan.RemoveComponent<NeurodockBodyComponent>(body);
            Assert.That(_body.GetOrgan(body, NeurodockSystem.Category), Is.Null);
            var head = _body.GetOrgan(body, "Head")!.Value;
            Assert.That(_parts.HasOrganSlot(head, NeurodockSystem.Category), Is.True);
            Assert.That(_body.InsertOrgan(body, dock), Is.False);
        });
    }

    [Test]
    public async Task DocksHaveNoHealthOrScannerData()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>()
                         .Where(prototype => !prototype.Abstract && prototype.Components.ContainsKey("Neurodock"))
                         .Select(prototype => new EntProtoId<NeurodockComponent>(prototype.ID)))
            {
                var body = SSpawnAtPosition("MobAbductor", map.GridCoords);
                var dock = _docks.SetStartingDock(body, prototype)!.Value;
                Assert.That(SEntMan.HasComponent<DamageableComponent>(dock), Is.False);
                Assert.That(SEntMan.HasComponent<InternalChildOrganComponent>(dock), Is.False);
                Assert.That(SComp<OrganComponent>(dock).Internal, Is.True);
                // These are also the report printer's organ and body-part enumerations.
                Assert.That(_body.GetInternalOrgans(body).Select(o => o.Owner), Does.Not.Contain(dock));
                Assert.That(_body.GetExternalOrgans(body).Select(o => o.Owner), Does.Not.Contain(dock));
                var scanner = Server.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState((EntityUid?) body, null);
                Assert.That(scanner.Body!.Keys, Does.Not.Contain(NeurodockSystem.Category));
                var diagnostics = new HealthAnalyzerPopulateEvent { PartDiagnosticDamage = new() };
                SEntMan.EventBus.RaiseLocalEvent(body, ref diagnostics);
                Assert.That(diagnostics.PartDiagnosticDamage.Keys, Does.Not.Contain(dock));
            }
        });
    }

    [Test]
    public async Task ChipInsertionEnforcesTheConfiguredCapacity()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var capacity in new[] { 1, 4 })
            {
                var body = SSpawn(_testHeadBody);
                var container = Chips(Dock(body));
                container.Limit = capacity;
                for (var index = 0; index <= capacity; index++)
                {
                    var chip = SSpawn(null);
                    SEntMan.AddComponent<OrganChipComponent>(chip).Parents = [NeurodockSystem.Category];
                    Assert.That(_containers.Insert(chip, container.Container), Is.EqualTo(index < capacity),
                        $"Chip {index + 1} with capacity {capacity}");
                }

                Assert.That(container.Container.Count, Is.EqualTo(capacity));
                var installed = container.Container.ContainedEntities.First();
                Assert.That(_containers.Remove(installed, container.Container), Is.True);
                Assert.That(_containers.Insert(installed, container.Container), Is.True,
                    "Removing a chip must free capacity again.");
                Assert.That(container.Container.Count, Is.EqualTo(capacity));
            }
        });
    }
}
