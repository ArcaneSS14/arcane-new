using Content.Arcane.Shared.Weapons.Ranged;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Alert;
using Content.Shared.Movement.Systems;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Shared.Wizard.Spellblade;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LinkedElectrodeAlertTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private static readonly ProtoId<AlertPrototype> ElectrodeAlert = "LinkedElectrode";

    [Test]
    public async Task OnlyTheLastElectrodeReleasesTheTarget()
    {
        await AddAtmosphere();
        await AddGravity();
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var firstGun = ToServer(await PlaceInHands("WeaponTaser"));
        var otherSide = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(2, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(otherSide), MapData.Grid);

        EntityUid secondShooter = default;
        EntityUid secondGun = default;
        await Server.WaitAssertion(() =>
        {
            secondShooter = SEntMan.SpawnEntity("MobHuman", otherSide);
            secondGun = SEntMan.SpawnEntity("WeaponTaser", otherSide);
            Assert.That(HandSys.TryPickup(secondShooter, secondGun, checkActionBlocker: false), Is.True);
            foreach (var gun in new[] { firstGun, secondGun })
            {
                // The native hand-selection delays are independent of linking and removal.
                var now = SGameTiming.CurTime;
                var weapon = SComp<GunComponent>(gun);
                weapon.NextFire = now;
                SEntMan.DirtyField(gun, weapon, nameof(GunComponent.NextFire));
                if (STryComp<MeleeWeaponComponent>(gun, out var melee))
                {
                    melee.NextAttack = now;
                    SEntMan.DirtyField(gun, melee, nameof(MeleeWeaponComponent.NextAttack));
                }

                // Reach the shared hold before stamina exhaustion can interrupt the victim's removal action.
                var settings = SComp<LinkedStaminaGunComponent>(gun);
                settings.StaminaPerTick = 1f;
                settings.FallDelay = TimeSpan.Zero;
                settings.FallDuration = TimeSpan.FromSeconds(0.1);
            }
        });
        await SetCombatMode(true);

        await FireAtVictim(firstGun, SPlayer);
        await FireAtVictim(secondGun, secondShooter);
        await PoolManager.WaitUntil(Server, () => HasHold(firstGun) && HasHold(secondGun), maxTicks: 90);

        // Immunity can become active while both contacts are already maintaining the same slowdown.
        var pulseTicks = 0;
        await Server.WaitAssertion(() =>
        {
            var link = SComp<LinkedStaminaGunComponent>(firstGun);
            var effects = SEntMan.System<StatusEffectsSystem>();
            var shield = SEntMan.EnsureComponent<ShieldedComponent>(victim);
            shield.AntiStun = false;
            Assert.That(effects.CanAddStatusEffect(victim, link.SlowStatus), Is.True);
            shield.AntiStun = true;
            Assert.That(effects.CanAddStatusEffect(victim, MovementModStatusSystem.TaserSlowdown), Is.True);
            pulseTicks = (int) Math.Ceiling(link.Interval / Server.Timing.TickPeriod) + 2;
        });
        await PoolManager.WaitUntil(Server, () => !HasSlow(firstGun) && !HasSlow(secondGun) &&
            !SEntMan.System<StatusEffectsSystem>().HasStatusEffect(victim, SComp<LinkedStaminaGunComponent>(firstGun).SlowStatus),
            maxTicks: pulseTicks);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HasHold(firstGun) && HasHold(secondGun), Is.True);
            SEntMan.RemoveComponent<ShieldedComponent>(victim);
        });
        await PoolManager.WaitUntil(Server, () => HasSlow(firstGun) && HasSlow(secondGun), maxTicks: pulseTicks);

        EntityUid? slow = null;
        EntityUid? hold = null;
        await Server.WaitAssertion(() =>
        {
            var link = SComp<LinkedStaminaGunComponent>(firstGun);
            var effects = SEntMan.System<StatusEffectsSystem>();
            Assert.That(effects.TryGetStatusEffect(victim, link.SlowStatus, out slow), Is.True);
            Assert.That(effects.TryGetStatusEffect(victim, link.HoldStatus, out hold), Is.True);
            Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
            Assert.That(link.Electrode, Is.Null);
        });
        await RunTicks(2);

        const int removalTicks = 2;
        await Server.WaitAssertion(() =>
        {
            var link = SComp<LinkedStaminaGunComponent>(secondGun);
            Assert.That(link.Electrode, Is.Not.Null);
            var effects = SEntMan.System<StatusEffectsSystem>();
            Assert.That(effects.TryGetStatusEffect(victim, link.SlowStatus, out var remainingSlow), Is.True);
            Assert.That(effects.TryGetStatusEffect(victim, link.HoldStatus, out var remainingHold), Is.True);
            Assert.That(remainingSlow, Is.EqualTo(slow));
            Assert.That(remainingHold, Is.EqualTo(hold));

            var electrode = SComp<EmbeddableProjectileComponent>(link.Electrode!.Value);
            Assert.That(electrode.RemovalTime, Is.Not.Null);
            // Keep the real asynchronous removal without waiting out the authored duration.
            electrode.RemovalTime = (float) (removalTicks * Server.Timing.TickPeriod.TotalSeconds);
            var alerts = SEntMan.System<AlertsSystem>();
            Assert.That(alerts.TryGet(ElectrodeAlert, out var alert), Is.True);
            Assert.That(alerts.ActivateAlert(victim, alert!), Is.True);
            Assert.That(link.Electrode, Is.Not.Null, "Removal must wait for the do-after to finish.");
        });

        await PoolManager.WaitUntil(Server, () => SComp<LinkedStaminaGunComponent>(secondGun).Electrode == null,
            maxTicks: removalTicks + 5);
        // Status-effect entities are deleted at the end of the tick.
        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            var link = SComp<LinkedStaminaGunComponent>(secondGun);
            var effects = SEntMan.System<StatusEffectsSystem>();
            Assert.That(effects.HasStatusEffect(victim, link.SlowStatus), Is.False);
            Assert.That(effects.HasStatusEffect(victim, link.HoldStatus), Is.False);
            Assert.That(SEntMan.System<AlertsSystem>().IsShowingAlert(victim, ElectrodeAlert), Is.False);
        });

        async Task FireAtVictim(EntityUid gun, EntityUid shooter)
        {
            await Server.WaitAssertion(() =>
            {
                var weapon = SEntity<GunComponent>(gun);
                Assert.That(SGun.CanShoot(weapon.Comp), Is.True);
                if (STryComp<MeleeWeaponComponent>(gun, out var melee))
                    Assert.That(melee.NextAttack, Is.LessThanOrEqualTo(SGameTiming.CurTime));
                Assert.That(SGun.AttemptShoot(shooter, weapon, SEntMan.GetCoordinates(TargetCoords)), Is.True);
            });
            await PoolManager.WaitUntil(Server, () =>
                SComp<LinkedStaminaGunComponent>(gun).Electrode is { } electrode &&
                STryComp<LinkedElectrodeComponent>(electrode, out var contact) && contact.Target == victim,
                maxTicks: 30);
        }

        bool HasSlow(EntityUid gun) =>
            SComp<LinkedStaminaGunComponent>(gun).Electrode is { } electrode &&
            STryComp<LinkedElectrodeComponent>(electrode, out var contact) && contact.AppliedSlow != null;

        bool HasHold(EntityUid gun) =>
            SComp<LinkedStaminaGunComponent>(gun).Electrode is { } electrode &&
            STryComp<LinkedElectrodeComponent>(electrode, out var contact) && contact.AppliedHold != null;
    }
}
