using System.Linq;
using Content.Client.Weapons.Ranged.Components;
using Content.Client.Weapons.Ranged.Systems;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class BatteryAmmoCounterStateTest : InteractionTest
{
    [Test]
    public async Task ServerChargeChangeRefreshesExistingCounter()
    {
        var net = await Spawn("WeaponLaserGun");
        var serverUid = ToServer(net);
        var clientUid = ToClient(net);
        float initial = 0;
        float initialShots = 0;
        await Server.WaitAssertion(() =>
            initial = SEntMan.System<SharedBatterySystem>().GetCharge(serverUid).Charge);
        await Client.WaitAssertion(() =>
        {
            var counter = CEntMan.GetComponent<AmmoCounterComponent>(clientUid);
            counter.Control = new GunSystem.BoxesStatusControl();
            CEntMan.System<GunSystem>().UpdateAmmoCount(clientUid, prediction: false);
            initialShots = CEntMan.GetComponent<BatteryAmmoProviderComponent>(clientUid).ShotsFloat;
            Assert.That(initialShots, Is.GreaterThan(0));
            Assert.That(GetLabel(counter).Text, Is.Not.EqualTo("x00"));
        });
        try
        {
            await Server.WaitAssertion(() => SEntMan.System<SharedBatterySystem>().SetCharge(serverUid, 0));
            await RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.GetComponent<BatteryAmmoProviderComponent>(clientUid).ShotsFloat, Is.Zero);
                Assert.That(GetLabel(CEntMan.GetComponent<AmmoCounterComponent>(clientUid)).Text, Is.EqualTo("x00"));
            });
            await Server.WaitAssertion(() => SEntMan.System<SharedBatterySystem>().SetCharge(serverUid, initial));
            await RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var provider = CEntMan.GetComponent<BatteryAmmoProviderComponent>(clientUid);
                Assert.That(provider.ShotsFloat, Is.EqualTo(initialShots).Within(1e-4));
                Assert.That(GetLabel(CEntMan.GetComponent<AmmoCounterComponent>(clientUid)).Text,
                    Is.EqualTo($"x{(int) initialShots:00}"));
            });
        }
        finally
        {
            await Client.WaitAssertion(() =>
            {
                var counter = CEntMan.GetComponent<AmmoCounterComponent>(clientUid);
                counter.Control?.Dispose();
                counter.Control = null;
            });
        }
    }

    private static Label GetLabel(AmmoCounterComponent counter)
        => counter.Control!.Children.Single().Children.OfType<Label>().Single();
}
