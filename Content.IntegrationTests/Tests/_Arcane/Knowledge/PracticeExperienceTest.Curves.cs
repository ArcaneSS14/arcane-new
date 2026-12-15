using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Common.Medical.Skills;
using Content.Arcane.Shared.Medical.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Trauma.Common.Chemistry;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Throwing;
using Content.Trauma.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId ShieldCurveSkill = "ShieldKnowledge";
    private static readonly EntProtoId FirstAidCurveSkill = "FirstAidKnowledge";
    private static readonly EntProtoId SurgeryCurveSkill = "SurgeryKnowledge";
    private static readonly EntProtoId ShieldItem = "RiotShield";
    private static readonly EntProtoId SyringeItem = "Syringe";

    [TestPrototypes]
    private const string ConfigurableCurves = """
- type: entity
  id: ArcaneTestSkillCurveLow
  parent: ShieldKnowledge
  components:
  - type: BlockFractionKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.31, curveOffset: 0.17 }
  - type: InjectTimeKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.31, curveOffset: 0.17 }
  - type: ThrowInsertKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.31, curveOffset: 0.17 }
- type: entity
  id: ArcaneTestSkillCurveHigh
  parent: ArcaneTestSkillCurveLow
  components:
  - type: BlockFractionKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.2, curveOffset: 0.6 }
  - type: InjectTimeKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.2, curveOffset: 0.6 }
  - type: ThrowInsertKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.2, curveOffset: 0.6 }
""";

    [Test]
    public async Task MedicalAndThrowSpeedEventsUseConfiguredSkills()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var skill in new[] { FirstAidCurveSkill, SurgeryCurveSkill })
            {
                var settings = (MedicalTimeKnowledgeComponent) SProtoMan.Index(skill).Components["MedicalTimeKnowledge"].Component;
                foreach (var point in new[] { settings.Multipliers.First(), settings.Multipliers.Last() }.Distinct())
                {
                    var user = SSpawn(Human);
                    var before = ReadMedicalTimeMultipliers(user);
                    Learn(user, skill, point.Key);
                    var after = ReadMedicalTimeMultipliers(user);
                    var firstAid = skill == FirstAidCurveSkill;
                    Assert.Multiple(() =>
                    {
                        Assert.That(firstAid ? after.Healing : after.Surgery,
                            Is.EqualTo(point.Value).Within(0.001), $"{skill} at configured level {point.Key}");
                        Assert.That(firstAid ? after.Surgery : after.Healing,
                            Is.EqualTo(firstAid ? before.Surgery : before.Healing).Within(0.001),
                            $"{skill} must not modify the other medical action.");
                    });
                }
            }

            var thrower = SSpawn(Human);
            Learn(thrower, ThrowingSkill, 5);
            var spear = SSpawn(Spear);
            var throwing = new ModifyThrownSpeedEvent(thrower, 10f, 2f);
            SEntMan.EventBus.RaiseLocalEvent(spear, ref throwing);
            Assert.That(throwing.BaseThrowSpeed, Is.EqualTo(13f).Within(0.001));
        });
    }

    private (float Healing, float Surgery) ReadMedicalTimeMultipliers(EntityUid user)
    {
        var healing = new GetHealingTimeMultiplierEvent(1f);
        var surgery = new GetSurgeryTimeMultiplierEvent(1f);
        SEntMan.EventBus.RaiseLocalEvent(user, ref healing);
        SEntMan.EventBus.RaiseLocalEvent(user, ref surgery);
        return (healing.Multiplier, surgery.Multiplier);
    }

    [Test]
    public async Task RelayedSkillEffectsUseTheirConfiguredCurves()
    {
        List<(float Factor, bool Isolated, float Shield, double Inject, float Precision)> samples = [];
        await Server.WaitPost(() =>
        {
            foreach (var (prototype, factor) in new[]
                     {
                         ("ArcaneTestSkillCurveLow", 0.48f),
                         ("ArcaneTestSkillCurveHigh", 0.8f),
                     })
            {
                var user = SSpawn(Human);
                Learn(user, prototype, 5);
                // Standard level-zero units would also multiply these relayed events.
                var isolated = true;
                foreach (var skill in new[] { ShieldCurveSkill, FirstAidCurveSkill, ThrowingSkill })
                    isolated &= _knowledge.RemoveKnowledge(user, skill, force: true) != null;
                var shield = new GetBlockFractionEvent(user, SSpawn(ShieldItem), 0.5f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref shield);
                var injection = new UserModifyInjectTimeEvent(user, SSpawn(SyringeItem), TimeSpan.FromSeconds(10));
                SEntMan.EventBus.RaiseLocalEvent(user, ref injection);
                var precision = new ModifyThrowInsertChanceEvent(0.5f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref precision);
                samples.Add((factor, isolated, shield.Fraction, injection.Delay.TotalSeconds, precision.Chance));
            }
        });
        foreach (var sample in samples)
        {
            Assert.Multiple(() =>
            {
                Assert.That(sample.Isolated, Is.True, "Only the fixture's knowledge unit should modify these events.");
                Assert.That(sample.Shield, Is.EqualTo(0.5f * sample.Factor).Within(0.001));
                Assert.That(sample.Inject, Is.EqualTo(10 * sample.Factor).Within(0.001));
                Assert.That(sample.Precision, Is.EqualTo(0.5f * sample.Factor).Within(0.001));
            });
        }
    }
}
