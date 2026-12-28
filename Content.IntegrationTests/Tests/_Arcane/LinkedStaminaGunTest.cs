using System.Linq;
using System.Numerics;
using Content.Arcane.Shared.Weapons.Ranged;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LinkedStaminaGunTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task PaidContactSurvivesHandSelectionAndReleasesWithoutExtendingFall()
    {
        await AddAtmosphere();
        await AddGravity();
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        EntityUid electrode = default;
        string? firingHand = null;
        float capacity = 0;
        var endOfLastFall = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            var cells = SEntMan.System<SharedBatterySystem>();
            capacity = cells.GetCharge(gun).MaxCharge;
            var standard = SEntMan.SpawnEntity("WeaponDisabler", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(capacity, Is.EqualTo(cells.GetCharge(standard).MaxCharge));
            Assert.That(capacity, Is.EqualTo(500));
            SEntMan.DeleteEntity(standard);
            Assert.That(HandSys.IsHolding(SPlayer, gun, out firingHand), Is.True);
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True);
            Assert.That(cells.GetCharge(gun).Charge, Is.EqualTo(capacity * 0.9f).Within(0.01f));

            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Not.Null);
            electrode = link.Electrode!.Value;
        });

        // A real server projectile must reach the adjacent body (do not inject the hit event).
        await Pair.RunSeconds(0.16f);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target, Is.EqualTo(victim));
            Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(victim, link.SlowStatus), Is.True);
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.Zero);
            var other = HandSys.EnumerateHands(SPlayer).First(hand => hand != firingHand);
            Assert.That(HandSys.TrySetActiveHand(SPlayer, other), Is.True);
            Assert.That(link.Electrode, Is.EqualTo(electrode));
        });

        await Pair.RunSeconds(0.45f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge,
                Is.EqualTo(capacity * 0.875f).Within(0.01f));
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.GreaterThan(0));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(victim), Is.False);
        });

        await Pair.RunSeconds(1.6f);
        await Server.WaitAssertion(() =>
        {
            var down = SEntMan.GetComponent<KnockedDownComponent>(victim);
            endOfLastFall = down.NextUpdate;
            Assert.That(endOfLastFall, Is.GreaterThan(Server.Timing.CurTime));
            Assert.That(HandSys.TrySetActiveHand(SPlayer, firingHand), Is.True);
            Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
        });

        await Pair.RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(electrode), Is.True);
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(victim, link.SlowStatus), Is.False);
            Assert.That(SEntMan.GetComponent<KnockedDownComponent>(victim).NextUpdate, Is.EqualTo(endOfLastFall));
        });
    }

    [Test]
    public async Task WallBreaksContactBeforeItCanDealAnotherPulse()
    {
        await AddAtmosphere();
        await AddGravity();
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        for (var x = 1; x <= 3; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, 0))), MapData.Grid);

        EntityUid victim = default;
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            var position = origin.Offset(new Vector2(3, 0));
            victim = SEntMan.SpawnEntity("MobHuman", position);
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)), position), Is.True);
        });
        await Pair.RunSeconds(0.26f);
        await Server.WaitAssertion(() =>
        {
            var active = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(active.Electrode, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(active.Electrode!.Value).Target, Is.EqualTo(victim));
            SEntMan.SpawnEntity("WallSolid", origin.Offset(new Vector2(1, 0)));
        });
        await Pair.RunSeconds(0.62f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.Zero);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(450f));
        });
    }

    [Test]
    public async Task BeamExpirationDisconnectsBeforeTargetCanReturn()
    {
        await AddAtmosphere();
        await AddGravity();
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        var outOfRange = origin.Offset(new Vector2(8, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(outOfRange), MapData.Grid);
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);
        EntityUid electrode = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True);
        });
        await Pair.RunSeconds(0.16f);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Not.Null);
            electrode = link.Electrode!.Value;
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target, Is.EqualTo(victim));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(victim, outOfRange);
        });
        // Native beam updates every 200 ms; expire it before the first 500 ms paid pulse.
        await Pair.RunSeconds(0.24f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(victim, SEntMan.GetCoordinates(TargetCoords));
        });
        await Pair.RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(electrode), Is.True);
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.Zero);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(450f));
        });
    }

    [Test]
    public async Task AdminAndMountedTasersKeepTheirOriginalAmmoProvider()
    {
        await Server.WaitAssertion(() =>
        {
            var origin = SEntMan.GetCoordinates(PlayerCoords);
            var admin = SEntMan.SpawnEntity("WeaponTaserSuper", origin);
            var mech = SEntMan.SpawnEntity("WeaponMechCombatTaser", origin);
            var adminAmmo = SEntMan.GetComponent<BatteryAmmoProviderComponent>(admin);
            var mechAmmo = SEntMan.GetComponent<BatteryAmmoProviderComponent>(mech);

            Assert.That(SEntMan.HasComponent<LinkedStaminaGunComponent>(admin), Is.False);
            Assert.That(adminAmmo.Prototype.Id, Is.EqualTo("BulletTaserSuper"));
            Assert.That(adminAmmo.FireCost, Is.EqualTo(200f));
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(admin).MaxCharge, Is.EqualTo(1000f));
            Assert.That(SEntMan.GetComponent<GunComponent>(admin).FireRate, Is.EqualTo(0.5f));
            Assert.That(SEntMan.HasComponent<LinkedStaminaGunComponent>(mech), Is.False);
            Assert.That(mechAmmo.Prototype.Id, Is.EqualTo("BulletTaser"));
            Assert.That(mechAmmo.FireCost, Is.EqualTo(19f));
            SEntMan.DeleteEntity(mech);
            SEntMan.DeleteEntity(admin);
        });
    }
}
