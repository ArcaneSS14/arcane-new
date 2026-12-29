using Content.Arcane.Shared.Weapons.Ranged.Modular;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Item;
using Content.Shared.Timing.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HoshiModesTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task BladeDisablesShootingAndRestoresMeleeProfile()
    {
        var weapon = await PlaceInHands("WeaponEnergyHoshi");
        var uid = ToServer(weapon);
        var selector = SEntMan.System<SelectableAmmoSystem>();
        var delay = SEntMan.System<UseDelaySystem>();
        ProtoId<SelectableAmmoPrototype> normal = "HoshiIncinerate";
        ProtoId<SelectableAmmoPrototype> blade = "HoshiBlade";
        float wait = 0;
        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
            Assert.That(component.CurrentlySelected, Is.EqualTo(normal));
            AssertMode(SEntMan, uid, normal, true);
            Assert.That(delay.TryGetDelayInfo(uid, out var info), Is.True);
            wait = (float)info!.Length.TotalSeconds + 0.1f;
        });
        await RunSeconds(wait);

        ProtoId<SelectableAmmoPrototype>[] returnModes = [normal, "HoshiFlare", "HoshiShotgun", "HoshiDisable"];
        foreach (var returnMode in returnModes)
        {
            await Server.WaitAssertion(() =>
            {
                var component = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
                Assert.That(selector.TrySetProto((uid, component), blade), Is.True);
                AssertMode(SEntMan, uid, blade, false);
            });
            await RunUntilSynced();
            await Client.WaitAssertion(() => AssertMode(CEntMan, ToClient(weapon), blade, false));
            await RunSeconds(wait);

            await Server.WaitAssertion(() =>
            {
                var gun = SEntMan.GetComponent<GunComponent>(uid);
                var shot = new ShotAttemptedEvent { User = SPlayer, Used = (uid, gun) };
                SEntMan.EventBus.RaiseLocalEvent(uid, ref shot);
                Assert.That(shot.Cancelled, Is.True, "Blade must reject firing even after the switch delay.");

                // The input hold may be stale if the player exited combat mode while attacking.
                var melee = SEntMan.GetComponent<MeleeWeaponComponent>(uid);
                melee.Attacking = true;
                var component = SEntMan.GetComponent<AmmoSelectorComponent>(uid);
                Assert.That(selector.TrySetProto((uid, component), returnMode), Is.True);
                Assert.That(melee.Attacking, Is.False);
                AssertMode(SEntMan, uid, returnMode, true);
            });
            await RunUntilSynced();
            await Client.WaitAssertion(() => AssertMode(CEntMan, ToClient(weapon), returnMode, true));
            await RunSeconds(wait);

            await Server.WaitAssertion(() =>
            {
                var gun = SEntMan.GetComponent<GunComponent>(uid);
                var shot = new ShotAttemptedEvent { User = SPlayer, Used = (uid, gun) };
                SEntMan.EventBus.RaiseLocalEvent(uid, ref shot);
                Assert.That(shot.Cancelled, Is.False, "Normal firing must be available again after the delay.");
            });
        }
    }

    private static void AssertMode(IEntityManager entMan, EntityUid uid,
        ProtoId<SelectableAmmoPrototype> selected, bool useKey)
    {
        var modes = entMan.GetComponent<ArcaneModularGunModesComponent>(uid);
        var expected = modes.Modes[selected];
        var melee = entMan.GetComponent<MeleeWeaponComponent>(uid);
        Assert.That(entMan.GetComponent<GunComponent>(uid).UseKey, Is.EqualTo(useKey));
        Assert.That(entMan.GetComponent<ItemComponent>(uid).HeldPrefix, Is.EqualTo(expected.Prefix));
        Assert.That(melee.Damage.DamageDict, Is.EqualTo(expected.MeleeDamage!.DamageDict));
        Assert.That(melee.Angle, Is.EqualTo(expected.MeleeAngle!.Value));
        Assert.That(melee.WideAnimationRotation, Is.EqualTo(expected.MeleeWideAnimationRotation!.Value));
        Assert.That(melee.Animation, Is.EqualTo(expected.MeleeAnimation!.Value));
        Assert.That(melee.AnimationRotation, Is.EqualTo(expected.MeleeAnimationRotation!.Value));
        Assert.That(melee.FlipAnimation, Is.EqualTo(expected.MeleeFlipAnimation!.Value));
        Assert.That(melee.MissAnimation, Is.EqualTo(expected.MeleeMissAnimation!.Value));
        Assert.That(melee.WideAnimation.Id, Is.EqualTo("WeaponArcSlash"));
    }
}
