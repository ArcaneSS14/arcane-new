// Arcane-Start
#nullable enable
using Content.Arcane.Common.Antagonists;
using Content.Goobstation.Shared.Changeling.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Traits.Assorted;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Shared.Containers;
using Content.Shared.Mind;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Trauma.Server.Heretic.Systems;
using Content.Trauma.Shared.Heretic.Components;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PreservedAntagonistVictimTest : GameTest
{
    [TestCase(100)]
    [TestCase(200)]
    [TestCase(1000)]
    public async Task AbsorptionPreservesTheVictimInABreakableCocoonAndMarksItOnce(int shellDamage)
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
                new DamageSpecifier { DamageDict = { ["Blunt"] = shellDamage } }, ignoreResistances: true), Is.True);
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
    public async Task PreservedSacrificesLeaveTheActiveTargetList()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            var minds = Server.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "Target lifecycle");
            var heretic = SEntMan.EnsureComponent<HereticComponent>(mind.Owner);
            heretic.SacrificeTargets.Add(new SacrificeTargetData
                { Entity = SEntMan.GetNetEntity(victim), Name = "Victim" });
            var system = Server.System<HereticSystem>();
            system.UpdateHereticTargets((mind.Owner, heretic, mind.Comp));
            Assert.That(heretic.SacrificeTargets, Has.Count.EqualTo(1));
            SEntMan.EnsureComponent<HereticSacrificedComponent>(victim);
            system.UpdateHereticTargets((mind.Owner, heretic, mind.Comp));
            Assert.That(heretic.SacrificeTargets, Is.Empty);
            minds.WipeMind(mind.Owner);
            SEntMan.DeleteEntity(mind.Owner);
        });
    }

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
