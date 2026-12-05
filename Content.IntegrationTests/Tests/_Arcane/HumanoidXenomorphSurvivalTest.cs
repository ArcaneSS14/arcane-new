using Content.Server.Body.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HumanoidXenomorphSurvivalTest : GameTest
{
    [Test]
    public async Task HumanoidXenomorphHasNoLungsAndDoesNotSuffocate()
    {
        var map = await Pair.CreateTestMap();
        EntityUid xeno = default;

        await Server.WaitAssertion(() =>
        {
            xeno = SEntMan.SpawnEntity("MobHumanoidXeno", map.MapCoords);

            Assert.That(SEntMan.HasComponent<RespiratorComponent>(xeno), Is.False,
                "MobHumanoidXeno must not have a RespiratorComponent.");

            var body = SEntMan.System<BodySystem>();
            Assert.That(body.GetOrgans<LungComponent>(xeno), Is.Empty,
                "MobHumanoidXeno must not spawn with lungs.");
        });

        await Pair.RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var mobState = SEntMan.System<MobStateSystem>();
            Assert.That(mobState.IsAlive(xeno), Is.True,
                "MobHumanoidXeno should stay alive without atmosphere.");

            var damageable = SEntMan.System<DamageableSystem>();
            damageable.GetAllDamage(xeno).DamageDict.TryGetValue("Asphyxiation", out var asphyx);
            Assert.That((float) asphyx, Is.EqualTo(0f),
                "MobHumanoidXeno must not take asphyxiation damage.");
        });
    }
}
