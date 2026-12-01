// Arcane-Start
#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffectNew;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class StutteringPortTest : GameTest
{
    [Test]
    public async Task StutteringAppliesItsOwnEffectInsteadOfSlurring()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            Server.System<StutteringSystem>().DoStutter(victim, TimeSpan.FromSeconds(120), true);
            var status = Server.System<StatusEffectsSystem>();
            Assert.That(status.TryGetStatusEffect(victim, "StatusEffectStutter", out _), Is.True);
            Assert.That(status.TryGetStatusEffect(victim, "StatusEffectSlurred", out _), Is.False);
        });
    }
}
// Arcane-End
