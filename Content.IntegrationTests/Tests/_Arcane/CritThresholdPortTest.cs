// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mobs;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class CritThresholdPortTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  parent: [CritThresholdModifierStatusEffect]
  id: TestArcaneCritThresholdWeak
  components:
  - type: CritThresholdModifierStatusEffect
    modifier: 1.1

- type: entity
  parent: [CritThresholdModifierStatusEffect]
  id: TestArcaneCritThresholdStrong
  components:
  - type: CritThresholdModifierStatusEffect
    modifier: 1.2

- type: entity
  parent: [CritThresholdModifierStatusEffect]
  id: TestArcaneCritThresholdLower
  components:
  - type: CritThresholdModifierStatusEffect
    modifier: 0.7
""";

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
            Assert.That(effects.TryAddStatusEffectDuration(patient, "TestArcaneCritThresholdWeak", TimeSpan.FromSeconds(30)), Is.True);
            Assert.That(effects.TryAddStatusEffectDuration(patient, "TestArcaneCritThresholdStrong", TimeSpan.FromSeconds(30)), Is.True);
            Assert.That(effects.TryAddStatusEffectDuration(patient, "TestArcaneCritThresholdLower", TimeSpan.FromSeconds(0.2)), Is.True);
        });
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() => AssertDeath(patient, baseline * 1.2f * 0.7f));
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            AssertDeath(patient, baseline * 1.2f);
            var effects = Server.System<StatusEffectsSystem>();
            effects.TryRemoveStatusEffect(patient, "TestArcaneCritThresholdStrong");
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            AssertDeath(patient, baseline * 1.1f);
            Server.System<StatusEffectsSystem>().TryRemoveStatusEffect(patient, "TestArcaneCritThresholdWeak");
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
