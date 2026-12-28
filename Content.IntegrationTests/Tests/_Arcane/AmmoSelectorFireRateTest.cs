using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class AmmoSelectorFireRateTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ServerSelectionReplicatesBaseFireRateToExistingClient()
    {
        var wand = NetEntity.Invalid;
        var initialRate = 0f;
        var nextRate = 0f;
        ProtoId<SelectableAmmoPrototype> selected = "ProjectileSpellCardPurpleSpread";
        var system = SEntMan.System<SelectableAmmoSystem>();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAtPosition("MultiWand", ToServer(TargetCoords));
            wand = FromServer(uid);
            var selector = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(selector.Prototypes, Does.Contain(selected));
            initialRate = SEntMan.GetComponent<GunComponent>(uid).FireRate;
            nextRate = SProtoMan.Index(selected).FireRate;
            Assert.That(nextRate, Is.Not.EqualTo(initialRate));
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<GunComponent>(ToClient(wand)).FireRate, Is.EqualTo(initialRate)));

        // Let the server receive the initial snapshot acknowledgement before changing the mode.
        await Pair.ReallyBeIdle(3);
        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(wand);
            var selector = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(system.TrySetProto((uid, selector), selected), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var gun = CEntMan.GetComponent<GunComponent>(ToClient(wand));
            Assert.That(gun.FireRate, Is.EqualTo(nextRate));
            Assert.That(gun.FireRateModified, Is.EqualTo(nextRate));
        });
    }
}
