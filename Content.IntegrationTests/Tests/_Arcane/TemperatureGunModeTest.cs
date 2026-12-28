using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class TemperatureGunModeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ServerModeRestoresClientProjectileOnSpawn()
    {
        var weapon = NetEntity.Invalid;
        var expected = string.Empty;
        var system = SEntMan.System<BatteryWeaponFireModesSystem>();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAtPosition("WeaponTemperatureGun", ToServer(TargetCoords));
            weapon = FromServer(uid);
            var modes = SEntMan.GetComponent<BatteryWeaponFireModesComponent>(uid);
            var provider = SEntMan.GetComponent<BatteryAmmoProviderComponent>(uid);
            var initial = provider.Prototype.Id;
            system.TryCycleFireMode((uid, modes));
            expected = provider.Prototype.Id;
            Assert.That(expected, Is.Not.EqualTo(initial));
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<BatteryAmmoProviderComponent>(ToClient(weapon)).Prototype.Id,
                Is.EqualTo(expected)));
    }
}
