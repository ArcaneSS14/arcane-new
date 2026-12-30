using Content.Arcane.Shared.Weapons.Ranged.Modular;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Weapons.AmmoSelector;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HoshiModesTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task LeavingBladeRestoresMeleeAndTheSelectedProjectile()
    {
        const string prototype = WeaponRegressionPrototypes.ModularGun;
        ProtoId<SelectableAmmoPrototype> blade = "HoshiBlade";
        ProtoId<SelectableAmmoPrototype> ranged = "HoshiDisable";
        var weapon = await PlaceInHands(prototype);
        var uid = ToServer(weapon);
        var selector = SEntMan.System<SelectableAmmoSystem>();
        await Server.WaitPost(() =>
        {
            // Isolate mode restrictions from the independent hand-selection and switch cooldowns.
            var delay = SEntMan.System<UseDelaySystem>();
            delay.SetLength(uid, TimeSpan.Zero);
            delay.CancelDelay(SEntity<UseDelayComponent>(uid));
            var melee = SComp<MeleeWeaponComponent>(uid);
            melee.NextAttack = TimeSpan.Zero;
            SEntMan.Dirty(uid, melee);
        });
        await RunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(selector.TrySetProto(SEntity<AmmoSelectorComponent>(uid), blade), Is.True);
            Assert.That(SComp<GunComponent>(uid).UseKey, Is.False);
        });
        await RunTicks(1);
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var item = ToClient(weapon);
            Assert.That(CComp<GunComponent>(item).UseKey, Is.False);
            var definition = CProtoMan.Index<EntityPrototype>(prototype);
            Assert.That(definition.TryComp<MeleeWeaponComponent>(out var defaults, CEntMan.ComponentFactory), Is.True);
            Assert.That(definition.TryComp<ArcaneModularGunModesComponent>(out var modes, CEntMan.ComponentFactory), Is.True);
            var expected = modes!.Modes[blade];
            Assert.That(expected.MeleeDamage, Is.Not.Null);
            Assert.That(expected.MeleeAngle, Is.Not.Null);
            Assert.That(expected.MeleeDamage!.DamageDict, Is.Not.EqualTo(defaults!.Damage.DamageDict));
            Assert.That(expected.MeleeAngle, Is.Not.EqualTo(defaults.Angle));
            var melee = CComp<MeleeWeaponComponent>(item);
            Assert.That(melee.Damage.DamageDict, Is.EqualTo(expected.MeleeDamage.DamageDict));
            Assert.That(melee.Angle, Is.EqualTo(expected.MeleeAngle));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(CanShoot(), Is.False);
            SComp<MeleeWeaponComponent>(uid).Attacking = true;
            Assert.That(selector.TrySetProto(SEntity<AmmoSelectorComponent>(uid), ranged), Is.True);
            AssertRestored(SEntMan, SProtoMan, uid);
        });
        await RunTicks(1);
        await RunUntilSynced();
        await Client.WaitAssertion(() => AssertRestored(CEntMan, CProtoMan, ToClient(weapon)));
        await Server.WaitAssertion(() => Assert.That(CanShoot(), Is.True));

        bool CanShoot()
        {
            Assert.That(SEntMan.System<UseDelaySystem>().IsDelayed(uid), Is.False);
            Assert.That(SComp<MeleeWeaponComponent>(uid).NextAttack, Is.LessThanOrEqualTo(SGameTiming.CurTime));
            var shot = new ShotAttemptedEvent { User = SPlayer, Used = SEntity<GunComponent>(uid) };
            SEntMan.EventBus.RaiseLocalEvent(uid, ref shot);
            return !shot.Cancelled;
        }

        void AssertRestored(IEntityManager entities, IPrototypeManager prototypes, EntityUid item)
        {
            var melee = entities.GetComponent<MeleeWeaponComponent>(item);
            Assert.That(prototypes.Index<EntityPrototype>(prototype).TryComp<MeleeWeaponComponent>(out var defaults,
                entities.ComponentFactory), Is.True);
            Assert.That(melee.Damage.DamageDict, Is.EqualTo(defaults!.Damage.DamageDict));
            Assert.That(melee.Angle, Is.EqualTo(defaults.Angle));
            Assert.That(melee.Attacking, Is.False);
            Assert.That(entities.GetComponent<GunComponent>(item).UseKey, Is.True);
            Assert.That(entities.GetComponent<BatteryAmmoProviderComponent>(item).Prototype.Id,
                Is.EqualTo(prototypes.Index(ranged).ProtoId));
        }
    }
}
