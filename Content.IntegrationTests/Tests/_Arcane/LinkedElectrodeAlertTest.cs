using Content.Arcane.Shared.Weapons.Ranged;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Alert;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LinkedElectrodeAlertTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private static readonly ProtoId<AlertPrototype> ElectrodeAlert = "LinkedElectrode";
    private static readonly ProtoId<AlertPrototype> OtherAlert = "Ensnared";

    [Test]
    public async Task ClickUsesResistRemovalAndClearsOnlyItsOwnAlert()
    {
        await AddAtmosphere();
        await AddGravity();
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        EntityUid secondItem = default;
        var removalTicks = 0;
        await Server.WaitAssertion(() =>
        {
            var alerts = SEntMan.System<AlertsSystem>();
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.False);
            var position = SEntMan.GetCoordinates(TargetCoords);
            var firstItem = SEntMan.SpawnEntity("Multitool", position);
            secondItem = SEntMan.SpawnEntity("Multitool", position);
            Assert.That(HandSys.TryPickupAnyHand(victim, firstItem), Is.True);
            Assert.That(HandSys.TryPickupAnyHand(victim, secondItem), Is.True);
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)), position), Is.True);
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.False);
        });

        await WaitForAttachment(gun, victim);
        await Server.WaitAssertion(() =>
        {
            var alerts = SEntMan.System<AlertsSystem>();
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(link.Electrode!.Value).Target, Is.EqualTo(victim));
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.True);
            Assert.That(alerts.IsShowingAlert(SPlayer, ElectrodeAlert), Is.False);
            Assert.That(alerts.TryGet(ElectrodeAlert, out var alert), Is.True);
            Assert.That(alerts.ActivateAlert(victim, alert!), Is.False);
            Assert.That(HandSys.TryDrop(victim, secondItem, checkActionBlocker: false), Is.True);
            alerts.ShowAlert(victim, OtherAlert);
            var removalTime = SEntMan.GetComponent<EmbeddableProjectileComponent>(link.Electrode!.Value).RemovalTime;
            Assert.That(removalTime, Is.Not.Null);
            removalTicks = (int) Math.Ceiling(removalTime!.Value / Server.Timing.TickPeriod.TotalSeconds);
            Assert.That(alerts.ActivateAlert(victim, alert!), Is.True);
        });

        var beforeTicks = removalTicks / 2;
        if (removalTicks > 0)
        {
            if (beforeTicks > 0)
                await RunTicks(beforeTicks);

            await Server.WaitAssertion(() =>
            {
                var alerts = SEntMan.System<AlertsSystem>();
                Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.True);
                Assert.That(alerts.TryGet(ElectrodeAlert, out var alert), Is.True);
                Assert.That(alerts.ActivateAlert(victim, alert!), Is.False);
            });
        }

        await RunTicks(removalTicks - beforeTicks + 1);
        await Server.WaitAssertion(() =>
        {
            var alerts = SEntMan.System<AlertsSystem>();
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.False);
            Assert.That(alerts.IsShowingAlert(victim, OtherAlert), Is.True);
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
        });
    }

    [Test]
    public async Task DeathHidesAlertAndDisconnectClearsIt()
    {
        await AddAtmosphere();
        await AddGravity();
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True));

        await WaitForAttachment(gun, victim);
        await Server.WaitAssertion(() =>
        {
            var alerts = SEntMan.System<AlertsSystem>();
            var mobState = SEntMan.System<MobStateSystem>();
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.True);
            mobState.ChangeMobState(victim, MobState.Dead);
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.False);
            mobState.ChangeMobState(victim, MobState.Alive);
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.True);
            Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.False);
        });
    }

    private async Task WaitForAttachment(EntityUid gun, EntityUid victim)
    {
        var ticks = 0;
        var attached = false;
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Not.Null);
            var electrode = link.Electrode!.Value;
            attached = SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target == victim;
            if (!attached)
            {
                var lifetime = SEntMan.GetComponent<TimedDespawnComponent>(electrode).Lifetime;
                ticks = (int) Math.Ceiling(lifetime / Server.Timing.TickPeriod.TotalSeconds) + 1;
            }
        });

        for (var i = 0; i < ticks && !attached; i++)
        {
            await RunTicks(1);
            await Server.WaitAssertion(() =>
            {
                var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
                attached = link.Electrode is { } electrode &&
                    SEntMan.TryGetComponent<LinkedElectrodeComponent>(electrode, out var contact) &&
                    contact.Target == victim;
            });
        }

        Assert.That(attached, Is.True, "The electrode must attach before its native flight lifetime expires.");
    }
}
