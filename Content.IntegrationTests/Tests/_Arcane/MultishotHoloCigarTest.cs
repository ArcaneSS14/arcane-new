using Content.Goobstation.Common.HoloCigar;
using Content.Goobstation.Common.Weapons.Multishot;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Timing.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.CCVar;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class MultishotHoloCigarTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task NativePairAndCigarAfterPickupRestoreOriginalModifiers()
    {
        // Compare only the multishot and cigar modifiers, without shooting skill variation.
        await OverrideCVar(Side.Server, TraumaCVars.SkillsEnabled, false);
        var first = await PlaceInHands("WeaponPistolMk58");
        Angle singleAngle = default;
        await Server.WaitAssertion(() =>
        {
            singleAngle = SComp<GunComponent>(ToServer(first)).MaxAngleModified;
        });

        var second = await PickupSecond(first, "WeaponPistolMk58");
        Angle pairedAngle = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MultishotComponent>(ToServer(first)).MultishotAffected, Is.True);
            Assert.That(SComp<MultishotComponent>(ToServer(second)).MultishotAffected, Is.True);
            pairedAngle = SComp<GunComponent>(ToServer(first)).MaxAngleModified;
            Assert.That(pairedAngle.Degrees, Is.EqualTo(singleAngle.Degrees * 2 + 20).Within(0.01));
        });

        await SetCombatMode(true);
        await AssertInputConsumes(first, second, true);
        await AssertInputConsumes(first, second, true);

        await EquipCigar();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TheManWhoSoldTheWorldComponent>(SPlayer).Active, Is.True);
            Assert.That(SComp<GunComponent>(ToServer(first)).MaxAngleModified.Degrees,
                Is.EqualTo(singleAngle.Degrees).Within(0.01));
        });

        await AssertInputConsumes(first, second, true);
        await RemoveCigar();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<TheManWhoSoldTheWorldComponent>(SPlayer), Is.False);
            Assert.That(SComp<GunComponent>(ToServer(first)).MaxAngleModified.Degrees,
                Is.EqualTo(pairedAngle.Degrees).Within(0.01));
            Assert.That(SComp<MultishotComponent>(ToServer(first)).MissChance, Is.EqualTo(0.2f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MixedPairOnlyWorksWithCigarAndDoesNotTransferEligibility(bool cigarBeforePickup)
    {
        if (cigarBeforePickup)
            await EquipCigar();

        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponShotgunSawn");
        await Server.WaitAssertion(() =>
            Assert.That(SHasComp<MultishotComponent>(ToServer(second)), Is.False));
        await SetCombatMode(true);

        if (!cigarBeforePickup)
        {
            await AssertInputConsumes(first, second, false);
            await EquipCigar();
        }

        await AssertInputConsumes(first, second, true);

        // A cigar-only gun handed off while the effect is still active must not carry it to another user.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TheManWhoSoldTheWorldComponent>(SPlayer).Active, Is.True);
            var other = SSpawnAtPosition("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryDrop(SPlayer, ToServer(second), checkActionBlocker: false), Is.True);
            Assert.That(HandSys.TryPickupAnyHand(other, ToServer(second), checkActionBlocker: false), Is.True);
            Assert.That(SHasComp<TheManWhoSoldTheWorldComponent>(other), Is.False);
            Assert.That(SHasComp<MultishotComponent>(ToServer(second)), Is.False);
            Assert.That(HandSys.TryDrop(other, ToServer(second), checkActionBlocker: false), Is.True);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, ToServer(second), checkActionBlocker: false), Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, ToServer(first), out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
        });

        await RemoveCigar();
        await AssertInputConsumes(first, second, false);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<MultishotComponent>(ToServer(second)), Is.False);
            Assert.That(SComp<MultishotComponent>(ToServer(first)).MultishotAffected, Is.False);
        });
    }

    [Test]
    public async Task HardWieldGateRemainsWithoutCigar()
    {
        var shotgun = await PlaceInHands("WeaponShotgunDoubleBarreled");
        var pistol = await PickupSecond(shotgun, "WeaponPistolMk58");
        await Server.WaitAssertion(() =>
            Assert.That(SHasComp<GunRequiresWieldComponent>(ToServer(shotgun)), Is.True));
        await SetCombatMode(true);
        await AssertInputConsumes(shotgun, pistol, false, firstShoots: false);

        await EquipCigar();
        await AssertInputConsumes(shotgun, pistol, true);
        await RemoveCigar();
        await AssertInputConsumes(shotgun, pistol, false, firstShoots: false);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task HeldTriggerObeysContinuousForBothPistols(bool continuous)
    {
        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolMk58");
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        var firstAmmo = SGun.GetAmmoCount(ToServer(first));
        var secondAmmo = SGun.GetAmmoCount(ToServer(second));

        Task SendInput(EntityEventArgs message) =>
            Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(message));
        var pull = new RequestShootEvent { Gun = first, Coordinates = TargetCoords, Continuous = continuous };

        // Advance only the server between requests: the headless client's idle key must not inject a release.
        await SendInput(pull);
        await Server.WaitRunTicks(STiming.TickRate);
        await SendInput(pull);
        await Server.WaitRunTicks(STiming.TickRate);
        var heldShots = continuous ? 2 : 1;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - heldShots));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - heldShots));
        });

        await SendInput(new RequestStopShootEvent { Gun = first });
        await SendInput(pull);
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - heldShots - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - heldShots - 1));
        });
    }

    [Test]
    public async Task ReleasedOffhandBurstPlaysEveryLocalShot()
    {
        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolG22");
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        var firstAmmo = SGun.GetAmmoCount(ToServer(first));
        var secondAmmo = SGun.GetAmmoCount(ToServer(second));
        var sounds = new HashSet<EntityUid>();
        await Client.WaitPost(() =>
        {
            CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = first, Coordinates = TargetCoords });
            CEntMan.RaisePredictiveEvent(new RequestStopShootEvent { Gun = first });
        });

        for (var tick = 0; tick < STiming.TickRate; tick++)
        {
            await Client.WaitPost(() =>
            {
                var primary = (SoundPathSpecifier) CEntMan.GetComponent<GunComponent>(ToClient(first)).SoundGunshotModified;
                var secondary = (SoundPathSpecifier) CEntMan.GetComponent<GunComponent>(ToClient(second)).SoundGunshotModified;
                foreach (var audio in CEntMan.EntityQuery<AudioComponent>())
                {
                    if ((audio.FileName == primary.Path.ToString() || audio.FileName == secondary.Path.ToString()) &&
                        CEntMan.GetNetEntity(audio.Owner).IsClientSide())
                        sounds.Add(audio.Owner);
                }
            });
            await RunTicks(1);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - 2));
        });
        Assert.That(sounds.Count, Is.EqualTo(3), "One local shot sound per server shot, including the offhand follow-up.");
    }

    [Test]
    public async Task ReleasingBlockedPrimaryResetsOnlyHandThatFired()
    {
        var primary = await PlaceInHands("WeaponEnergyHoshi");
        var secondary = await PickupSecond(primary, "WeaponPistolMk58");
        await EquipCigar();
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            // Use the same native delay that blocks Hoshi's trigger during a mode transition.
            var delay = SEntMan.System<UseDelaySystem>();
            delay.SetLength(ToServer(primary), TimeSpan.FromSeconds(10));
            Assert.That(delay.TryResetDelay(ToServer(primary)), Is.True);
        });
        await RunTicks(5);
        var ammo = SGun.GetAmmoCount(ToServer(secondary));
        for (var clicks = 1; clicks <= 2; clicks++)
        {
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(
                new RequestShootEvent { Gun = primary, Coordinates = TargetCoords }));
            // The key is physically up. Do not mask the bug with a synthetic Stop event.
            await Pair.RunSeconds(1f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<GunComponent>(ToServer(primary)).ShotCounter, Is.Zero);
                Assert.That(SGun.GetAmmoCount(ToServer(secondary)), Is.EqualTo(ammo - clicks));
                Assert.That(SComp<GunComponent>(ToServer(secondary)).ShotCounter, Is.Zero);
            });
        }
    }

    private async Task<NetEntity> PickupSecond(NetEntity first, string prototype)
    {
        await AddAtmosphere();
        TargetCoords = SEntMan.GetNetCoordinates(
            Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(8f, 0f)), MapData.MapUid));
        NetEntity second = default;
        await Server.WaitAssertion(() =>
        {
            var item = SSpawnAtPosition(prototype, SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, checkActionBlocker: false), Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, ToServer(first), out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(ToServer(first)));
            foreach (var gun in new[] { ToServer(first), item })
            {
                if (SEntMan.TryGetComponent<ChamberMagazineAmmoProviderComponent>(gun, out var chamber) && chamber.BoltClosed == false)
                {
                    SGun.UseChambered(gun, chamber, SPlayer);
                    Assert.That(chamber.BoltClosed, Is.True);
                }
            }
            second = SEntMan.GetNetEntity(item);
        });
        await RunTicks(5);
        return second;
    }

    private async Task EquipCigar()
    {
        await Server.WaitAssertion(() =>
        {
            var cigar = SSpawnAtPosition("HoloCigar", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, cigar, "mask", force: true), Is.True);
            Assert.That(SHasComp<TheManWhoSoldTheWorldComponent>(SPlayer), Is.True);
        });
        await RunTicks(5);
    }

    private async Task RemoveCigar()
    {
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(SPlayer, "mask", force: true), Is.True));
        await RunTicks(5);
    }

    private async Task AssertInputConsumes(NetEntity first, NetEntity second, bool secondShoots, bool firstShoots = true)
    {
        await Pair.RunSeconds(2f);
        var firstAmmo = 0;
        var secondAmmo = 0;
        await Server.WaitAssertion(() =>
        {
            firstAmmo = SGun.GetAmmoCount(ToServer(first));
            secondAmmo = SGun.GetAmmoCount(ToServer(second));
            Assert.That(firstAmmo, Is.GreaterThan(0));
            Assert.That(secondAmmo, Is.GreaterThan(0));
        });
        await Client.WaitPost(() =>
        {
            CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = first, Coordinates = TargetCoords });
            CEntMan.RaisePredictiveEvent(new RequestStopShootEvent { Gun = first });
        });
        await RunTicks(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - (firstShoots ? 1 : 0)));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - (secondShoots ? 1 : 0)));
        });
    }
}
