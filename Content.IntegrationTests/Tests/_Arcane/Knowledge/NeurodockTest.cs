using System.Linq;
using Content.Arcane.Shared.Body;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body;
using Content.Shared.Cloning;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed class NeurodockTest : GameTest
{
    private static readonly ProtoId<CloningSettingsPrototype> CloningPod = "CloningPod";
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId Standard = "OrganNeurodockStandard";
    private static readonly EntProtoId Experimental = "OrganNeurodockExperimental";
    private static readonly EntProtoId Shielded = "OrganNeurodockShielded";
    private static readonly EntProtoId Abductor = "OrganNeurodockAbductor";
    private static readonly EntProtoId Shooting = "ShootingKnowledge";
    private static readonly EntProtoId<OrganChipComponent> Chip = "SkillChipShootingT2";
    private static readonly ProtoId<OrganCategoryPrototype> Dock = "Neurodock";

    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly BodyPartSystem _parts = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;
    [SidedDependency(Side.Server)] private readonly OrganChipSystem _chips = null!;
    [SidedDependency(Side.Server)] private readonly SurgerySystem _surgery = null!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = null!;
    [SidedDependency(Side.Server)] private readonly SharedEmpSystem _emp = null!;
    [SidedDependency(Side.Server)] private readonly SharedCloningSystem _cloning = null!;

    private EntityUid FindDock(EntityUid body)
    {
        var dock = _body.GetOrgan(body, Dock);
        Assert.That(dock, Is.Not.Null);
        return dock!.Value;
    }

    [TestCase("MobHuman", "Head")]
    [TestCase("MobSlimePerson", "Torso")]
    [TestCase("MobIPC", "Torso")]
    public async Task StartingDockIsInTheCorrectPartAndInvisibleToScanners(string species, string partId)
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(species);
            var implant = FindDock(mob);
            var part = _body.GetOrgan(mob, new ProtoId<OrganCategoryPrototype>(partId))!.Value;
            Assert.That(_parts.GetOrgan(part, Dock), Is.EqualTo(implant));
            Assert.That(Server.ResolveDependency<ILocalizationManager>().HasString(SProtoMan.Index(Dock).NameLoc), Is.True);
            var existingSlot = new ProtoId<OrganCategoryPrototype>(species == "MobIPC" ? "IPCBrain" : "Brain");
            Assert.That(_parts.HasOrganSlot(part, existingSlot), Is.True,
                "Adding an implant socket must not replace the part's inherited anatomical slots.");
            Assert.That(SComp<MetaDataComponent>(implant).EntityPrototype!.ID, Is.EqualTo(Standard.Id));
            Assert.That(SComp<OrganChipContainerComponent>(implant).Limit, Is.EqualTo(2));
            Assert.That(SEntMan.HasComponent<DamageableComponent>(implant), Is.False);
            Assert.That(_body.GetInternalOrgans(mob).Any(organ => organ.Owner == implant), Is.False,
                "Both client and printed medical scanner reports use GetInternalOrgans.");
            Assert.That(_body.GetExternalOrgans(mob).Any(organ => organ.Owner == implant), Is.False,
                "An auxiliary implant is not tissue and must not enter limb damage or anatomical UI queries.");
            if (species == "MobSlimePerson")
                Assert.That(_knowledge.GetContainer(mob)?.Owner, Is.EqualTo(mob));
            SDel(mob);
        });
    }

    [TestCase("MobMonkey")]
    [TestCase("MobMouse")]
    [TestCase("PlayerBorgBattery")]
    public async Task NonHumanoidsDoNotSpawnWithANeuralDock(string species)
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(species);
            Assert.That(_body.GetOrgan(mob, Dock), Is.Null);
            if (species == "MobMonkey")
            {
                var looseDock = SSpawn(Standard);
                Assert.That(_body.InsertOrgan(mob, looseDock), Is.False);
                SDel(looseDock);
            }
            SDel(mob);
        });
    }

    [TestCase("MobHuman", "Head", "Head")]
    [TestCase("MobSlimePerson", "Torso", "Chest")]
    public async Task SurgerySwapsImplantsWithoutMovingTheirChips(string species, string partId, string operation)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawn(new EntProtoId(species), map.GridCoords);
            var surgeon = SSpawn(Human, map.GridCoords);
            var initial = FindDock(patient);
            var part = _body.GetOrgan(patient, new ProtoId<OrganCategoryPrototype>(partId))!.Value;
            _chips.InstallChip(patient, Chip);
            var installedChips = SComp<OrganChipContainerComponent>(initial).Container;
            Assert.That(installedChips.Count, Is.EqualTo(1));
            Assert.That(_knowledge.GetKnowledgeLevel(patient, Shooting), Is.EqualTo(2));

            void Step(string operationId, string stepId, EntityUid tool)
            {
                var surgery = _surgery.GetSingleton(new EntProtoId(operationId))!.Value;
                var step = _surgery.GetSingleton(new EntProtoId(stepId))!.Value;
                var ev = new SurgeryStepEvent(surgeon, patient, part, tool, surgery, step, false);
                SEntMan.EventBus.RaiseLocalEvent(step, ref ev);
                if (stepId == "SurgeryStepInsertNeurodock")
                    Assert.That(ev.Complete, Is.True);
            }

            var extractionTool = SSpawn(new EntProtoId("Hemostat"), map.GridCoords);
            Step("SurgeryRemoveNeurodock" + operation, "SurgeryStepRemoveOrgan", extractionTool);
            Assert.That(_body.GetOrgan(patient, Dock), Is.Null);
            Assert.That(installedChips.Count, Is.EqualTo(1));
            Assert.That(_knowledge.GetKnowledgeLevel(patient, Shooting), Is.Zero);

            var replacement = SSpawn(Experimental, map.GridCoords);
            Step("SurgeryInsertNeurodock" + operation, "SurgeryStepInsertNeurodock", replacement);
            Assert.That(FindDock(patient), Is.EqualTo(replacement));
            Assert.That(_knowledge.GetKnowledgeLevel(patient, Shooting), Is.Zero);

            Step("SurgeryRemoveNeurodock" + operation, "SurgeryStepRemoveOrgan", extractionTool);
            Step("SurgeryInsertNeurodock" + operation, "SurgeryStepInsertNeurodock", initial);
            Assert.That(FindDock(patient), Is.EqualTo(initial));
            Assert.That(installedChips.Count, Is.EqualTo(1));
            Assert.That(_knowledge.GetKnowledgeLevel(patient, Shooting), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task CloningCreatesAnEmptyStandardDockInsteadOfCopyingTheShieldedOne()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var original = SSpawn(Human, map.GridCoords);
            Assert.That(_chips.SetStartingNeurodock(original, Shielded), Is.True);
            _chips.InstallChip(original, Chip);
            var originalDock = FindDock(original);
            Assert.That(SComp<OrganChipContainerComponent>(originalDock).Container.Count, Is.EqualTo(1));

            Assert.That(_cloning.TryCloning(original, _transform.GetMapCoordinates(original), CloningPod, out var clone), Is.True);
            var fresh = FindDock(clone!.Value);
            Assert.That(fresh, Is.Not.EqualTo(originalDock));
            Assert.That(SComp<MetaDataComponent>(fresh).EntityPrototype!.ID, Is.EqualTo(Standard.Id));
            var contents = SComp<OrganChipContainerComponent>(fresh);
            Assert.That(contents.Limit, Is.EqualTo(2));
            Assert.That(contents.Container.Count, Is.Zero);
            Assert.That(SComp<OrganChipContainerComponent>(originalDock).Container.Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GammaErtSpawnsWithThreePhysicalChipsInItsShieldedDock()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            SSpawnAtPosition("RandomHumanoidSpawnerERTLeaderGammaAlert", map.GridCoords);
            var bodies = SEntMan.EntityQueryEnumerator<BodyComponent>();
            EntityUid? mob = null;
            while (bodies.MoveNext(out var candidate, out _))
            {
                if (_body.GetOrgan(candidate, Dock) is not { } dock ||
                    SComp<MetaDataComponent>(dock).EntityPrototype?.ID != Shielded.Id)
                    continue;
                Assert.That(mob, Is.Null, "Only the spawned ERT should own a shielded dock in this test.");
                mob = candidate;
                var chips = SComp<OrganChipContainerComponent>(dock);
                Assert.That(chips.Limit, Is.EqualTo(3));
                Assert.That(chips.Container.Count, Is.EqualTo(3));
            }
            Assert.That(mob, Is.Not.Null);
        });
    }

    [Test]
    public async Task AreaEmpReachesImplantedExperimentalDockAndExpiresWithoutTouchingShielded()
    {
        var map = await Pair.CreateTestMap();
        EntityUid experimental = default, shielded = default;
        await Server.WaitAssertion(() =>
        {
            experimental = SSpawn(Human, map.GridCoords);
            shielded = SSpawn(Human, map.GridCoords);
            Assert.That(_chips.SetStartingNeurodock(experimental, Experimental), Is.True);
            Assert.That(_chips.SetStartingNeurodock(shielded, Shielded), Is.True);
            _chips.InstallChip(experimental, Chip);
            _chips.InstallChip(shielded, Chip);
            Assert.That(_knowledge.GetKnowledgeLevel(experimental, Shooting), Is.EqualTo(2));
            Assert.That(_knowledge.GetKnowledgeLevel(shielded, Shooting), Is.EqualTo(2));

            _emp.EmpPulse(_transform.GetMapCoordinates(experimental), 2f, 100, TimeSpan.FromSeconds(2));
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(FindDock(experimental)), Is.True);
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(FindDock(shielded)), Is.False);
            Assert.That(_knowledge.GetKnowledgeLevel(experimental, Shooting), Is.Zero);
            Assert.That(_knowledge.GetKnowledgeLevel(shielded, Shooting), Is.EqualTo(2));
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(FindDock(experimental)), Is.False);
            Assert.That(_knowledge.GetKnowledgeLevel(experimental, Shooting), Is.EqualTo(2));
            Assert.That(_knowledge.GetKnowledgeLevel(shielded, Shooting), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task AbductorDockEnforcesOwnerAccessAndOnlyExplodesInAnIncompatibleBody()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var alien = SSpawn(new EntProtoId("MobAbductorAgent"), map.GridCoords);
            var other = SSpawn(Human, map.GridCoords);
            var implanted = FindDock(alien);
            Assert.That(SComp<MetaDataComponent>(implanted).EntityPrototype!.ID, Is.EqualTo(Abductor.Id));
            Assert.That(SComp<OrganImplantExplodeComponent>(implanted).Detonated, Is.False);
            Assert.That(_chips.CanAccessLockedContainer(implanted, alien, insert: false), Is.True);
            Assert.That(_chips.CanAccessLockedContainer(implanted, other, insert: false), Is.False);
            Assert.That(_chips.CanAccessLockedContainer(implanted, other, insert: true), Is.False);

            _chips.InstallChip(alien, Chip);
            var container = SComp<OrganChipContainerComponent>(implanted).Container;
            var chip = container.ContainedEntities.Single();
            var anotherChip = SSpawn(Chip.Id, map.GridCoords);
            Assert.That(_body.RemoveOrgan(alien, implanted), Is.True);
            Assert.That(_containers.Remove(chip, container), Is.False);
            Assert.That(_containers.Insert(anotherChip, container), Is.False);
            Assert.That(container.ContainedEntities, Is.EquivalentTo(new[] { chip }));

            Assert.That(_body.InsertOrgan(alien, implanted), Is.True);
            Assert.That(SComp<OrganImplantExplodeComponent>(implanted).Detonated, Is.False);
            Assert.That(_body.RemoveOrgan(alien, implanted), Is.True);
            Assert.That(_body.ReplaceOrgan(other, implanted), Is.True);
            Assert.That(SComp<OrganImplantExplodeComponent>(implanted).Detonated, Is.True);
        });
    }
}
