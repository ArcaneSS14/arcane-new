using Content.Shared.Damage.Systems;
using Content.Shared.Throwing;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId ThrowingSkill = "ThrowingKnowledge";
    private static readonly EntProtoId Spear = "Spear";

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public async Task ThrowingSkillDoesNotChangeImpactDamage(int level)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            float HitAtLevel(int learned)
            {
                var user = SSpawnAtPosition(Human, map.GridCoords);
                Learn(user, ThrowingSkill, learned);
                var target = SSpawnAtPosition(Human, map.GridCoords);
                var spear = SSpawnAtPosition(Spear, map.GridCoords);
                var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(spear);
                thrown.Thrower = user;
                var damage = SEntMan.System<DamageableSystem>();
                var before = damage.GetTotalDamage(target).Float();
                var hit = new ThrowDoHitEvent(spear, target, thrown);
                SEntMan.EventBus.RaiseLocalEvent(spear, ref hit);
                return damage.GetTotalDamage(target).Float() - before;
            }

            var neutral = HitAtLevel(2);
            Assert.That(neutral, Is.GreaterThan(0));
            Assert.That(HitAtLevel(level), Is.EqualTo(neutral).Within(0.02f));
        });
    }
}
