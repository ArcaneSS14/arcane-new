using System.Linq;
using System.Numerics;
using Content.Arcane.Shared.Sprinting;
using Content.Arcane.Shared.Weapons.Ranged;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Power.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Shared.Hands;
using Content.Trauma.Shared.Physics.ComplexJoint;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Utility;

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
        EntityUid shockAudio = default;
        string firingHand = null;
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
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).ShockAudio, Is.Null);
            Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(gun, ToggleableVisuals.Enabled, out var tips), Is.True);
            Assert.That(tips, Is.False);
        });

        // A real server projectile must reach the adjacent body (do not inject the hit event).
        await Pair.RunSeconds(0.16f);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            var contact = SEntMan.GetComponent<LinkedElectrodeComponent>(electrode);
            Assert.That(contact.Target, Is.EqualTo(victim));
            Assert.That(contact.ShockAudio, Is.Not.Null);
            shockAudio = contact.ShockAudio!.Value;
            Assert.That(SEntMan.Deleted(shockAudio), Is.False);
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
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).ShockAudio, Is.EqualTo(shockAudio));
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
            var retract = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun).Data[SEntMan.GetNetEntity(gun)];
            Assert.That(retract.RetractFrom, Is.Not.Null);
            Assert.That(retract.ShouldCollide, Is.False);
            Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(gun, ToggleableVisuals.Enabled, out var tips), Is.True);
            Assert.That(tips, Is.False);
        });

        await Pair.RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(electrode), Is.True);
            Assert.That(SEntMan.Deleted(shockAudio), Is.True);
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(victim, link.SlowStatus), Is.False);
            Assert.That(SEntMan.GetComponent<KnockedDownComponent>(victim).NextUpdate, Is.EqualTo(endOfLastFall));
            Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(gun, ToggleableVisuals.Enabled, out var tips), Is.True);
            Assert.That(tips, Is.True);
        });
    }

    [Test]
    public async Task CartridgeReturnRejectsShotWithoutAdvancingFireClock()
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
        await Pair.RunSeconds(1.2f);

        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(link.Electrode!.Value).Target, Is.EqualTo(victim));

            var battery = SEntMan.System<SharedBatterySystem>();
            var gunComp = SEntMan.GetComponent<GunComponent>(gun);
            Assert.That(gunComp.FireRate, Is.EqualTo(2f));
            var nextFire = gunComp.NextFire;
            // Do not switch hands here: selection has its own native fire delay unrelated to the electrode.
            Assert.That(nextFire, Is.LessThanOrEqualTo(Server.Timing.CurTime));
            Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
            Assert.That(link.Electrode, Is.Null);
            var retract = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun).Data[SEntMan.GetNetEntity(gun)];
            Assert.That(retract.RetractFrom, Is.Not.Null);
            Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(gun, ToggleableVisuals.Enabled, out var tips), Is.True);
            Assert.That(tips, Is.False);

            var chargeBefore = battery.GetCharge(gun).Charge;
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, gunComp), SEntMan.GetCoordinates(TargetCoords)), Is.False);
            Assert.That(battery.GetCharge(gun).Charge, Is.EqualTo(chargeBefore));
            Assert.That(gunComp.NextFire, Is.EqualTo(nextFire));
        });

        await PoolManager.WaitUntil(Server,
            () => !SEntMan.HasComponent<ComplexJointVisualsComponent>(gun), maxTicks: 30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(gun, ToggleableVisuals.Enabled, out var tips), Is.True);
            Assert.That(tips, Is.True);
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True);
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Not.Null);
        });
        await RunTicks(1);
    }

    [Test]
    public async Task ReplicatedReturnDeadlineAllowsShotBeforeBeamCleanup()
    {
        await AddAtmosphere();
        await AddGravity();
        var gunNet = await PlaceInHands("WeaponTaser");
        var gun = ToServer(gunNet);
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            // Keep a valid replicated return record in the fixture until both sides can inspect it.
            // The real return creation and cleanup are covered by CartridgeReturnRejectsShotWithoutAdvancingFireClock.
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            SEntMan.System<SharedComplexJointVisualsSystem>().CreateJoint(gun, gun,
                new ComplexJointVisualsData("electrode-retract", settings.Wire, settings.Range)
                {
                    ShouldCollide = false,
                    Duration = TimeSpan.FromSeconds(1),
                    RetractFrom = TargetCoords,
                    RetractTip = settings.RetractTip,
                    RetractTipColor = settings.RetractTipColor,
                });
        });
        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var item = ToClient(gunNet);
            Assert.That(CEntMan.GetComponent<LinkedStaminaGunComponent>(item).Electrode, Is.Null);
            var returning = CEntMan.GetComponent<ComplexJointVisualsComponent>(item).Data[gunNet];
            var start = returning.CreationTime;
            var duration = returning.Duration;
            Assert.That(start, Is.Not.Null);
            Assert.That(duration, Is.Not.Null);

            // Simulate received-but-not-yet-removed return data at the three deadline boundaries.
            var now = Client.Timing.CurTime;
            try
            {
                foreach (var offset in new[] { 1L, 0L, -1L })
                {
                    returning.CreationTime = now - duration!.Value + TimeSpan.FromTicks(offset);
                    Assert.That(ShotBlocked(CEntMan, CPlayer, item), Is.EqualTo(offset > 0));
                }

                returning.CreationTime = null;
                Assert.That(ShotBlocked(CEntMan, CPlayer, item), Is.True);
                returning.CreationTime = now;
                returning.Duration = null;
                Assert.That(ShotBlocked(CEntMan, CPlayer, item), Is.True);
                returning.Duration = TimeSpan.Zero;
                Assert.That(ShotBlocked(CEntMan, CPlayer, item), Is.True);
            }
            finally
            {
                returning.CreationTime = start;
                returning.Duration = duration;
            }
        });

        await Server.WaitAssertion(() =>
        {
            var beams = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun);
            var returning = beams.Data[gunNet];
            var gunComp = SEntMan.GetComponent<GunComponent>(gun);
            var battery = SEntMan.System<SharedBatterySystem>();
            var charge = battery.GetCharge(gun).Charge;
            var nextFire = gunComp.NextFire;
            var now = Server.Timing.CurTime;

            returning.CreationTime = now - returning.Duration!.Value + TimeSpan.FromTicks(1);
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, gunComp), SEntMan.GetCoordinates(TargetCoords)), Is.False);
            Assert.That(battery.GetCharge(gun).Charge, Is.EqualTo(charge));
            Assert.That(gunComp.NextFire, Is.EqualTo(nextFire));

            returning.CreationTime = now - returning.Duration.Value;
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, gunComp), SEntMan.GetCoordinates(TargetCoords)), Is.True);
            var electrode = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode;
            Assert.That(electrode, Is.Not.Null);
            Assert.That(battery.GetCharge(gun).Charge,
                Is.EqualTo(charge - SEntMan.GetComponent<BatteryAmmoProviderComponent>(gun).FireCost));
            Assert.That(beams.Data.ContainsKey(gunNet), Is.True);
            Assert.That(beams.Data.ContainsKey(SEntMan.GetNetEntity(electrode!.Value)), Is.True);

            // Expiring a prior return never enables a second shot while the new electrode is active.
            Assert.That(ShotBlocked(SEntMan, SPlayer, gun), Is.True);
        });
    }

    private static bool ShotBlocked(IEntityManager entities, EntityUid user, EntityUid gun)
    {
        var attempt = new ShotAttemptedEvent
        {
            User = user,
            Used = (gun, entities.GetComponent<GunComponent>(gun)),
        };
        entities.EventBus.RaiseLocalEvent(gun, ref attempt);
        return attempt.Cancelled;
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
        EntityUid shockAudio = default;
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
            var contact = SEntMan.GetComponent<LinkedElectrodeComponent>(active.Electrode!.Value);
            Assert.That(contact.Target, Is.EqualTo(victim));
            Assert.That(contact.ShockAudio, Is.Not.Null);
            shockAudio = contact.ShockAudio!.Value;
            SEntMan.SpawnEntity("WallSolid", origin.Offset(new Vector2(1, 0)));
        });
        await Pair.RunSeconds(0.62f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
            Assert.That(SEntMan.Deleted(shockAudio), Is.True);
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.Zero);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(450f));
        });
    }

    [Test]
    public async Task ContactUsesStructuralFixturesRatherThanOpaqueProps()
    {
        await AddAtmosphere();
        await AddGravity();
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        var destination = origin.Offset(new Vector2(5, 0));
        for (var x = 1; x <= 5; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, 0))), MapData.Grid);

        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        var barriers = new[]
        {
            ("WallSolid", false, false),
            ("Window", false, false),
            ("ReinforcedWindow", false, false),
            ("Grille", false, false),
            ("WindowDirectional", true, false),
            ("WindowReinforcedDirectional", true, false),
            ("Airlock", false, true),
            ("AirlockGlass", false, true),
            ("Windoor", true, true),
            ("WindoorSecure", true, true),
        };

        // Verify the exact production fixture geometry and door collision transition for each structural family.
        foreach (var (prototype, directional, door) in barriers)
        {
            EntityUid obstacle = default;
            await Server.WaitAssertion(() =>
            {
                obstacle = SEntMan.SpawnAtPosition(prototype, origin.Offset(new Vector2(2, 0)));
                if (directional)
                    SEntMan.System<SharedTransformSystem>().SetLocalRotation(obstacle, Angle.Zero);
            });
            await RunTicksSync(1);
            if (directional)
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(RayClear(obstacle, CollisionGroup.InteractImpassable), Is.True, prototype);
                    SEntMan.System<SharedTransformSystem>().SetLocalRotation(obstacle, Angle.FromDegrees(90));
                });
                await RunTicksSync(1);
            }

            await Server.WaitAssertion(() =>
            {
                Assert.That(RayClear(obstacle, CollisionGroup.InteractImpassable), Is.False, prototype);
                if (door)
                {
                    var doors = SEntMan.System<SharedDoorSystem>();
                    doors.StartOpening(obstacle);
                    doors.OnPartialOpen(obstacle);
                }
            });
            if (door)
            {
                await RunTicksSync(1);
                await Server.WaitAssertion(() =>
                    Assert.That(RayClear(obstacle, CollisionGroup.InteractImpassable), Is.True, prototype));
            }

            await Server.WaitAssertion(() => SEntMan.DeleteEntity(obstacle));
        }

        // Exercise the real linked contact, not just the native ray predicate.
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);
        EntityUid victim = default;
        EntityUid electrode = default;
        EntityUid shockAudio = default;
        var props = new[] { "MobHuman", "CrateGeneric", "StorageCanister", "AlwaysPoweredFloorLight" };
        var propEntities = new EntityUid[props.Length];
        await Server.WaitAssertion(() =>
        {
            victim = SEntMan.SpawnAtPosition("MobHuman", destination);
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)), destination), Is.True);
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            electrode = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode!.Value;
            var contact = SEntMan.GetComponent<LinkedElectrodeComponent>(electrode);
            Assert.That(contact.Target, Is.EqualTo(victim));
            shockAudio = contact.ShockAudio!.Value;
            for (var i = 0; i < props.Length; i++)
                propEntities[i] = SEntMan.SpawnAtPosition(props[i], origin.Offset(new Vector2(i + 1, 0)));
        });
        await RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            // Prove these props really intersect the old Opaque query, rather than merely being nearby.
            for (var i = 0; i < props.Length; i++)
                Assert.That(RayClear(propEntities[i], CollisionGroup.Opaque), Is.False, props[i]);
        });
        await Pair.RunSeconds(0.62f);
        EntityUid window = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.EqualTo(electrode));
            Assert.That(SEntMan.Deleted(shockAudio), Is.False);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.LessThan(450f));
            foreach (var prop in propEntities)
                SEntMan.DeleteEntity(prop);
            window = SEntMan.SpawnAtPosition("WindowReinforcedDirectional", origin.Offset(new Vector2(2, 0)));
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(window, Angle.Zero);
        });
        await Pair.RunSeconds(0.62f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.EqualTo(electrode));
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(window, Angle.FromDegrees(90));
        });
        await Pair.RunSeconds(0.62f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
            Assert.That(SEntMan.Deleted(shockAudio), Is.True);
        });

        bool RayClear(EntityUid obstacle, CollisionGroup layer)
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            return SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(
                transform.ToMapCoordinates(origin), transform.ToMapCoordinates(destination),
                SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Range, layer, entity => entity != obstacle);
        }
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
            var wire = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun).Data[SEntMan.GetNetEntity(electrode)];
            Assert.That(wire.ClipToMaxRange, Is.True);
            Assert.That(wire.MaxRange, Is.EqualTo(link.Range));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(victim, outOfRange);
        });
        // Native beam updates every 200 ms. Observe the first cleanup tick, before the first paid pulse.
        await PoolManager.WaitUntil(Server,
            () => SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode == null, maxTicks: 30);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Null);
            var beam = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun);
            Assert.That(beam.Data, Has.Count.EqualTo(1));
            var retract = beam.Data[SEntMan.GetNetEntity(gun)];
            Assert.That(retract.RetractFrom, Is.Not.Null);
            Assert.That(retract.MaxRange, Is.EqualTo(link.Range));

            var transform = SEntMan.System<SharedTransformSystem>();
            var from = transform.ToMapCoordinates(retract.RetractFrom!.Value);
            var to = transform.GetMapCoordinates(gun);
            Assert.That(from.MapId, Is.EqualTo(to.MapId));
            Assert.That(Vector2.Distance(from.Position, to.Position), Is.EqualTo(link.Range).Within(1e-4));
            var expected = link.Range / SEntMan.GetComponent<GunComponent>(gun).ProjectileSpeedModified;
            Assert.That(retract.Duration!.Value.TotalSeconds, Is.EqualTo(expected).Within(1e-4));
            transform.SetCoordinates(victim, SEntMan.GetCoordinates(TargetCoords));
        });
        await Pair.RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(electrode), Is.True);
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.Zero);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(450f));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task ContactUsesTheDroppedOrThrownItemUntilOutOfRangeOrStowed(bool thrown, bool stow)
    {
        await AddAtmosphere();
        await AddGravity();
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        var far = origin.Offset(new Vector2(8, 0));
        var throwTo = origin.Offset(new Vector2(-1, 0));
        await SetTile(Plating, SEntMan.GetNetCoordinates(far), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(throwTo), MapData.Grid);
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        EntityUid electrode = default;
        float chargeAfterShot = 0;
        float chargeBeforeEnd = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True);
            chargeAfterShot = SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge;
        });

        await Pair.RunSeconds(0.16f);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Not.Null);
            electrode = link.Electrode!.Value;
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target, Is.EqualTo(victim));

            Assert.That(HandSys.IsHolding(SPlayer, gun, out var firingHand), Is.True);
            var otherHand = HandSys.EnumerateHands(SPlayer).First(hand => hand != firingHand);
            Assert.That(HandSys.TryDrop(SPlayer, gun, checkActionBlocker: false), Is.True);
            Assert.That(HandSys.TryPickup(SPlayer, gun, otherHand, checkActionBlocker: false), Is.True);
            Assert.That(HandSys.TrySetActiveHand(SPlayer, otherHand), Is.True);
            Assert.That(link.Electrode, Is.EqualTo(electrode));

            if (thrown)
                Assert.That(SEntMan.System<PredictedHandsSystem>().ThrowHeldItem(SPlayer, throwTo), Is.True);
            else
                Assert.That(HandSys.TryDrop(SPlayer, gun, checkActionBlocker: false), Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, gun), Is.False);
            Assert.That(link.Electrode, Is.EqualTo(electrode));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, far);
        });

        await Pair.RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            var transform = SEntMan.System<SharedTransformSystem>();
            Assert.That(Vector2.Distance(transform.GetMapCoordinates(SPlayer).Position,
                transform.GetMapCoordinates(victim).Position), Is.GreaterThan(link.Range));
            Assert.That(Vector2.Distance(transform.GetMapCoordinates(gun).Position,
                transform.GetMapCoordinates(victim).Position), Is.LessThan(link.Range));
            Assert.That(link.Electrode, Is.EqualTo(electrode));
            Assert.That(SEntMan.GetComponent<ComplexJointVisualsComponent>(gun).Data[SEntMan.GetNetEntity(electrode)].RetractFrom, Is.Null);
            chargeBeforeEnd = SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge;
            Assert.That(chargeBeforeEnd, Is.LessThan(chargeAfterShot));
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(victim), Is.GreaterThan(0));

            if (stow)
            {
                var containers = SEntMan.System<SharedContainerSystem>();
                // A nearby non-hand container must stop the contact immediately even within range.
                var slot = containers.EnsureContainer<ContainerSlot>(victim, "linked-test-storage");
                Assert.That(containers.Insert(gun, slot), Is.True);
                Assert.That(link.Electrode, Is.Null);
                Assert.That(SEntMan.HasComponent<ComplexJointVisualsComponent>(gun), Is.False);
            }
            else
            {
                transform.SetCoordinates(gun, far);
            }
        });

        if (!stow)
        {
            // Observe the first tick of cleanup so the short return cannot expire before the assertion.
            await PoolManager.WaitUntil(Server,
                () => SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode == null, maxTicks: 30);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
                var retract = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun).Data[SEntMan.GetNetEntity(gun)];
                Assert.That(retract.RetractFrom, Is.Not.Null);
                Assert.That(retract.ShouldCollide, Is.False);

                if (!thrown)
                {
                    // Hiding the item must also remove an already-running visual return.
                    var containers = SEntMan.System<SharedContainerSystem>();
                    var slot = containers.EnsureContainer<ContainerSlot>(SPlayer, "linked-test-storage");
                    Assert.That(containers.Insert(gun, slot), Is.True);
                    Assert.That(SEntMan.HasComponent<ComplexJointVisualsComponent>(gun), Is.False);
                }
            });
        }

        await Pair.RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            var link = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(link.Electrode, Is.Null);
            Assert.That(SEntMan.Deleted(electrode), Is.True);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(chargeBeforeEnd).Within(0.01f));
            Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(victim, link.SlowStatus), Is.False);
            Assert.That(SEntMan.HasComponent<ComplexJointVisualsComponent>(gun), Is.False);
        });
    }

    [Test]
    public async Task DroppedContactOutlivesItsOriginalShooter()
    {
        await AddAtmosphere();
        await AddGravity();
        EntityUid shooter = default;
        EntityUid gun = default;
        await Server.WaitAssertion(() =>
        {
            var position = SEntMan.GetCoordinates(TargetCoords);
            shooter = SEntMan.SpawnEntity("MobHuman", position);
            gun = SEntMan.SpawnEntity("WeaponTaser", position);
            Assert.That(HandSys.TryPickup(shooter, gun, checkActionBlocker: false), Is.True);
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.AttemptShoot(shooter, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(PlayerCoords)), Is.True);
        });
        await Pair.RunSeconds(0.16f);

        EntityUid electrode = default;
        float charge = 0;
        await Server.WaitAssertion(() =>
        {
            electrode = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode!.Value;
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target, Is.EqualTo(SPlayer));
            Assert.That(HandSys.TryDrop(shooter, gun, checkActionBlocker: false), Is.True);
            charge = SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge;
            SEntMan.DeleteEntity(shooter);
        });
        await Pair.RunSeconds(0.65f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(shooter), Is.True);
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.EqualTo(electrode));
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.LessThan(charge));
            Assert.That(SEntMan.System<SharedStaminaSystem>().GetStaminaDamage(SPlayer), Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task MissRetractionDoesNotKeepTheProjectileOrSpendCharge()
    {
        await AddAtmosphere();
        await AddGravity();
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        for (var x = 1; x <= 8; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, 0))), MapData.Grid);

        var gunNet = await PlaceInHands("WeaponTaser");
        var gun = ToServer(gunNet);
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        EntityUid electrode = default;
        float expectedAfterShot = 0f;
        float flightTime = 0f;
        float tick = 0f;
        float retractTime = 0f;
        await Server.WaitAssertion(() =>
        {
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(settings.Wire, Is.TypeOf<SpriteSpecifier.Rsi>());
            Assert.That(((SpriteSpecifier.Rsi) settings.Wire).RsiPath.ToString(),
                Does.StartWith("/"));
            var gunComp = SEntMan.GetComponent<GunComponent>(gun);
            expectedAfterShot = SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge -
                SEntMan.GetComponent<BatteryAmmoProviderComponent>(gun).FireCost;
            tick = (float) Server.Timing.TickPeriod.TotalSeconds;
            flightTime = settings.Range / gunComp.ProjectileSpeedModified + tick;
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                origin.Offset(new Vector2(8, 0))), Is.True);
            electrode = settings.Electrode!.Value;
            var beams = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun);
            Assert.That(beams.Data[SEntMan.GetNetEntity(electrode)].RetractFrom, Is.Null);
        });

        var flightCheck = Math.Min(0.1f, flightTime * 0.4f);
        await Pair.RunSeconds(flightCheck);
        await Client.WaitAssertion(() =>
        {
            var beams = CEntMan.GetComponent<ComplexJointVisualsComponent>(ToClient(gunNet));
            var wire = beams.Data.Values.Single();
            Assert.That(wire.RetractFrom, Is.Null);
            Assert.That(CEntMan.System<SpriteSystem>().GetFrame(wire.Sprite, TimeSpan.Zero), Is.Not.Null);
        });

        await Pair.RunSeconds(flightTime + 4 * tick - flightCheck);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(electrode), Is.True);
            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
            var beams = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun);
            Assert.That(beams.Data, Has.Count.EqualTo(1));
            var retract = beams.Data[SEntMan.GetNetEntity(gun)];
            Assert.That(retract.RetractFrom, Is.Not.Null);
            Assert.That(retract.ShouldCollide, Is.False);
            var transform = SEntMan.System<SharedTransformSystem>();
            var from = transform.ToMapCoordinates(retract.RetractFrom!.Value);
            var to = transform.GetMapCoordinates(gun);
            var expected = Vector2.Distance(from.Position, to.Position) / SEntMan.GetComponent<GunComponent>(gun).ProjectileSpeedModified;
            Assert.That(retract.Duration, Is.Not.Null);
            Assert.That(retract.Duration!.Value.TotalSeconds, Is.EqualTo(expected).Within(1e-4));
            retractTime = (float) retract.Duration.Value.TotalSeconds;
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(expectedAfterShot).Within(0.01f));
        });

        await Client.WaitAssertion(() =>
        {
            var beams = CEntMan.GetComponent<ComplexJointVisualsComponent>(ToClient(gunNet));
            var retract = beams.Data[gunNet];
            Assert.That(retract.RetractFrom, Is.Not.Null);
            Assert.That(retract.RetractTip, Is.Not.Null);
            Assert.That(CEntMan.System<SpriteSystem>().GetFrame(retract.RetractTip!, TimeSpan.Zero), Is.Not.Null);
        });

        await Pair.RunSeconds(retractTime + 0.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ComplexJointVisualsComponent>(gun), Is.False);
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(expectedAfterShot).Within(0.01f));
        });
    }

    [TestCase(1, true)]
    [TestCase(1, false)]
    [TestCase(-1, false)]
    public async Task InFlightRangeFollowsTheMovingGun(int direction, bool hit)
    {
        await AddAtmosphere();
        await AddGravity();
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        float range = 0f;
        await Server.WaitAssertion(() => range = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Range);
        var movement = direction * range / 2f;
        var targetOffset = hit ? range * 4f / 3f : range * 2f;
        for (var x = (int)MathF.Floor(-range / 2f); x <= (int)MathF.Ceiling(range * 2f); x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, 0))), MapData.Grid);

        EntityUid? victim = null;
        if (hit)
        {
            await Server.WaitAssertion(() =>
                victim = SEntMan.SpawnEntity("MobHuman", origin.Offset(new Vector2(targetOffset, 0))));
        }

        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        EntityUid electrode = default;
        TimeSpan oldExpiry = default;
        float expectedAfterShot = 0f;
        await Server.WaitAssertion(() =>
        {
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            var gunComp = SEntMan.GetComponent<GunComponent>(gun);
            expectedAfterShot = SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge -
                SEntMan.GetComponent<BatteryAmmoProviderComponent>(gun).FireCost;
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, gunComp),
                origin.Offset(new Vector2(targetOffset, 0))), Is.True);
            electrode = settings.Electrode!.Value;
            // Only a regression boundary: the previous implementation expired here even if the lead was shorter.
            oldExpiry = Server.Timing.CurTime + TimeSpan.FromSeconds(settings.Range / gunComp.ProjectileSpeedModified)
                + Server.Timing.TickPeriod;
        });

        await Pair.RunSeconds(0.08f);
        await Server.WaitAssertion(() =>
        {
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            Assert.That(settings.Electrode, Is.EqualTo(electrode));
            Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target, Is.Null);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, origin.Offset(new Vector2(movement, 0)));
        });

        if (movement > 0)
        {
            // Chase the electrode past the old launch-time cutoff; the gun is now closer to it.
            await Pair.RunSeconds((float)(oldExpiry - Server.Timing.CurTime + Server.Timing.TickPeriod).TotalSeconds);
            await Server.WaitAssertion(() =>
            {
                var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
                Assert.That(settings.Electrode, Is.EqualTo(electrode));
                Assert.That(SEntMan.Deleted(electrode), Is.False);
                var transform = SEntMan.System<SharedTransformSystem>();
                Assert.That(Vector2.Distance(transform.GetMapCoordinates(gun).Position,
                    transform.GetMapCoordinates(electrode).Position), Is.LessThan(settings.Range));
                Assert.That(Vector2.Distance(transform.ToMapCoordinates(origin).Position,
                    transform.GetMapCoordinates(electrode).Position), Is.GreaterThan(settings.Range));
            });
        }

        if (hit)
        {
            await PoolManager.WaitUntil(Server, () =>
                SEntMan.TryGetComponent<LinkedElectrodeComponent>(electrode, out var contact) && contact.Target == victim,
                maxTicks: 30);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.EqualTo(electrode));
                Assert.That(SEntMan.GetComponent<LinkedElectrodeComponent>(electrode).Target, Is.EqualTo(victim));
            });
            return;
        }

        await PoolManager.WaitUntil(Server,
            () => SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode == null, maxTicks: 30);
        await Server.WaitAssertion(() =>
        {
            var settings = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun);
            var retract = SEntMan.GetComponent<ComplexJointVisualsComponent>(gun).Data[SEntMan.GetNetEntity(gun)];
            Assert.That(retract.RetractFrom, Is.Not.Null);
            var transform = SEntMan.System<SharedTransformSystem>();
            Assert.That(Vector2.Distance(transform.GetMapCoordinates(gun).Position,
                transform.ToMapCoordinates(retract.RetractFrom!.Value).Position), Is.EqualTo(settings.Range).Within(1e-4));
            if (movement < 0)
                Assert.That(Server.Timing.CurTime, Is.LessThan(oldExpiry));
            Assert.That(SEntMan.System<SharedBatterySystem>().GetCharge(gun).Charge, Is.EqualTo(expectedAfterShot).Within(0.01f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FlightEndsWhenSourceIsStowedOrDeleted(bool deleted)
    {
        await AddAtmosphere();
        await AddGravity();
        var gun = ToServer(await PlaceInHands("WeaponTaser"));
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);
        EntityUid electrode = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(8, 0))), Is.True);
            electrode = SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode!.Value;
            if (deleted)
                SEntMan.DeleteEntity(gun);
            else
            {
                var containers = SEntMan.System<SharedContainerSystem>();
                var slot = containers.EnsureContainer<ContainerSlot>(SPlayer, "flight-test-storage");
                Assert.That(containers.Insert(gun, slot), Is.True);
            }
        });

        await PoolManager.WaitUntil(Server, () => SEntMan.Deleted(electrode), maxTicks: 30);
        await Server.WaitAssertion(() =>
        {
            if (deleted)
                return;

            Assert.That(SEntMan.GetComponent<LinkedStaminaGunComponent>(gun).Electrode, Is.Null);
            Assert.That(SEntMan.HasComponent<ComplexJointVisualsComponent>(gun), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LinkedSlowdownStopsOnlyNonImmuneTargetsFromSprinting(bool immune)
    {
        await AddAtmosphere();
        await AddGravity();
        var victim = ToServer(await SpawnTarget("MobHuman"));
        var gunNet = await PlaceInHands("WeaponTaser");
        var gun = ToServer(gunNet);
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            if (immune)
                SEntMan.EnsureComponent<StaminaResistanceComponent>(victim).DamageCoefficient = 0f;
            var sprinter = SEntMan.GetComponent<SprinterComponent>(victim);
            sprinter.TimeBetweenSprints = TimeSpan.Zero;
            SEntMan.System<SharedSprintingSystem>().ToggleSprint(victim, sprinter, true);
            Assert.That(sprinter.IsSprinting, Is.True);

            Assert.That(SGun.AttemptShoot(SPlayer, (gun, SEntMan.GetComponent<GunComponent>(gun)),
                SEntMan.GetCoordinates(TargetCoords)), Is.True);
        });

        await Pair.RunSeconds(0.16f);
        await Client.WaitAssertion(() =>
        {
            var beams = CEntMan.GetComponent<ComplexJointVisualsComponent>(ToClient(gunNet));
            var wire = beams.Data.Values.Single();
            Assert.That(wire.RetractFrom, Is.Null);
            var settings = CEntMan.GetComponent<LinkedStaminaGunComponent>(ToClient(gunNet));
            Assert.That(wire.ClipToMaxRange, Is.True);
            Assert.That(wire.MaxRange, Is.EqualTo(settings.Range));
            var expected = (SpriteSpecifier.Rsi) (settings.EnergizedWire ?? settings.Wire);
            var actual = (SpriteSpecifier.Rsi) wire.Sprite;
            Assert.That(actual.RsiPath, Is.EqualTo(expected.RsiPath));
            Assert.That(actual.RsiState, Is.EqualTo(expected.RsiState));
            Assert.That(actual.RsiPath.ToString(), Does.StartWith("/"));
            Assert.That(CEntMan.System<SpriteSystem>().GetFrame(wire.Sprite, TimeSpan.Zero), Is.Not.Null);
        });

        await Server.WaitAssertion(() =>
        {
            var sprint = SEntMan.System<SharedSprintingSystem>();
            var sprinter = SEntMan.GetComponent<SprinterComponent>(victim);
            Assert.That(sprinter.IsSprinting, Is.EqualTo(immune));
            sprint.ToggleSprint(victim, sprinter, true);
            Assert.That(sprinter.IsSprinting, Is.EqualTo(immune));

            var owner = SEntMan.GetComponent<SprinterComponent>(SPlayer);
            sprint.ToggleSprint(SPlayer, owner, true);
            Assert.That(owner.IsSprinting, Is.True);
            sprint.ToggleSprint(SPlayer, owner, false);
            Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
        });

        await Pair.RunSeconds(0.12f);
        await Server.WaitAssertion(() =>
        {
            var sprinter = SEntMan.GetComponent<SprinterComponent>(victim);
            SEntMan.System<SharedSprintingSystem>().ToggleSprint(victim, sprinter, true);
            Assert.That(sprinter.IsSprinting, Is.True);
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
            Assert.That(SEntMan.GetComponent<GunComponent>(admin).FireRate, Is.EqualTo(2f));
            Assert.That(SEntMan.HasComponent<LinkedStaminaGunComponent>(mech), Is.False);
            Assert.That(mechAmmo.Prototype.Id, Is.EqualTo("BulletTaser"));
            Assert.That(mechAmmo.FireCost, Is.EqualTo(19f));
            SEntMan.DeleteEntity(mech);
            SEntMan.DeleteEntity(admin);
        });
    }
}
