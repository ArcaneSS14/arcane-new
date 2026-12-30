using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Shared.EntityEffects;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Construction.Prototypes;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Arcane.Shared.Knowledge;
using Content.Factory.Common.Construction;
using Content.Shared.EntityEffects;
using Content.Shared.Roles;
using Content.Trauma.Shared.EntityEffects;
using Content.Trauma.Shared.MartialArts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private readonly EntProtoId _testAntagRole = "TestArcanePracticeAntagRole";

    [TestPrototypes]
    private const string AntagPrototypes = """
- type: entity
  parent: [MindRoleTraitor]
  id: TestArcanePracticeAntagRole
  components:
  - type: AntagSkillBonus
    bonus: 1
""";
    [Test]
    public async Task RecomputePreservesEffectBonusesAndPartialNonCombatLearning()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            EntProtoId bananium = "BananiumKnowledge";
            Learn(user, bananium);
            Skill(user, bananium).Comp.Experience = 5;
            var effects = SEntMan.System<SharedEntityEffectsSystem>();
            effects.ApplyEffect(user, new GrantTemporarySkills { Skills = new Dictionary<EntProtoId, int> { [MeleeWeapon] = 1 } });
            _modifiers.RecomputeChipModifiers(user);
            Assert.That(Skill(user, MeleeWeapon).Comp.NetLevel, Is.EqualTo(1));
            Assert.That(Skill(user, bananium).Comp.Experience, Is.EqualTo(5));
            effects.ApplyEffect(user, new RemoveTemporarySkills { Skills = new Dictionary<EntProtoId, int> { [MeleeWeapon] = 1 } });
            Assert.That(Skill(user, MeleeWeapon).Comp.EquipmentLevel, Is.Zero);
        });
    }

    [Test]
    public async Task ConstructionWithoutTheoryTrainsEngineeringAndArachnidsKeepWebCrafting()
    {
        await Server.WaitPost(() =>
        {
            foreach (var combo in SProtoMan.EnumeratePrototypes<ComboPrototype>())
            {
                Assert.That(combo.LevelRequired, Is.InRange(KnowledgeComponent.MinSkillLevel, KnowledgeComponent.MaxSkillLevel), combo.ID);
                Assert.That(combo.LevelExceeded, Is.InRange(-1, KnowledgeComponent.MaxSkillLevel), combo.ID);
            }
            var user = SSpawn(Human);
            Learn(user, Engineering);
            var construction = SProtoMan.EnumeratePrototypes<ConstructionPrototype>().First(prototype => prototype.Theory.Count == 0);
            var ev = new ConstructedEvent(user, construction.ID);
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Engineering), Is.GreaterThan(0));
            EntProtoId arachnid = "MobArachnid";
            EntProtoId web = "SpiderCraftKnowledge";
            var spider = SSpawn(arachnid);
            var prototype = SProtoMan.Index(arachnid);
            var expected = prototype.Components.TryGetValue("KnowledgeGrant", out var entry)
                ? ((KnowledgeGrantComponent) entry.Component).Skills.GetValueOrDefault(web) : 0;
            Assert.That(_knowledge.GetKnowledge(_knowledge.GetContainer(spider)!.Value, web)?.Comp.LearnedLevel ?? 0, Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task AntagonistRoleAndEffectGrantsShareOneReversibleBonusSlot()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            Learn(user, Shooting, 1);
            var mind = _minds.CreateMind(null, "skill role lifecycle");
            _minds.TransferTo(mind, user);
            var roles = SEntMan.System<SharedRoleSystem>();
            roles.MindAddRole(mind, _testAntagRole, silent: true);
            Assert.That(Skill(user, Shooting).Comp.AntagBonus, Is.EqualTo(1));
            var effects = SEntMan.System<SharedEntityEffectsSystem>();
            foreach (var bonus in new[] { 3, 1 })
            {
                var grant = new AntagKnowledgeBonus { Bonus = bonus };
                effects.ApplyEffect(user, grant);
                effects.ApplyEffect(user, grant);
                foreach (var id in SkillModifierSystem.MainSkills)
                {
                    Assert.That(Skill(user, id).Comp.AntagBonus, Is.EqualTo(bonus));
                    Assert.That(Skill(user, id).Comp.LearnedLevel, Is.EqualTo(id == Shooting ? 1 : 0));
                }
            }
            Assert.That(roles.MindRemoveRole<AntagSkillBonusComponent>(mind), Is.True);
            foreach (var id in SkillModifierSystem.MainSkills)
                Assert.That(Skill(user, id).Comp.AntagBonus, Is.Zero);
            Assert.That(Skill(user, Shooting).Comp.LearnedLevel, Is.EqualTo(1));
            _minds.TransferTo(mind, null, createGhost: false);
            SDel(user);
            SDel(mind);
        });
    }
}
