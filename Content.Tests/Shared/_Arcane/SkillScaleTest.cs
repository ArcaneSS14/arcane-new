using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Shared.Knowledge;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane;

[TestFixture]
public sealed class SkillScaleTest
{
    [Test]
    public void SkillProgressionAndCurvesRespectTheirBounds()
    {
        var curve = new LinearSkillCurve { CurveScale = 0.5f, CurveOffset = 0.8f };
        for (var level = KnowledgeComponent.MinSkillLevel; level <= KnowledgeComponent.MaxSkillLevel; level++)
        {
            var skill = new KnowledgeComponent { LearnedLevel = level, EquipmentLevel = 10 };
            var cost = skill.ExperienceCost;
            if (level < KnowledgeComponent.MaxSkillLevel)
                Assert.That(cost, Is.Positive);
            skill.EquipmentLevel = 0;
            Assert.That(skill.ExperienceCost, Is.EqualTo(cost));

            var expected = curve.CurveOffset + curve.CurveScale * level / KnowledgeComponent.MaxSkillLevel;
            Assert.That(curve.GetCurve(level), Is.EqualTo(expected).Within(0.00001f));
            var bonus = CommonKnowledgeSystem.SkillMultiplier(level);
            var penalty = CommonKnowledgeSystem.SkillPenaltyMultiplier(level);
            Assert.That(bonus, Is.Positive);
            Assert.That(penalty, Is.Positive);
            if (level > KnowledgeComponent.MinSkillLevel)
            {
                Assert.That(bonus, Is.GreaterThanOrEqualTo(CommonKnowledgeSystem.SkillMultiplier(level - 1)));
                Assert.That(penalty, Is.LessThanOrEqualTo(CommonKnowledgeSystem.SkillPenaltyMultiplier(level - 1)));
            }
        }

        foreach (var level in new[] { KnowledgeComponent.MinSkillLevel, KnowledgeComponent.MaxSkillLevel })
        {
            var outside = level == KnowledgeComponent.MinSkillLevel ? level - 1 : level + 1;
            Assert.That(CommonKnowledgeSystem.SkillMultiplier(outside), Is.EqualTo(CommonKnowledgeSystem.SkillMultiplier(level)));
            Assert.That(CommonKnowledgeSystem.SkillPenaltyMultiplier(outside), Is.EqualTo(CommonKnowledgeSystem.SkillPenaltyMultiplier(level)));
        }

        Assert.That(CommonKnowledgeSystem.SkillMultiplier(KnowledgeComponent.MaxSkillLevel),
            Is.GreaterThan(CommonKnowledgeSystem.SkillMultiplier(KnowledgeComponent.MinSkillLevel)));
        Assert.That(CommonKnowledgeSystem.SkillPenaltyMultiplier(KnowledgeComponent.MaxSkillLevel),
            Is.LessThan(CommonKnowledgeSystem.SkillPenaltyMultiplier(KnowledgeComponent.MinSkillLevel)));
        Assert.That(CommonKnowledgeSystem.SkillMultiplier(KnowledgeComponent.NeutralSkillLevel), Is.EqualTo(1f));
        Assert.That(CommonKnowledgeSystem.SkillPenaltyMultiplier(KnowledgeComponent.NeutralSkillLevel), Is.EqualTo(1f));
    }

    [Test]
    public void RawBonusesAreClampedOnlyWhenComputingEffectiveLevel()
    {
        var skill = new KnowledgeComponent { MaxLevel = 5, RoleBonus = 10, TemporaryLevel = -5 };
        Assert.That(skill.NetLevel, Is.EqualTo(skill.MaxLevel));
        skill.RoleBonus = -1;
        skill.AntagBonus = 2;
        skill.TemporaryLevel = -1;
        Assert.That(skill.NetLevel, Is.Zero);
        skill.MaxLevel = 2;
        skill.LearnedLevel = 2;
        skill.EquipmentLevel = 2;
        Assert.That(skill.NetLevel, Is.EqualTo(2));
    }
}
