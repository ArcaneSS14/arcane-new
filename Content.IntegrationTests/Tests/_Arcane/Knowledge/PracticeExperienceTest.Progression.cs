using System.Collections.Generic;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Shared.Knowledge;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [TestCase(0, 0.8f, 1.2f)]
    [TestCase(1, 0.9f, 1.1f)]
    [TestCase(2, 1f, 1f)]
    [TestCase(3, 1.1f, 0.9f)]
    [TestCase(4, 1.2f, 0.8f)]
    [TestCase(5, 1.3f, 0.7f)]
    public void CurvesUseFiveLevelsWithNeutralTwo(int level, float bonus, float penalty)
    {
        var curve = new LinearSkillCurve { CurveScale = 0.5f, CurveOffset = 0.8f };
        Assert.Multiple(() =>
        {
            Assert.That(curve.GetCurve(level), Is.EqualTo(bonus).Within(0.00001f));
            Assert.That(CommonKnowledgeSystem.SkillMultiplier(level), Is.EqualTo(bonus).Within(0.00001f));
            Assert.That(CommonKnowledgeSystem.SkillPenaltyMultiplier(level), Is.EqualTo(penalty).Within(0.00001f));
        });
    }

    [Test]
    public async Task FirstPracticeCreatesKnowledgeAndUsesExactThresholds()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var brain = _knowledge.GetContainer(user)!.Value;
            _knowledge.RemoveKnowledge(brain, Shooting, force: true);
            _knowledge.AddExperience(brain, Shooting, 1, popup: false);
            var unit = _knowledge.GetKnowledge(brain, Shooting)!.Value;
            Assert.That(unit.Comp.LearnedLevel, Is.Zero);
            Assert.That(unit.Comp.Experience, Is.EqualTo(2));
            unit.Comp.TimeBetweenExperience = TimeSpan.Zero;
            unit.Comp.TimeToNextExperience = TimeSpan.Zero;
            _knowledge.AddExperience(unit.AsNullable(), user, 37, practice: false);
            Assert.That(unit.Comp.LearnedLevel, Is.Zero);
            Assert.That(unit.Comp.Experience, Is.EqualTo(39));
            _knowledge.AddExperience(unit.AsNullable(), user, 1, practice: false);
            Assert.That(unit.Comp.LearnedLevel, Is.EqualTo(1));
            Assert.That(unit.Comp.Experience, Is.Zero);
            foreach (var threshold in new[] {60, 90, 135, 200})
            {
                var previous = unit.Comp.LearnedLevel;
                Assert.That(unit.Comp.ExperienceCost, Is.EqualTo(threshold));
                _knowledge.AddExperience(unit.AsNullable(), user, threshold - 1, practice: false);
                Assert.That(unit.Comp.LearnedLevel, Is.EqualTo(previous));
                _knowledge.AddExperience(unit.AsNullable(), user, 1, practice: false);
                Assert.That(unit.Comp.LearnedLevel, Is.EqualTo(previous + 1));
                Assert.That(unit.Comp.Experience, Is.Zero);
            }
            _knowledge.AddExperience(unit.AsNullable(), user, 1000);
            Assert.That(unit.Comp.LearnedLevel, Is.EqualTo(5));
            Assert.That(unit.Comp.Experience, Is.Zero);
        });
    }

    [Test]
    public async Task ExperienceCarriesAcrossThresholdsButBooksCannotBankPastOne()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var skill = _knowledge.EnsureKnowledge(_knowledge.GetContainer(user)!.Value, Shooting)!.Value;
            skill.Comp.TimeBetweenExperience = TimeSpan.Zero;
            _knowledge.AddExperience(skill.AsNullable(), user, 110, practice: false);
            Assert.That(skill.Comp.LearnedLevel, Is.EqualTo(2));
            Assert.That(skill.Comp.Experience, Is.EqualTo(10));
            var bookSkill = _knowledge.EnsureKnowledge(_knowledge.GetContainer(user)!.Value, Unarmed)!.Value;
            bookSkill.Comp.TimeBetweenExperience = TimeSpan.Zero;
            _knowledge.AddExperience(bookSkill.AsNullable(), user, 1000, limit: 1, practice: false);
            Assert.That(bookSkill.Comp.LearnedLevel, Is.EqualTo(1));
            Assert.That(bookSkill.Comp.Experience, Is.Zero);
            _knowledge.AddExperience(bookSkill.AsNullable(), user, 1);
            Assert.That(bookSkill.Comp.LearnedLevel, Is.EqualTo(1));
            Assert.That(bookSkill.Comp.Experience, Is.EqualTo(2));
        });
    }

    [TestCase("LiteracyKnowledge", 100, "ShootingKnowledge", 1, 1)]
    [TestCase("QualityGlass", 100, "ShootingKnowledge", 100, 0)]
    [TestCase("ShootingKnowledge", 2, "ThrowingKnowledge", 1, 0)]
    [TestCase("ShootingKnowledge", -1, "ThrowingKnowledge", 0, 0)]
    [TestCase("ShootingKnowledge", 4, "ThrowingKnowledge", 0, 0)]
    public async Task LegacySelectionsDropRemovedSkillsOrResetOnlyTheSelection(string first, int firstLevel,
        string second, int secondLevel, int count)
    {
        await Server.WaitAssertion(() =>
        {
            var verified = KnowledgeProfile.Verify(new Dictionary<string, int>
            {
                [first] = firstLevel, [second] = secondLevel,
            }, SProtoMan);
            Assert.That(verified.Mastery, Has.Count.EqualTo(count));
        });
    }
}
