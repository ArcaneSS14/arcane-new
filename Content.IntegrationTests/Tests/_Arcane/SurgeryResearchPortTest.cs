// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Surgery;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SurgeryResearchPortTest : GameTest
{
    [TestCase("knockdown")]
    [TestCase("paralyze-add")]
    [TestCase("paralyze-update")]
    [TestCase("stamcrit")]
    public async Task NerveSplicingScalesTheRealNativeDisablePathsOnce(string operation)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var subject = SSpawnAtPosition("MobHuman", map.GridCoords);
            var nerves = SEntMan.EnsureComponent<NerveBiowareComponent>(subject);
            nerves.StunMultiplier = 0.5f;
            var stun = Server.System<SharedStunSystem>();
            var expected = 5.0;
            switch (operation)
            {
                case "knockdown": Assert.That(stun.TryKnockdown(subject, TimeSpan.FromSeconds(10), force: true), Is.True); break;
                case "paralyze-add": Assert.That(stun.TryAddParalyzeDuration(subject, TimeSpan.FromSeconds(10)), Is.True); break;
                case "paralyze-update": Assert.That(stun.TryUpdateParalyzeDuration(subject, TimeSpan.FromSeconds(10)), Is.True); break;
                case "stamcrit":
                    var stamina = SComp<StaminaComponent>(subject);
                    Server.System<SharedStaminaSystem>().TakeStaminaDamage(subject, stamina.CritThreshold + 1, stamina, ignoreResist: true);
                    expected = stamina.StunTime.TotalSeconds * nerves.StunMultiplier;
                    break;
            }
            double duration;
            if (Server.System<StatusEffectsSystem>().TryGetStatusEffect(subject, "StatusEffectStunned", out var effect))
                duration = (SComp<StatusEffectComponent>(effect!.Value).EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds;
            else
                duration = (SComp<KnockedDownComponent>(subject).NextUpdate - SGameTiming.CurTime).TotalSeconds;
            Assert.That(duration, Is.EqualTo(expected).Within(0.05));
        });
    }
}
