using System.Linq;
using Content.Arcane.Shared.Sprinting;
using Content.Goobstation.Common.HoloCigar;
using Content.Goobstation.Common.Weapons.Multishot;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Content.Shared.Timing.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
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
        await Client.WaitAssertion(() => Assert.That(CEntMan.ComponentFactory.TryGetRegistration("MissChance", out _), Is.False));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.ComponentFactory.TryGetRegistration("MissChance", out _), Is.False);
            singleAngle = SComp<GunComponent>(ToServer(first)).MaxAngleModified;
            Assert.That(SGun.GetRecoilModifiers(ToServer(first), SPlayer).FlatAngle.Degrees, Is.Zero);
        });

        var second = await PickupSecond(first, "WeaponPistolMk58");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MultishotComponent>(ToServer(first)).MultishotAffected, Is.True);
            Assert.That(SComp<MultishotComponent>(ToServer(second)).MultishotAffected, Is.True);
            Assert.That(SComp<GunComponent>(ToServer(first)).MaxAngleModified, Is.EqualTo(singleAngle));
            var recoil = SGun.GetRecoilModifiers(ToServer(first), SPlayer);
            Assert.That(recoil.Modifier, Is.EqualTo(1f));
            Assert.That(recoil.Apply(singleAngle).Degrees, Is.EqualTo(singleAngle.Degrees + 7.5).Within(0.01));
        });

        await SetCombatMode(true);
        await AssertInputConsumes(first, second, true);
        await AssertInputConsumes(first, second, true);

        await EquipCigar();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TheManWhoSoldTheWorldComponent>(SPlayer).Active, Is.True);
            Assert.That(SComp<GunComponent>(ToServer(first)).MaxAngleModified, Is.EqualTo(singleAngle));
            Assert.That(SGun.GetRecoilModifiers(ToServer(first), SPlayer).FlatAngle.Degrees, Is.Zero);
        });

        await AssertInputConsumes(first, second, true);
        await RemoveCigar();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<TheManWhoSoldTheWorldComponent>(SPlayer), Is.False);
            Assert.That(SComp<GunComponent>(ToServer(first)).MaxAngleModified, Is.EqualTo(singleAngle));
            Assert.That(SGun.GetRecoilModifiers(ToServer(first), SPlayer).FlatAngle.Degrees, Is.EqualTo(7.5).Within(0.01));
        });
    }

    [TestCase("WeaponPistolMk58", 7.5, 7.5)]
    [TestCase("WeaponRifleLecter", 15.0, 15.0)]
    [TestCase("WeaponPistolDualetta", 0.0, 7.5)]
    public async Task PairedSpreadStacksAdditivelyWithSprinting(string prototype, double pairSpread, double sprintSpread)
    {
        await OverrideCVar(Side.Server, TraumaCVars.SkillsEnabled, false);
        var first = await PlaceInHands(prototype);
        await PickupSecond(first, prototype);

        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(first);
            var gun = SComp<GunComponent>(uid);
            var sprinter = SEntMan.EnsureComponent<SprinterComponent>(SPlayer);
            Assert.That(sprinter.IsSprinting, Is.False);
            var baseAngle = gun.MaxAngleModified;
            var stationary = SGun.GetRecoilModifiers(uid, SPlayer);
            Assert.That(stationary.Modifier, Is.EqualTo(1f));
            Assert.That(stationary.FlatAngle.Degrees, Is.EqualTo(pairSpread).Within(0.01));
            Assert.That(stationary.Apply(baseAngle).Degrees, Is.EqualTo(baseAngle.Degrees + pairSpread).Within(0.01));

            // Exercise the real recoil event on a sprinting holder, without coupling it to movement or stamina.
            sprinter.IsSprinting = true;
            try
            {
                var sprinting = SGun.GetRecoilModifiers(uid, SPlayer);
                Assert.That(sprinting.Modifier, Is.EqualTo(1.3f).Within(0.001));
                Assert.That(sprinting.FlatAngle.Degrees, Is.EqualTo(pairSpread + sprintSpread).Within(0.01));
                Assert.That(sprinting.Apply(baseAngle).Degrees,
                    Is.EqualTo(baseAngle.Degrees * 1.3 + pairSpread + sprintSpread).Within(0.01));
            }
            finally
            {
                sprinter.IsSprinting = false;
            }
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
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - (continuous ? 1 : 0)));
        });

        await SendInput(new RequestStopShootEvent { Gun = first });
        await SendInput(pull);
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - (continuous ? 2 : 1)));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - 1));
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
        await Client.WaitPost(() =>
        {
            CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = first, Coordinates = TargetCoords });
            CEntMan.RaisePredictiveEvent(new RequestStopShootEvent { Gun = first });
        });
        await Pair.RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo));
        });

        var sounds = new HashSet<EntityUid>();
        var expectedReady = TimeSpan.Zero;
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
            if (tick == 1)
            {
                await Server.WaitAssertion(() =>
                {
                    var burst = SComp<GunComponent>(ToServer(second));
                    Assert.That(burst.BurstActivated, Is.True);
                    expectedReady = burst.NextFire + TimeSpan.FromSeconds(1f / burst.BurstFireRateModified) *
                        (burst.ShotsPerBurstModified - burst.BurstShotsCount) + TimeSpan.FromSeconds(burst.BurstCooldownModified);
                    Assert.That(HandSys.TryDrop(SPlayer, ToServer(first), checkActionBlocker: false), Is.True);
                    Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
                });
            }

            if (tick == 5)
            {
                await Client.WaitAssertion(() =>
                    Assert.That(CEntMan.System<SharedHandsSystem>().GetActiveItem(CPlayer), Is.Null));
            }
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - 2));
            Assert.That(SComp<GunComponent>(ToServer(second)).NextFire, Is.EqualTo(expectedReady),
                "Releasing the key must not re-anchor the accepted burst to a later tick.");
        });
        Assert.That(sounds.Count, Is.EqualTo(2), "One local sound for each bullet of the accepted offhand burst.");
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

    [TestCase("WeaponPistolG22", true, 2)]
    [TestCase("WeaponSubMachineGunC20r", false, 1)]
    public async Task IdenticalPairsKeepTheSingleGunCadence(string prototype, bool continuous, int groupSize)
    {
        await OverrideCVar(Side.Server, TraumaCVars.SkillsEnabled, false);
        var first = await PlaceInHands(prototype);
        var second = await PickupSecond(first, prototype);
        await SetCombatMode(true);
        await Server.WaitAssertion(() =>
            Assert.That(HandSys.TryDrop(SPlayer, ToServer(second), checkActionBlocker: false), Is.True));
        await RunTicks(5);
        var single = await RecordShots(first, null, 8, continuous);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, ToServer(second), checkActionBlocker: false), Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, ToServer(first), out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
        });
        await RunTicks(5);
        var paired = await RecordShots(first, second, 8, continuous);

        Assert.That(paired.Select(shot => shot.Hand), Is.EqualTo(Enumerable.Range(0, 8).Select(i => i / groupSize % 2)));
        for (var i = 0; i < paired.Count; i++)
        {
            // Different starting ticks can straddle the same fractional deadline by a single 100 ns rounding.
            var tickTolerance = continuous ? 0 : 1;
            Assert.That(paired[i].Tick, Is.EqualTo(single[i].Tick).Within(tickTolerance));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task FormingPairDoesNotEraseAcceptedSoloInput(bool releaseBeforePickup)
    {
        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolMk58");
        await SetCombatMode(true);
        await Server.WaitAssertion(() =>
            Assert.That(HandSys.TryDrop(SPlayer, ToServer(second), checkActionBlocker: false), Is.True));
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks(targetDelta: 0);
        var a = SGun.GetAmmoCount(ToServer(first));
        var b = SGun.GetAmmoCount(ToServer(second));
        var pull = new RequestShootEvent { Gun = first, Coordinates = TargetCoords };
        Task Release() => Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new RequestStopShootEvent { Gun = first }));

        await HoldWithoutRelease(pull, 1);
        if (releaseBeforePickup)
            await Release();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(a - 1));
            Assert.That(SComp<GunComponent>(ToServer(first)).NextFire, Is.GreaterThan(STiming.CurTime + TimeSpan.FromSeconds(TickPeriod)));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, ToServer(second), checkActionBlocker: false), Is.True);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(ToServer(first)));
            Assert.That(SComp<GunComponent>(ToServer(second)).NextFire, Is.LessThanOrEqualTo(STiming.CurTime));
        });
        await HoldWithoutRelease(pull, 1);
        await Server.WaitAssertion(() => Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(b)));

        await HoldWithoutRelease(pull, STiming.TickRate);
        var total = SGun.GetAmmoCount(ToServer(first)) + SGun.GetAmmoCount(ToServer(second));
        Assert.That(total, Is.EqualTo(a + b - (releaseBeforePickup ? 2 : 1)));
        await Release();
        await HoldWithoutRelease(pull, 1);
        await Server.WaitAssertion(() =>
            Assert.That(SGun.GetAmmoCount(ToServer(first)) + SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(total - 1)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FormingPairPreservesDryPressOrInterruptedBurst(bool startedBurst)
    {
        var first = await PlaceInHands(startedBurst ? "WeaponPistolG22" : "WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolMk58");
        var primary = ToServer(first);
        var secondary = ToServer(second);
        await SetCombatMode(true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.TryDrop(SPlayer, secondary, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(primary, SharedGunSystem.MagazineSlot, null, out _), Is.True);
            if (!startedBurst)
                SGun.UseChambered(primary, SComp<ChamberMagazineAmmoProviderComponent>(primary), SPlayer);
            Assert.That(SGun.GetAmmoCount(primary), Is.EqualTo(startedBurst ? 1 : 0));
        });
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks(targetDelta: 0);
        var before = SGun.GetAmmoCount(secondary);
        var pull = new RequestShootEvent { Gun = first, Coordinates = TargetCoords, Continuous = startedBurst };
        var gun = SComp<GunComponent>(primary);
        int TicksToDeadline() => (int) Math.Ceiling((gun.NextFire - STiming.CurTime).TotalSeconds / TickPeriod) + 1;

        await HoldWithoutRelease(pull, 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(gun.BurstActivated, Is.EqualTo(startedBurst));
            Assert.That(SGun.GetAmmoCount(primary), Is.Zero);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, secondary, checkActionBlocker: false), Is.True);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(primary));
            Assert.That(SComp<GunComponent>(secondary).NextFire, Is.LessThanOrEqualTo(STiming.CurTime));
        });
        if (startedBurst)
            await Server.WaitRunTicks(TicksToDeadline()); // The accepted burst now runs out of rounds.

        await Server.WaitAssertion(() =>
        {
            Assert.That(gun.BurstActivated, Is.False);
            Assert.That(TicksToDeadline(), Is.GreaterThan(3));
        });
        await HoldWithoutRelease(pull, 1);
        await Server.WaitAssertion(() => Assert.That(SGun.GetAmmoCount(secondary), Is.EqualTo(before)));
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestStopShootEvent { Gun = first }));
        await HoldWithoutRelease(pull, 1);
        if (startedBurst)
        {
            // A release cannot shorten the accepted burst; a lone dry click has no shared firing cooldown.
            await Server.WaitAssertion(() => Assert.That(SGun.GetAmmoCount(secondary), Is.EqualTo(before)));
            await Server.WaitRunTicks(TicksToDeadline());
            await HoldWithoutRelease(pull, 1);
        }
        await Server.WaitAssertion(() => Assert.That(SGun.GetAmmoCount(secondary), Is.EqualTo(before - 1)));
    }

    [Test]
    public async Task EmptyPairConsumesOnePressAndOneDrySound()
    {
        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolMk58");
        await SetCombatMode(true);
        await Server.WaitAssertion(() =>
        {
            foreach (var uid in new[] { ToServer(first), ToServer(second) })
            {
                Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(uid, SharedGunSystem.MagazineSlot, null, out _), Is.True);
                SGun.UseChambered(uid, SComp<ChamberMagazineAmmoProviderComponent>(uid), SPlayer);
                Assert.That(SGun.GetAmmoCount(uid), Is.Zero);
            }
        });
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks(targetDelta: 0);
        var pull = new RequestShootEvent { Gun = first, Coordinates = TargetCoords };
        await Client.WaitAssertion(() =>
        {
            var path = ((SoundPathSpecifier) CEntMan.GetComponent<GunComponent>(ToClient(first)).SoundEmpty!).Path.ToString();
            int Clicks() => CEntMan.EntityQuery<AudioComponent>().Count(a =>
                a.FileName == path && CEntMan.GetNetEntity(a.Owner).IsClientSide());
            var before = Clicks();
            CEntMan.RaisePredictiveEvent(pull);
            Assert.That(Clicks() - before, Is.EqualTo(1));
        });

        await Server.WaitRunTicks(1);
        var firstClick = TimeSpan.Zero;
        var secondClick = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            firstClick = SComp<GunComponent>(ToServer(first)).NextFire;
            secondClick = SComp<GunComponent>(ToServer(second)).NextFire;
            Assert.That(firstClick, Is.GreaterThan(STiming.CurTime));
        });
        await HoldWithoutRelease(pull, STiming.TickRate + 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<GunComponent>(ToServer(first)).NextFire, Is.EqualTo(firstClick));
            Assert.That(SComp<GunComponent>(ToServer(second)).NextFire, Is.EqualTo(secondClick));
        });
        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestStopShootEvent { Gun = first });
            CEntMan.EntityNetManager.SendSystemNetworkMessage(pull);
        });
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<GunComponent>(ToServer(first)).NextFire, Is.GreaterThan(firstClick)));
    }

    [Test]
    public async Task EmptyPairCleansUpBothArcaneBarrages()
    {
        var first = await PlaceInHands("ArcaneBarrage");
        var second = await PickupSecond(first, "ArcaneBarrage");
        await EquipCigar();
        await SetCombatMode(true);
        var firstUid = ToServer(first);
        var secondUid = ToServer(second);
        await Server.WaitAssertion(() =>
        {
            foreach (var uid in new[] { firstUid, secondUid })
            {
                Assert.That(SGun.UpdateBasicEntityAmmoCount(uid, 0), Is.True);
                Assert.That(SGun.GetAmmoCount(uid), Is.Zero);
            }
        });
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks(targetDelta: 0);
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new RequestShootEvent { Gun = first, Coordinates = TargetCoords }));
        await Server.WaitRunTicks(2); // Process the native queued entity deletions.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(firstUid), Is.True);
            Assert.That(SEntMan.Deleted(secondUid), Is.True);
        });
    }

    [Test]
    public async Task RejectedPairRespectsPopupCooldownAndCanUseAllowedOffhand()
    {
        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolMk58");
        await SetCombatMode(true);
        await Server.WaitPost(() => SEntMan.EnsureComponent<PacifiedComponent>(SPlayer));
        await Pair.RunSeconds(2f);
        var before = SGun.GetAmmoCount(ToServer(second));
        var pull = new RequestShootEvent { Gun = first, Coordinates = TargetCoords };
        await Pair.SyncTicks(targetDelta: 0);
        await HoldWithoutRelease(pull, 1);
        TimeSpan? popupDeadline = null;
        await Server.WaitAssertion(() =>
        {
            var pacified = SComp<PacifiedComponent>(SPlayer);
            Assert.That(pacified.LastAttackedEntity, Is.EqualTo(ToServer(first)));
            popupDeadline = pacified.NextPopupTime;
            Assert.That(popupDeadline, Is.Not.Null);
        });
        await HoldWithoutRelease(pull, STiming.TickRate);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<PacifiedComponent>(SPlayer).NextPopupTime, Is.EqualTo(popupDeadline));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(before));
            SEntMan.EnsureComponent<PacifismAllowedGunComponent>(ToServer(second));
        });

        await HoldWithoutRelease(pull, STiming.TickRate);
        await Server.WaitAssertion(() =>
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(before - 1)));
    }

    [Test]
    public async Task PairReleaseAndCadenceSurviveActiveHandChange()
    {
        var first = await PlaceInHands("WeaponPistolMk58");
        var second = await PickupSecond(first, "WeaponPistolMk58");
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks(targetDelta: 0);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(ToServer(first)));
            Assert.That(SComp<GunComponent>(ToServer(first)).NextFire, Is.LessThanOrEqualTo(STiming.CurTime));
        });
        var firstAmmo = SGun.GetAmmoCount(ToServer(first));
        var secondAmmo = SGun.GetAmmoCount(ToServer(second));
        Task SendInput(EntityEventArgs message) =>
            Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(message));

        await SendInput(new RequestShootEvent { Gun = first, Coordinates = TargetCoords });
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo));
            Assert.That(HandSys.IsHolding(SPlayer, ToServer(second), out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
        });

        await SendInput(new RequestStopShootEvent { Gun = first });
        await SendInput(new RequestShootEvent { Gun = second, Coordinates = TargetCoords });
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo));
        });

        await Server.WaitRunTicks(STiming.TickRate);
        await SendInput(new RequestShootEvent { Gun = second, Coordinates = TargetCoords });
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - 1));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - 1));
        });
        await SendInput(new RequestStopShootEvent { Gun = second });
        await Server.WaitRunTicks(1);
    }

    [Test]
    public async Task MixedPairCannotBorrowTheFasterGunClock()
    {
        await OverrideCVar(Side.Server, TraumaCVars.SkillsEnabled, false);
        var fast = await PlaceInHands("WeaponPistolMk58");
        var slow = await PickupSecond(fast, "WeaponPistolMk58");
        await SetCombatMode(true);
        await Server.WaitAssertion(() =>
        {
            var fastGun = SComp<GunComponent>(ToServer(fast));
            var slowGun = SComp<GunComponent>(ToServer(slow));
            fastGun.FireRate = 4;
            slowGun.FireRate = 2;
            SGun.RefreshModifiers(ToServer(fast));
            SGun.RefreshModifiers(ToServer(slow));
        });
        var shots = await RecordShots(fast, slow, 4);
        Assert.That(shots.Select(shot => shot.Hand), Is.EqualTo(new[] { 0, 1, 0, 1 }));
        for (var i = 1; i < shots.Count; i++)
            Assert.That((shots[i].Tick - shots[i - 1].Tick) * TickPeriod, Is.GreaterThanOrEqualTo(0.5f - 0.0001f));
    }

    [Test]
    public async Task CigarDoesNotPreventVoluntaryWieldOrDoubleTheBonus()
    {
        await OverrideCVar(Side.Server, TraumaCVars.SkillsEnabled, false);
        var rifle = await PlaceInHands("WeaponRifleM82");
        await EquipCigar();
        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(rifle);
            var gun = SComp<GunComponent>(uid);
            var oneHand = gun.MaxAngleModified;
            var wield = SComp<WieldableComponent>(uid);
            Assert.That(wield.Wielded, Is.False);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield((uid, wield), SPlayer), Is.True);
            Assert.That(wield.Wielded, Is.True);
            Assert.That(gun.MaxAngleModified, Is.EqualTo(oneHand));
        });
    }

    // Advance only the server so that the headless client's idle key does not inject a release.
    private async Task HoldWithoutRelease(RequestShootEvent pull, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(pull));
            await Server.WaitRunTicks(1);
        }
    }

    private async Task<List<(int Tick, int Hand)>> RecordShots(NetEntity first, NetEntity? second, int count, bool continuous = true)
    {
        await Pair.RunSeconds(2f);
        var firstAmmo = SGun.GetAmmoCount(ToServer(first));
        var secondAmmo = second is {} other ? SGun.GetAmmoCount(ToServer(other)) : 0;
        var shots = new List<(int Tick, int Hand)>();
        for (var tick = 0; tick < STiming.TickRate * 8 && shots.Count < count; tick++)
        {
            var bursting = false;
            await Server.WaitAssertion(() =>
                bursting = SComp<GunComponent>(ToServer(first)).BurstActivated ||
                           second is {} offhand && SComp<GunComponent>(ToServer(offhand)).BurstActivated);
            if (!bursting)
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                    new RequestShootEvent { Gun = first, Coordinates = TargetCoords, Continuous = continuous }));
            await Server.WaitRunTicks(1);
            await Server.WaitAssertion(() =>
            {
                var a = SGun.GetAmmoCount(ToServer(first));
                var b = second is {} offhand ? SGun.GetAmmoCount(ToServer(offhand)) : 0;
                Assert.That(firstAmmo - a + secondAmmo - b, Is.InRange(0, 1),
                    "A slot may accept at most one shot.");
                if (a < firstAmmo)
                    shots.Add((tick, 0));
                if (b < secondAmmo)
                    shots.Add((tick, 1));
                firstAmmo = a;
                secondAmmo = b;
            });
        }
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestStopShootEvent { Gun = first }));
        await Server.WaitRunTicks(STiming.TickRate);
        Assert.That(shots.Count, Is.EqualTo(count));
        var start = shots[0].Tick;
        return shots.Select(shot => (shot.Tick - start, shot.Hand)).ToList();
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
        if (secondShoots)
        {
            await Server.WaitAssertion(() =>
                Assert.That(firstAmmo + secondAmmo - SGun.GetAmmoCount(ToServer(first)) - SGun.GetAmmoCount(ToServer(second)),
                    Is.EqualTo(1), "The two guns must not fire in the same slot."));
            await Pair.RunSeconds(2f);
            await Client.WaitPost(() =>
            {
                CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = first, Coordinates = TargetCoords });
                CEntMan.RaisePredictiveEvent(new RequestStopShootEvent { Gun = first });
            });
            await RunTicks(8);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.GetAmmoCount(ToServer(first)), Is.EqualTo(firstAmmo - (firstShoots ? 1 : 0)));
            Assert.That(SGun.GetAmmoCount(ToServer(second)), Is.EqualTo(secondAmmo - (secondShoots ? 1 : 0)));
        });
    }
}
