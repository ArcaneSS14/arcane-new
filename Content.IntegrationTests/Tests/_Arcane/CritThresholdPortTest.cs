// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class CritThresholdPortTest : GameTest
{
    [Test]
    public async Task ReagentsScaleThresholdsThroughMetabolismAndExpire()
    {
        var map = await Pair.CreateTestMap();
        var patients = new List<(EntityUid Patient, string Reagent, float Baseline, float Multiplier)>();
        await Server.WaitAssertion(() =>
        {
            var solutions = Server.System<SharedSolutionContainerSystem>();
            foreach (var (reagent, multiplier) in new[]
            {
                ("Ibuprofen", 1.05f), ("Tramadol", 1.1f), ("Morphine", 1.15f),
                ("Oxycodone", 1.2f), ("Ephedrine", 0.9f), ("Desoxyephedrine", 0.7f),
            })
            {
                var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
                Assert.That(Server.System<MobThresholdSystem>().TryGetThresholdForState(patient, MobState.Dead, out var threshold), Is.True);
                patients.Add((patient, reagent, threshold!.Value.Float(), multiplier));
                var blood = SComp<BloodstreamComponent>(patient);
                Assert.That(solutions.ResolveSolution(patient, blood.BloodSolutionName, ref blood.BloodSolution, out _), Is.True);
                Assert.That(solutions.TryAddReagent(blood.BloodSolution!.Value, reagent, 5), Is.True);
            }
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            foreach (var (patient, reagent, baseline, multiplier) in patients)
            {
                AssertDeath(patient, baseline * multiplier);
                Server.System<SharedSolutionContainerSystem>().RemoveReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, reagent, 5);
            }
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            foreach (var (patient, _, baseline, _) in patients)
                AssertDeath(patient, baseline);
        });
    }

    [Test]
    public async Task StrongestPainkillerAndStimulantScaleAndRestoreTheCurrentThreshold()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        float baseline = 0;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var thresholds = Server.System<MobThresholdSystem>();
            Assert.That(thresholds.TryGetThresholdForState(patient, MobState.Dead, out var death), Is.True);
            baseline = death!.Value.Float();
            var effects = Server.System<StatusEffectsSystem>();
            Assert.That(effects.TryAddStatusEffectDuration(patient, "StatusEffectCritThresholdRaise10", TimeSpan.FromSeconds(30)), Is.True);
            Assert.That(effects.TryAddStatusEffectDuration(patient, "StatusEffectCritThresholdRaise20", TimeSpan.FromSeconds(30)), Is.True);
            Assert.That(effects.TryAddStatusEffectDuration(patient, "StatusEffectCritThresholdLower30", TimeSpan.FromSeconds(0.2)), Is.True);
        });
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() => AssertDeath(patient, baseline * 1.2f * 0.7f));
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            AssertDeath(patient, baseline * 1.2f);
            var effects = Server.System<StatusEffectsSystem>();
            effects.TryRemoveStatusEffect(patient, "StatusEffectCritThresholdRaise20");
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            AssertDeath(patient, baseline * 1.1f);
            Server.System<StatusEffectsSystem>().TryRemoveStatusEffect(patient, "StatusEffectCritThresholdRaise10");
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => AssertDeath(patient, baseline));
    }

    private void AssertDeath(EntityUid patient, float expected)
    {
        Assert.That(Server.System<MobThresholdSystem>().TryGetThresholdForState(patient, MobState.Dead, out var threshold), Is.True);
        Assert.That(threshold!.Value.Float(), Is.EqualTo(expected).Within(0.01f));
    }
}
