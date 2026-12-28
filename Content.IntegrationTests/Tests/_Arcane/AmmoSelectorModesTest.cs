using Content.Goobstation.Common.Changeling;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class AmmoSelectorModesTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase("WeaponEnergyGun")]
    [TestCase("WeaponEnergyGunMini")]
    public async Task ServerSelectionRestoresClientProjectile(string weaponId)
    {
        var weapon = NetEntity.Invalid;
        ProtoId<SelectableAmmoPrototype> first = default;
        ProtoId<SelectableAmmoPrototype> second = default;
        var system = SEntMan.System<SelectableAmmoSystem>();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAtPosition(weaponId, ToServer(TargetCoords));
            weapon = FromServer(uid);
            var selector = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(selector.Prototypes, Has.Count.GreaterThanOrEqualTo(2));
            first = selector.Prototypes[0];
            second = selector.Prototypes[1];
            Assert.That(selector.CurrentlySelected, Is.EqualTo(first));
            Assert.That(SProtoMan.Index(second).ProtoId, Is.Not.EqualTo(SProtoMan.Index(first).ProtoId));

            // The first client snapshot already contains the server's non-default mode.
            Assert.That(system.TrySetProto((uid, selector), second), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => AssertClientMode(weapon, second));

        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(weapon);
            var selector = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(system.TrySetProto((uid, selector), first), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => AssertClientMode(weapon, first));
    }

    [Test]
    public async Task ServerSelectionRestoresChangelingProjectileAndCost()
    {
        var weapon = NetEntity.Invalid;
        ProtoId<SelectableAmmoPrototype> selected = "StingLethargic";
        var system = SEntMan.System<SelectableAmmoSystem>();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAtPosition("DartGunChangeling", ToServer(TargetCoords));
            weapon = FromServer(uid);
            var selector = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            // Learned stings populate the gun after spawning in normal play.
            selector.Prototypes.Add(selected);
            var provider = SEntMan.GetComponent<ChangelingChemicalsAmmoProviderComponent>(uid);
            Assert.That(SProtoMan.Index(selected).FireCost, Is.Not.EqualTo(provider.FireCost));
            Assert.That(system.TrySetProto((uid, selector), selected), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(weapon);
            var mode = CProtoMan.Index(selected);
            var provider = CEntMan.GetComponent<ChangelingChemicalsAmmoProviderComponent>(uid);
            Assert.That(CEntMan.GetComponent<AmmoSelectorComponent>(uid).CurrentlySelected, Is.EqualTo(selected));
            Assert.That(provider.Proto.Id, Is.EqualTo(mode.ProtoId));
            Assert.That(provider.FireCost, Is.EqualTo(mode.FireCost));
        });
    }

    private void AssertClientMode(NetEntity weapon, ProtoId<SelectableAmmoPrototype> selected)
    {
        var uid = ToClient(weapon);
        var mode = CProtoMan.Index(selected);
        var provider = CEntMan.GetComponent<BatteryAmmoProviderComponent>(uid);
        Assert.That(CEntMan.GetComponent<AmmoSelectorComponent>(uid).CurrentlySelected, Is.EqualTo(selected));
        Assert.That(provider.Prototype.Id, Is.EqualTo(mode.ProtoId));
        Assert.That(provider.FireCost, Is.EqualTo(mode.FireCost));
        Assert.That(CEntMan.GetComponent<GunComponent>(uid).SoundGunshot, Is.EqualTo(mode.SoundGunshot));
    }
}
