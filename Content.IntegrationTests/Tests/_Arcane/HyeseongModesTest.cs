using Content.Arcane.Shared.Weapons.Ranged.M82;
using Content.Arcane.Shared.Weapons.Ranged.Modular;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Clothing.Components;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Timing.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HyeseongModesTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SwitchModesPreservesChargeAndSynchronizesClient()
    {
        var weapon = await PlaceInHands("WeaponEnergyHyeseong");
        var uid = ToServer(weapon);
        var selector = SEntMan.System<SelectableAmmoSystem>();
        var battery = SEntMan.System<SharedBatterySystem>();
        var delay = SEntMan.System<UseDelaySystem>();
        var wieldable = SEntMan.System<SharedWieldableSystem>();
        var modes = new (string Id, string Prefix, SelectiveFire Fire)[]
        {
            ("HyeseongKill", "kill", SelectiveFire.Burst),
            ("HyeseongMarksman", "sniper", SelectiveFire.SemiAuto),
            ("HyeseongDisable", "disabler", SelectiveFire.FullAuto),
            ("HyeseongLauncher", "launcher", SelectiveFire.SemiAuto),
            ("HyeseongShotgun", "shot", SelectiveFire.SemiAuto),
        };

        float wait = 0;
        float maxCharge = 0;
        float partialCharge = 0;
        float basePvs = 0;
        await Server.WaitAssertion(() =>
        {
            var charge = battery.GetCharge(uid);
            maxCharge = charge.MaxCharge;
            Assert.That(charge.Charge, Is.EqualTo(maxCharge));
            AssertMode(SEntMan, SProtoMan, uid, modes[0], false, maxCharge, maxCharge);
            partialCharge = maxCharge * 0.43f;
            battery.SetCharge(uid, partialCharge);
            Assert.That(wieldable.TryWield(uid, SPlayer), Is.True);
            Assert.That(SEntMan.GetComponent<WieldableComponent>(uid).Wielded, Is.True);
            AssertMode(SEntMan, SProtoMan, uid, modes[0], true, partialCharge, maxCharge);
            Assert.That(delay.TryGetDelayInfo(uid, out var info), Is.True);
            Assert.That(info!.Length, Is.GreaterThan(TimeSpan.Zero));
            wait = (float)info.Length.TotalSeconds + 0.1f;

            Assert.That(SEntMan.HasComponent<ArcaneAimComponent>(uid), Is.False);
            basePvs = SEntMan.GetComponent<EyeComponent>(SPlayer).PvsScale;
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => AssertMode(CEntMan, CProtoMan, ToClient(weapon), modes[0], true, partialCharge, maxCharge));
        await RunSeconds(wait);

        for (var i = 1; i < modes.Length; i++)
        {
            var mode = modes[i];
            var next = modes[(i + 1) % modes.Length];
            float charge = 0;
            await Server.WaitAssertion(() =>
            {
                var component = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
                Assert.That(delay.IsDelayed(uid), Is.False);
                charge = battery.GetCharge(uid).Charge;
                Assert.That(selector.TrySetProto((uid, component), new ProtoId<SelectableAmmoPrototype>(mode.Id)), Is.True);
                Assert.That(battery.GetCharge(uid).Charge, Is.EqualTo(charge));
                AssertMode(SEntMan, SProtoMan, uid, mode, true, charge, maxCharge);
                Assert.That(delay.IsDelayed(uid), Is.True);
                Assert.That(selector.TrySetProto((uid, component), new ProtoId<SelectableAmmoPrototype>(next.Id)), Is.False);
                Assert.That(component.CurrentlySelected?.Id, Is.EqualTo(mode.Id));
                var scopeBonus = mode.Id == "HyeseongMarksman" ? 0.4f : 0f;
                Assert.That(SEntMan.GetComponent<EyeComponent>(SPlayer).PvsScale,
                    Is.EqualTo(basePvs + scopeBonus).Within(0.001f));
            });
            await RunUntilSynced();
            await Client.WaitAssertion(() => AssertMode(CEntMan, CProtoMan, ToClient(weapon), mode, true, charge, maxCharge));
            await RunSeconds(wait);
            if (mode.Id == "HyeseongMarksman")
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(wieldable.TryUnwield(uid, SPlayer), Is.True);
                    Assert.That(SEntMan.GetComponent<EyeComponent>(SPlayer).PvsScale, Is.EqualTo(basePvs).Within(0.001f));
                });
                await RunUntilSynced();
                await Client.WaitAssertion(() =>
                {
                    var item = ToClient(weapon);
                    var scope = CEntMan.GetComponent<CursorOffsetRequiresWieldComponent>(item);
                    Assert.That(CEntMan.System<SharedWieldableSystem>().IsWieldedCursorScopeActive((item, scope)), Is.False);
                });
                await Server.WaitAssertion(() =>
                {
                    Assert.That(wieldable.TryWield(uid, SPlayer), Is.True);
                    Assert.That(SEntMan.GetComponent<EyeComponent>(SPlayer).PvsScale, Is.EqualTo(basePvs + 0.4f).Within(0.001f));
                });
                await RunSeconds(wait);
            }
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(wieldable.TryUnwield(uid, SPlayer), Is.True);
            Assert.That(SEntMan.GetComponent<ItemComponent>(uid).HeldPrefix, Is.EqualTo("shot"));
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<ItemComponent>(ToClient(weapon)).HeldPrefix, Is.EqualTo("shot")));
    }

    [TestCase("WeaponEnergyHyeseong", "HyeseongLauncher", "HyeseongDisable")]
    [TestCase("WeaponEnergyHoshi", "HoshiIncinerate", "HoshiShotgun")]
    public async Task SwitchModesWhileRecharging(string weaponId, string originalMode, string newMode)
    {
        await AddAtmosphere();
        await AddGravity();
        var weapon = await PlaceInHands(weaponId);
        var uid = ToServer(weapon);
        var selector = SEntMan.System<SelectableAmmoSystem>();
        var battery = SEntMan.System<SharedBatterySystem>();
        var wieldable = SEntMan.System<SharedWieldableSystem>();

        await Server.WaitAssertion(() =>
        {
            if (SEntMan.HasComponent<WieldableComponent>(uid))
                Assert.That(wieldable.TryWield(uid, SPlayer), Is.True);
        });
        await SetCombatMode(true);
        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(selector.TrySetProto((uid, component), new ProtoId<SelectableAmmoPrototype>(originalMode)), Is.True);
        });
        await RunSeconds(2f);

        var oldCost = SProtoMan.Index<SelectableAmmoPrototype>(originalMode).FireCost;
        var newCost = SProtoMan.Index<SelectableAmmoPrototype>(newMode).FireCost;
        float startingCharge = 0;
        float oldThreshold = 0;
        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            var provider = SEntMan.GetComponent<BatteryAmmoProviderComponent>(uid);
            var rechargeRate = SEntMan.GetComponent<BatterySelfRechargerComponent>(uid).AutoRechargeRate;
            startingCharge = newCost - Math.Min(newCost / 2f, rechargeRate * 2f);
            oldThreshold = (MathF.Floor(startingCharge / oldCost) + 1) * oldCost;
            Assert.That(oldThreshold, Is.GreaterThan(newCost));

            // Set a partial charge during active self-recharge, so the provider's
            // next update belongs to the old mode and is still in the future.
            battery.SetCharge(uid, startingCharge);
            Assert.That(provider.NextUpdate, Is.GreaterThan(Server.Timing.CurTime));

            Assert.That(selector.TrySetProto((uid, component), new ProtoId<SelectableAmmoPrototype>(newMode)), Is.True);
            Assert.That(battery.GetCharge(uid).Charge, Is.EqualTo(startingCharge));
            Assert.That(SGun.GetAmmoCount(uid), Is.Zero);
        });

        // Cross the selected mode's first threshold and the switch delay,
        // without reaching the previously scheduled threshold.
        await RunSeconds(4f);
        await Server.WaitAssertion(() =>
        {
            var charge = battery.GetCharge(uid).Charge;
            Assert.That(charge, Is.GreaterThanOrEqualTo(newCost).And.LessThan(oldThreshold));
            Assert.That(SGun.GetAmmoCount(uid), Is.EqualTo(1));
            Assert.That(SGun.AttemptShoot(SPlayer,
                (uid, SEntMan.GetComponent<GunComponent>(uid)), SEntMan.GetCoordinates(TargetCoords)), Is.True);
            Assert.That(battery.GetCharge(uid).Charge, Is.EqualTo(charge - newCost).Within(0.001f));
            Assert.That(SGun.GetAmmoCount(uid), Is.Zero);
        });
    }

    [Test]
    public async Task LosingRequiredGripCancelsAcceptedBurst()
    {
        await AddAtmosphere();
        await AddGravity();
        var uid = ToServer(await PlaceInHands("WeaponEnergyHyeseong"));
        var wieldable = SEntMan.System<SharedWieldableSystem>();
        var battery = SEntMan.System<SharedBatterySystem>();
        var selector = SEntMan.System<SelectableAmmoSystem>();
        await Server.WaitAssertion(() => Assert.That(wieldable.TryWield(uid, SPlayer), Is.True));
        await SetCombatMode(true);
        await RunSeconds(2f);

        float chargeAfterFirst = 0;
        await Server.WaitAssertion(() =>
        {
            var gun = SEntMan.GetComponent<GunComponent>(uid);
            Assert.That(SGun.AttemptShoot(SPlayer, (uid, gun), SEntMan.GetCoordinates(TargetCoords)), Is.True);
            Assert.That(gun.BurstActivated, Is.True);
            Assert.That(gun.BurstShotsCount, Is.EqualTo(1));
            chargeAfterFirst = battery.GetCharge(uid).Charge;
            Assert.That(wieldable.TryUnwield(uid, SPlayer), Is.True);
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var gun = SEntMan.GetComponent<GunComponent>(uid);
            Assert.That(gun.BurstActivated, Is.False);
            Assert.That(gun.BurstShotsCount, Is.Zero);
            Assert.That(wieldable.TryWield(uid, SPlayer), Is.True);
        });

        // The one-second wield delay ends before self-recharge resumes at three seconds.
        await RunSeconds(1.25f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(battery.GetCharge(uid).Charge, Is.EqualTo(chargeAfterFirst).Within(0.001f));
            var modes = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(selector.TrySetProto((uid, modes), new ProtoId<SelectableAmmoPrototype>("HyeseongMarksman")), Is.True);
        });
    }

    private static void AssertMode(IEntityManager entMan, IPrototypeManager protoMan, EntityUid uid,
        (string Id, string Prefix, SelectiveFire Fire) expected, bool wielded, float charge, float maxCharge)
    {
        var selector = entMan.GetComponent<AmmoSelectorComponent>(uid);
        var mode = protoMan.Index<SelectableAmmoPrototype>(expected.Id);
        var provider = entMan.GetComponent<BatteryAmmoProviderComponent>(uid);
        var gun = entMan.GetComponent<GunComponent>(uid);
        Assert.That(selector.CurrentlySelected?.Id, Is.EqualTo(expected.Id));
        var cursorScope = entMan.GetComponent<CursorOffsetRequiresWieldComponent>(uid);
        Assert.That(entMan.System<SharedWieldableSystem>().IsWieldedCursorScopeActive((uid, cursorScope)),
            Is.EqualTo(wielded && expected.Id == "HyeseongMarksman"));
        // Prototype is not auto-networked on the provider; selected mode must restore it on the client.
        Assert.That(provider.Prototype.Id, Is.EqualTo(mode.ProtoId));
        Assert.That(provider.FireCost, Is.EqualTo(mode.FireCost));
        Assert.That(provider.Shots, Is.EqualTo((int)(charge / mode.FireCost)));
        Assert.That(provider.Capacity, Is.EqualTo((int)(maxCharge / mode.FireCost)));
        Assert.That(gun.SelectedMode, Is.EqualTo(expected.Fire));
        Assert.That(gun.AvailableModes, Is.EqualTo(expected.Fire));
        Assert.That(entMan.GetComponent<ItemComponent>(uid).HeldPrefix,
            Is.EqualTo(wielded ? $"{expected.Prefix}-wielded" : expected.Prefix));
        Assert.That(entMan.GetComponent<ClothingComponent>(uid).EquippedPrefix, Is.EqualTo(expected.Prefix));
        var settings = entMan.GetComponent<ArcaneModularGunModesComponent>(uid).Modes[new ProtoId<SelectableAmmoPrototype>(expected.Id)];
        if (expected.Id == "HyeseongKill")
        {
            Assert.That(gun.ShotsPerBurstModified, Is.EqualTo(settings.ShotsPerBurst ?? gun.ShotsPerBurst));
            Assert.That(gun.BurstFireRateModified, Is.EqualTo(settings.BurstFireRate ?? gun.BurstFireRate));
            Assert.That(gun.BurstCooldownModified, Is.EqualTo(settings.BurstCooldown ?? gun.BurstCooldown).Within(0.001f));
        }
        if (expected.Id == "HyeseongLauncher")
            Assert.That(gun.ProjectileSpeedModified, Is.EqualTo(gun.ProjectileSpeed * settings.ProjectileSpeedMultiplier).Within(0.001f));
    }
}
