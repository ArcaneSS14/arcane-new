using System.Collections.Generic;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Shared.Knowledge;
using Content.Trauma.Shared.Knowledge.Systems;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests.Trauma.Knowledge;

[TestFixture]
public sealed class SkillProgressionTest
{
    [TestCase(0, 40)]
    [TestCase(1, 60)]
    [TestCase(2, 90)]
    [TestCase(3, 135)]
    [TestCase(4, 200)]
    public void CrossingTheThresholdLevelsUpExactlyOnce(int level, int threshold)
    {
        Assert.That(SkillProgression.Threshold(level), Is.EqualTo(threshold));
        Assert.That(SkillProgression.Advance(level, 0, threshold - 1, 5), Is.EqualTo((level, threshold - 1)));
        Assert.That(SkillProgression.Advance(level, 0, threshold, 5), Is.EqualTo((level + 1, 0)));
    }

    [Test]
    public void LearningConsumesSeveralThresholdsAndStopsAtTheSourceCap()
    {
        Assert.That(SkillProgression.Advance(0, 0, 524, 5), Is.EqualTo((4, 199)));
        Assert.That(SkillProgression.Advance(0, 0, 525, 5), Is.EqualTo((5, 0)));
        Assert.That(SkillProgression.Advance(0, 0, 200, 1), Is.EqualTo((1, 0)));
    }

    [TestCase(0, 0.8f, 1.2f)]
    [TestCase(2, 1.0f, 1.0f)]
    [TestCase(5, 1.3f, 0.7f)]
    public void SixLevelCurves(int level, float effect, float delay)
    {
        var curve = new LinearSkillCurve { CurveScale = 0.5f, CurveOffset = 0.8f };
        Assert.That(curve.GetCurve(level), Is.EqualTo(effect).Within(0.0001f));
        Assert.That(SkillProgression.Effect(level), Is.EqualTo(effect).Within(0.0001f));
        Assert.That(SkillProgression.Delay(level), Is.EqualTo(delay).Within(0.0001f));
    }

    [TestCase(-1, 0.5f, -1)]
    [TestCase(-2, 0.5f, -1)]
    [TestCase(-3, 0.5f, -2)]
    [TestCase(-3, 1f, 0)]
    public void ResistancesApplyToTheCombinedCategoryPenalty(int raw, float resistance, int expected)
        => Assert.That(SharedKnowledgeSystem.ApplyChipResistance(raw, resistance), Is.EqualTo(expected));

    [Test]
    public void LegacyUnknownIdsDoNotDiscardValidSkillsButInvalidValuesDo()
    {
        EntProtoId valid = "TestValidSkill";
        EntProtoId other = "TestOtherSkill";
        EntProtoId deleted = "TestDeletedSkill";
        int[]? Costs(EntProtoId id) => id == valid || id == other ? [0, 1, 2, 3] : null;
        var old = new KnowledgeProfile(new Dictionary<EntProtoId, int> { [valid] = 2, [deleted] = 100 });
        Assert.That(old.Sanitize(2, Costs).Mastery, Is.EqualTo(new Dictionary<EntProtoId, int> { [valid] = 2 }));
        old.Mastery[other] = 1;
        Assert.That(old.Sanitize(2, Costs).Mastery, Is.Empty);
        old.Mastery[valid] = 100;
        old.Mastery.Remove(other);
        Assert.That(old.Sanitize(2, Costs).Mastery, Is.Empty);
    }
}
