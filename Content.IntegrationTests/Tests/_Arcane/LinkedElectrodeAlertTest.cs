using System.Numerics;
using Content.Arcane.Shared.Weapons.Ranged;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Alert;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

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

    [TestCase("alert")]
    [TestCase("manual")]
    [TestCase("range")]
    public async Task MultipleLinksKeepSharedEffectsUntilLastRemoval(string firstRemoval)
    {
        await AddAtmosphere();
        await AddGravity();
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var firstGun = ToServer(await PlaceInHands("WeaponTaser"));
        var secondOrigin = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(2, 0));
        var outOfRange = secondOrigin.Offset(new Vector2(8, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(secondOrigin), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(outOfRange), MapData.Grid);

        EntityUid secondShooter = default;
        EntityUid secondGun = default;
        await Server.WaitAssertion(() =>
        {
            secondShooter = SEntMan.SpawnEntity("MobHuman", secondOrigin);
            secondGun = SEntMan.SpawnEntity("WeaponTaser", secondOrigin);
            Assert.That(HandSys.TryPickup(secondShooter, secondGun, checkActionBlocker: false), Is.True);

            foreach (var gun in new[] { firstGun, secondGun })
            {
                // Exercise the common short-tail hold before stamina exhaustion can interrupt the removal.
                var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
                settings.StaminaPerTick = 1f;
                settings.FallDelay = TimeSpan.Zero;
                settings.FallDuration = TimeSpan.FromSeconds(0.1);
            }
        });

        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
            Assert.That(SGun.AttemptShoot(SPlayer, (firstGun, SEntMan.GetComponent<GunComponent>(firstGun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True));
        await WaitForAttachment(firstGun, victim);
        await Server.WaitAssertion(() =>
            Assert.That(SGun.AttemptShoot(secondShooter, (secondGun, SEntMan.GetComponent<GunComponent>(secondGun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True));
        await WaitForAttachment(secondGun, victim);

        await PoolManager.WaitUntil(Server, () =>
        {
            foreach (var gun in new[] { firstGun, secondGun })
            {
                var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
                if (settings.Electrode is not { } electrode ||
                    !SEntMan.TryGetComponent<LinkedElectrodeComponent>(electrode, out var contact) ||
                    contact.AppliedHold == null)
                    return false;
            }

            return true;
        }, maxTicks: 90);

        int removalTicks = 0;
        EntityUid? slowEntity = null;
        EntityUid? holdEntity = null;
        await Server.WaitAssertion(() =>
        {
            var first = SEntMan.GetComponent<LinkedStaminaGunComponent>(firstGun);
            var second = SEntMan.GetComponent<LinkedStaminaGunComponent>(secondGun);
            Assert.That(first.Electrode, Is.Not.EqualTo(second.Electrode));
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(first.Electrode!.Value).User, Is.EqualTo(SPlayer));
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(second.Electrode!.Value).User, Is.EqualTo(secondShooter));

            var embeds = SEntMan.GetComponent<EmbeddedContainerComponent>(victim).EmbeddedObjects;
            Assert.That(embeds, Does.Contain(first.Electrode.Value));
            Assert.That(embeds, Does.Contain(second.Electrode.Value));

            var battery = SEntMan.System<SharedBatterySystem>();
            Assert.That(battery.GetCharge(firstGun).Charge, Is.LessThan(450f));
            Assert.That(battery.GetCharge(secondGun).Charge, Is.LessThan(450f));

            var status = SEntMan.System<StatusEffectsSystem>();
            Assert.That(status.TryGetStatusEffect(victim, first.SlowStatus, out slowEntity), Is.True);
            Assert.That(status.TryGetStatusEffect(victim, first.HoldStatus, out holdEntity), Is.True);

            var alerts = SEntMan.System<AlertsSystem>();
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.True);
            alerts.ShowAlert(victim, OtherAlert);
            Assert.That(alerts.TryGet(ElectrodeAlert, out var alert), Is.True);

            var removalTime = SEntMan.GetComponent<EmbeddableProjectileComponent>(first.Electrode.Value).RemovalTime;
            Assert.That(removalTime, Is.Not.Null);
            removalTicks = (int) Math.Ceiling(removalTime!.Value / Server.Timing.TickPeriod.TotalSeconds);

            if (firstRemoval == "manual")
                Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
            else if (firstRemoval == "range")
                SEntMan.System<SharedTransformSystem>().SetCoordinates(secondShooter, outOfRange);
            else
                Assert.That(alerts.ActivateAlert(victim, alert!), Is.True);
        });

        if (firstRemoval != "manual")
            await PoolManager.WaitUntil(Server, () =>
                SEntMan.GetComponent<LinkedStaminaGunComponent>(firstGun).Electrode == null ||
                SEntMan.GetComponent<LinkedStaminaGunComponent>(secondGun).Electrode == null,
                maxTicks: removalTicks + 5);

        EntityUid survivingGun = default;
        float survivingCharge = 0;
        await Server.WaitAssertion(() =>
        {
            var first = SEntMan.GetComponent<LinkedStaminaGunComponent>(firstGun);
            var second = SEntMan.GetComponent<LinkedStaminaGunComponent>(secondGun);
            Assert.That(first.Electrode == null, Is.Not.EqualTo(second.Electrode == null));
            if (firstRemoval == "manual")
                Assert.That(first.Electrode, Is.Null);
            if (firstRemoval == "range")
                Assert.That(second.Electrode, Is.Null);
            survivingGun = first.Electrode != null ? firstGun : secondGun;
            var surviving = SEntMan.GetComponent<LinkedStaminaGunComponent>(survivingGun);
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(surviving.Electrode!.Value).Target, Is.EqualTo(victim));
            survivingCharge = SEntMan.System<SharedBatterySystem>().GetCharge(survivingGun).Charge;

            var status = SEntMan.System<StatusEffectsSystem>();
            Assert.That(status.HasStatusEffect(victim, surviving.SlowStatus), Is.True);
            Assert.That(status.HasStatusEffect(victim, surviving.HoldStatus), Is.True);
            Assert.That(SEntMan.System<AlertsSystem>().IsShowingAlert(victim, ElectrodeAlert), Is.True);
        });

        await Pair.RunSeconds(0.55f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(survivingGun).Charge, Is.LessThan(survivingCharge));
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(survivingGun);
            var status = SEntMan.System<StatusEffectsSystem>();
            // A queued removal followed by a new status on the next pulse would also look active.
            // Verify that the shared status entities were never deleted and replaced.
            Assert.That(status.TryGetStatusEffect(victim, settings.SlowStatus, out var slow), Is.True);
            Assert.That(slow, Is.EqualTo(slowEntity));
            Assert.That(status.TryGetStatusEffect(victim, settings.HoldStatus, out var hold), Is.True);
            Assert.That(hold, Is.EqualTo(holdEntity));
            var alerts = SEntMan.System<AlertsSystem>();
            Assert.That(alerts.TryGet(ElectrodeAlert, out var alert), Is.True);
            Assert.That(alerts.ActivateAlert(victim, alert!), Is.True);
        });

        await PoolManager.WaitUntil(Server, () =>
            SEntMan.GetComponent<LinkedStaminaGunComponent>(survivingGun).Electrode == null,
            maxTicks: removalTicks + 5);
        // StatusEffectsSystem removes status entities by deferred deletion.
        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(survivingGun);
            var status = SEntMan.System<StatusEffectsSystem>();
            Assert.That(status.HasStatusEffect(victim, settings.SlowStatus), Is.False);
            Assert.That(status.HasStatusEffect(victim, settings.HoldStatus), Is.False);
            var alerts = SEntMan.System<AlertsSystem>();
            Assert.That(alerts.IsShowingAlert(victim, ElectrodeAlert), Is.False);
            Assert.That(alerts.IsShowingAlert(victim, OtherAlert), Is.True);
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
                // The fixtures use a stationary gun; bound the test by its actual range and fired speed.
                var contact = SEntMan.GetComponent<LinkedElectrodeComponent>(electrode);
                var flightTime = link.Range / contact.FlightSpeed;
                ticks = (int) Math.Ceiling(flightTime / Server.Timing.TickPeriod.TotalSeconds) + 2;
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

        Assert.That(attached, Is.True, "The electrode must attach before it reaches the stationary gun's range.");
    }
}
