// Arcane-Start
#nullable enable
using Content.Arcane.Common.Antagonists;
using Content.Goobstation.Shared.Changeling.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Traits.Assorted;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PreservedAntagonistVictimTest : GameTest
{
    [Test]
    public async Task AbsorptionPreservesTheVictimInABreakableCocoonAndMarksItOnce()
    {
        var map = await Pair.CreateTestMap();
        EntityUid victim = default, cocoon = default;
        await Server.WaitAssertion(() =>
        {
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<AbsorbableComponent>(victim);
            var preserved = new PreserveAbsorptionVictimEvent();
            SEntMan.EventBus.RaiseLocalEvent(victim, ref preserved);
            Assert.That(preserved.Handled, Is.True);
            Assert.That(SEntMan.EntityExists(victim), Is.True);
            Assert.That(SEntMan.HasComponent<ChangelingDrainedComponent>(victim), Is.True);
            Assert.That(SEntMan.HasComponent<AbsorbedComponent>(victim), Is.False);
            Assert.That(SEntMan.HasComponent<UnrevivableComponent>(victim), Is.False);
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(victim, out var container), Is.True);
            Assert.That(SComp<MetaDataComponent>(container!.Owner).EntityPrototype?.ID, Is.EqualTo("ChangelingCocoon"));
            cocoon = container.Owner;
            var repeated = new PreserveAbsorptionVictimEvent();
            SEntMan.EventBus.RaiseLocalEvent(victim, ref repeated);
            Assert.That(repeated.Handled, Is.False);
            Assert.That(Server.System<DamageableSystem>().TryChangeDamage(cocoon,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 100 } }, ignoreResistances: true), Is.True);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(cocoon), Is.False);
            Assert.That(Server.System<SharedContainerSystem>().TryGetContainingContainer(victim, out _), Is.False);
            Assert.That(SEntMan.EntityExists(victim), Is.True);
            Assert.That(SEntMan.HasComponent<ChangelingDrainedComponent>(victim), Is.True);
        });
    }

    [Test]
    public async Task SacrificeWithoutAStationKeepsTheNativeFallbackAvailable()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            var preserved = new PreserveHereticVictimEvent();
            SEntMan.EventBus.RaiseLocalEvent(victim, ref preserved);
            Assert.That(preserved.Handled, Is.False);
            Assert.That(SEntMan.HasComponent<HereticSacrificedComponent>(victim), Is.False);
        });
    }
}
// Arcane-End
