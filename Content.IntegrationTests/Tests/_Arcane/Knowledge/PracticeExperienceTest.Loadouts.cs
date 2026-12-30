using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.IntegrationTests.Fixtures;
using Content.Server.Humanoid.Systems;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId FilledMmi = "MMIFilled";

    private const string TestLoadoutGear = "TestArcanePracticeLoadoutGear";
    private const string TestClearGear = "TestArcanePracticeClearGear";
    private readonly EntProtoId<NeurodockComponent> _testOperatedDock = "TestArcanePracticeOperatedDock";

    [TestPrototypes]
    private const string LoadoutPrototypes = """
- type: entity
  parent: [OrganNeurodockStandard]
  id: TestArcanePracticeOperatedDock
  components:
  - type: OrganChipContainer
    limit: 1

- type: playTimeTracker
  id: TestArcanePracticeLoadoutTracker

- type: playTimeTracker
  id: TestArcanePracticeClearTracker

- type: startingGear
  id: TestArcanePracticeLoadoutGear
  equipment:
    jumpsuit: ClothingUniformJumpsuitColorGrey

- type: startingGear
  id: TestArcanePracticeClearGear
  equipment:
    jumpsuit: ClothingUniformJumpsuitColorGrey

- type: job
  id: TestArcanePracticeLoadoutJob
  name: job-name-passenger
  playTimeTracker: TestArcanePracticeLoadoutTracker
  setPreference: false
  startingGear: TestArcanePracticeLoadoutGear
  special:
  - !type:RoleKnowledgeSpecial
    skills:
      ShootingKnowledge: 1
    chipPenaltyImmunity:
      Medical: 0.5
  - !type:NeurodockSpecial
    prototype: TestArcanePracticeDock
  - !type:OrganChipsSpecial
    chips: [TestArcanePracticeWeak, TestArcanePracticeMedicalA, TestArcanePracticeEngineeringPenalty]

- type: job
  id: TestArcanePracticeClearJob
  name: job-name-passenger
  playTimeTracker: TestArcanePracticeClearTracker
  setPreference: false
  startingGear: TestArcanePracticeClearGear
  special:
  - !type:RoleKnowledgeSpecial
    skills: {}
    chipPenaltyImmunity: {}

- type: randomHumanoidSettings
  id: TestArcanePracticeBaseProfile
  speciesWhitelist: Human
  components:
  - type: GhostRole
    name: generic-unknown-title
    description: generic-unknown-title
    job: TestArcanePracticeLoadoutJob
  - type: GhostTakeoverAvailable

- type: randomHumanoidSettings
  parent: [TestArcanePracticeBaseProfile]
  id: TestArcanePracticeOverrideProfile
  components:
  - type: SkillLoadout
    roleBonuses:
      ShootingKnowledge: 3
    chipPenaltyImmunity:
      Combat: 1
""";

    [Test]
    public async Task ChassisGivesAndRemovesItsConfiguredSkills()
    {
        await Server.WaitPost(() =>
        {
            var borg = SSpawn("BorgChassisGeneric");
            var chassis = SComp<BorgChassisComponent>(borg);
            if (chassis.BrainEntity is { } empty)
                Assert.That(_containers.Remove(empty, chassis.BrainContainer), Is.True);

            var grant = SEntMan.EnsureComponent<KnowledgeGrantOnWearComponent>(borg);
            grant.Conditions = null;
            grant.Skills = new() { [Shooting] = 2, [Engineering] = 3 };
            var mmi = SSpawn(FilledMmi);
            var brain = _knowledge.GetContainer(mmi)!.Value;
            var ids = SkillModifierSystem.MainSkills;
            var before = ids.ToDictionary(id => id, id => _knowledge.GetKnowledge(brain, id)?.Comp.EquipmentLevel ?? 0);

            Assert.That(_containers.Insert(mmi, chassis.BrainContainer), Is.True);
            foreach (var skill in ids)
                Assert.That(_knowledge.GetKnowledge(brain, skill)?.Comp.EquipmentLevel ?? 0,
                    Is.EqualTo(before[skill] + grant.Skills.GetValueOrDefault(skill)), skill.Id);

            Assert.That(_containers.Remove(mmi, chassis.BrainContainer), Is.True);
            foreach (var skill in ids)
                Assert.That(_knowledge.GetKnowledge(brain, skill)?.Comp.EquipmentLevel ?? 0, Is.EqualTo(before[skill]), skill.Id);
        });
    }

    [Test]
    public async Task RandomHumanoidAppliesConfiguredJobSkillsAndProfileOverrides()
    {
        foreach (var (settings, bonus, resistance) in new[]
                 {
                     ("TestArcanePracticeBaseProfile", 1, new Dictionary<SkillChipDebuffCategory, float> { [SkillChipDebuffCategory.Medical] = 0.5f }),
                     ("TestArcanePracticeOverrideProfile", 3, new Dictionary<SkillChipDebuffCategory, float> { [SkillChipDebuffCategory.Combat] = 1f }),
                 })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var mob = SEntMan.System<RandomHumanoidSystem>().SpawnRandomHumanoid(settings, map.GridCoords, "Skill loadout test");
                foreach (var id in SkillModifierSystem.MainSkills)
                    Assert.That(Skill(mob, id).Comp.RoleBonus, Is.EqualTo(id == Shooting ? bonus : 0), settings);
                var brain = _knowledge.GetContainer(mob)!.Value;
                var dock = Dock(mob);
                Assert.That(SComp<MetaDataComponent>(dock).EntityPrototype!.ID, Is.EqualTo(_testDock.Id));
                Assert.That(SComp<OrganChipContainerComponent>(dock).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                    Is.EquivalentTo(new[] { _positiveWeak.Id, _medicalA.Id, _engineeringPenalty.Id }));
                Assert.That(brain.Comp.ChipDebuffResistances, Is.EquivalentTo(resistance));
                var operated = _neurodocks.SetStartingDock(mob, _testOperatedDock)!.Value;
                var chip = Install(mob, _positiveStrong);
                _modifiers.SetRoleBonuses(mob, new() { [Shooting] = 4 }, new());
                Assert.That(_outfit.SetOutfit(mob, TestLoadoutGear, doSpecial: false), Is.True);
                Assert.That(Dock(mob), Is.EqualTo(operated));
                Assert.That(SComp<OrganChipContainerComponent>(operated).Container.ContainedEntities, Is.EqualTo(new[] { chip }));
                Assert.That(Skill(mob, Shooting).Comp.RoleBonus, Is.EqualTo(4));
                Assert.That(_body.RemoveOrgan(mob, operated), Is.True);
                Assert.That(_outfit.SetOutfit(mob, TestLoadoutGear, doSpecial: false), Is.True);
                Assert.That(_body.GetOrgan(mob, NeurodockSystem.Category), Is.Null,
                    "Changing clothes must not recreate a surgically removed dock.");
                Assert.That(SComp<OrganChipContainerComponent>(operated).Container.ContainedEntities, Is.EqualTo(new[] { chip }));
                Assert.That(Skill(mob, Shooting).Comp.RoleBonus, Is.EqualTo(4));
                SDel(mob);
            });
        }
    }
}
