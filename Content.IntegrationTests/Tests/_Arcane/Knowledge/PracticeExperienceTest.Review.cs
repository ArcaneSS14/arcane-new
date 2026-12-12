using System.Collections.Generic;
using Content.Factory.Common.Construction;
using Content.Shared.EntityEffects;
using Content.Trauma.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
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
            var user = SSpawn(Human);
            Learn(user, Engineering);
            var ev = new ConstructedEvent(user, "Computer");
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Engineering), Is.EqualTo(10));
            EntProtoId arachnid = "MobArachnid";
            EntProtoId web = "SpiderCraftKnowledge";
            var spider = SSpawn(arachnid);
            Assert.That(Skill(spider, web).Comp.NetLevel, Is.EqualTo(4));
        });
    }
}
