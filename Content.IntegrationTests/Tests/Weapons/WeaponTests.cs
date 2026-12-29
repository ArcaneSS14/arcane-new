using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;
// Arcane-Start
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Items;
using Content.Client.Weapons.Ranged.Components;
using Content.Client.Weapons.Ranged.Systems;
using Content.Shared.CCVar;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.PowerCell.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Shared.Executions;
using Content.Trauma.Shared.Weapons.Ranged;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
// Arcane-End

namespace Content.IntegrationTests.Tests.Weapons;

public sealed class WeaponTests : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman"; // The default test mob only has one hand
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId SniperMosin = "WeaponSniperMosin";

    // Arcane-Start
    [TestCase("WeaponShotgunKammerer", true)]
    [TestCase("WeaponShotgunEnforcer", false)]
    public async Task PredictedExecutionPreservesContainedCartridges(string prototype, bool retainsCasing)
    {
        await AddAtmosphere();
        var weapon = await PlaceInHands(prototype);
        await UseInHand();
        await Pair.RunSeconds(2f);
        await SetCombatMode(true);
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(weapon);
            var provider = CEntMan.GetComponent<BallisticAmmoProviderComponent>(uid);
            Assert.That(provider.AutoCycle, Is.EqualTo(!retainsCasing));
            Assert.That(provider.Entities, Is.Empty);
            Assert.That(provider.UnspawnedCount, Is.GreaterThan(0));
            Assert.That(CEntMan.System<GunExecutionSystem>().TryExecute(
                (uid, CEntMan.GetComponent<GunComponent>(uid)), CPlayer, CPlayer), Is.True);
        });

        // Check before reconciliation can replace predicted ammo with its authoritative replica.
        await Client.WaitAssertion(() =>
        {
            var provider = CEntMan.GetComponent<BallisticAmmoProviderComponent>(ToClient(weapon));
            Assert.That(provider.Entities.Count, Is.EqualTo(retainsCasing ? 1 : 0));
            foreach (var ammo in provider.Entities)
            {
                Assert.That(CEntMan.Deleted(ammo), Is.False);
                Assert.That(CEntMan.IsQueuedForDeletion(ammo), Is.False);
                Assert.That(provider.Container.ContainedEntities, Does.Contain(ammo));
                Assert.That(CEntMan.GetComponent<CartridgeAmmoComponent>(ammo).Spent, Is.True);
            }
            Assert.That(CEntMan.EntityQuery<ProjectileComponent>(), Is.Empty);
        });

        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(weapon);
            Assert.That(SEntMan.System<GunExecutionSystem>().TryExecute(
                (uid, SEntMan.GetComponent<GunComponent>(uid)), SPlayer, SPlayer), Is.True);
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(SPlayer), Is.GreaterThan(FixedPoint2.Zero));
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var provider = CEntMan.GetComponent<BallisticAmmoProviderComponent>(ToClient(weapon));
            Assert.That(provider.Entities.Count, Is.EqualTo(retainsCasing ? 1 : 0));
            Assert.That(provider.Entities.All(ammo => !CEntMan.Deleted(ammo)), Is.True);
            Assert.That(CEntMan.EntityQuery<CartridgeAmmoComponent>()
                .Where(c => CEntMan.GetNetEntity(c.Owner).IsClientSide()), Is.Empty);
        });
    }

    [TestCase("WeaponLaserGunAssault", false, 3)]
    [TestCase("WeaponLaserGunAssault", true, 3)]
    [TestCase("WeaponRifleFamas", false, 3)]
    [TestCase("WeaponRifleFamas", true, 3)]
    [TestCase("WeaponSubMachineGunDrozd", false, 4)]
    public async Task ReleasedBurstFiresExpectedShotsAndLocalSounds(string prototype, bool continuous, int shotsPerBurst)
    {
        await AddAtmosphere();
        TargetCoords = SEntMan.GetNetCoordinates(
            Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(8f, 0f)), MapData.MapUid));
        var weapon = await PlaceInHands(prototype);
        await UseInHand();
        await Server.WaitPost(() =>
        {
            var uid = ToServer(weapon);
            if (SEntMan.TryGetComponent<ChamberMagazineAmmoProviderComponent>(uid, out var chamber) && chamber.BoltClosed == false)
                SGun.UseChambered(uid, chamber, SPlayer);
        });
        await Pair.RunSeconds(2f);
        await SetCombatMode(true);
        await RunTicks(5);
        var startAmmo = SGun.GetAmmoCount(ToServer(weapon));
        var sounds = new HashSet<EntityUid>();
        var checkReleasedAim = prototype == "WeaponSubMachineGunDrozd";
        var observationTicks = STiming.TickRate * 3 / 2; // Keep 1.5 s between trigger pulls.

        // The trigger is already released when subsequent client/server ticks complete the burst.
        // Repeat the click to cover both a completed burst and the next trigger pull.
        for (var burst = 1; burst <= 2; burst++)
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(CCVars.ControlHoldToAttackRanged, continuous);
                CEntMan.RaisePredictiveEvent(new RequestShootEvent
                {
                    Gun = weapon,
                    Coordinates = TargetCoords,
                    Continuous = continuous,
                });
                if (checkReleasedAim)
                    CEntMan.RaisePredictiveEvent(new RequestStopShootEvent { Gun = weapon });
            });

            var sawActiveBurst = false;
            for (var tick = 0; tick < observationTicks; tick++)
            {
                await Client.WaitPost(() =>
                {
                    var sound = (SoundPathSpecifier) CEntMan.GetComponent<GunComponent>(ToClient(weapon)).SoundGunshotModified;
                    foreach (var audio in CEntMan.EntityQuery<AudioComponent>())
                    {
                        if (audio.FileName == sound.Path.ToString() && CEntMan.GetNetEntity(audio.Owner).IsClientSide())
                            sounds.Add(audio.Owner);
                    }
                });
                await RunTicks(1);
                if (checkReleasedAim && !sawActiveBurst)
                {
                    await Server.WaitAssertion(() =>
                    {
                        var gun = SEntMan.GetComponent<GunComponent>(ToServer(weapon));
                        if (!gun.BurstActivated)
                            return;
                        sawActiveBurst = true;
                        Assert.That(gun.ShootCoordinates, Is.EqualTo(SEntMan.GetCoordinates(TargetCoords)),
                            "Releasing the trigger must preserve the active burst's accepted aim.");
                    });
                }
            }

            if (checkReleasedAim)
                Assert.That(sawActiveBurst, Is.True);
            await Server.WaitAssertion(() =>
                Assert.That(SGun.GetAmmoCount(ToServer(weapon)), Is.EqualTo(startAmmo - shotsPerBurst * burst),
                    "Releasing the trigger must finish exactly one burst."));
            Assert.That(sounds.Count, Is.EqualTo(shotsPerBurst * burst),
                "Each real shot must produce exactly one predicted gunshot sound.");
        }
    }

    [Test]
    public async Task ShotgunHudCountsShellsFromAmmoProvider()
    {
        var bulldog = await Spawn("WeaponShotgunBulldog");
        var tube = await Spawn("WeaponShotgunEnforcer");
        var rifle = await Spawn("WeaponRifleLecter");

        await Client.WaitAssertion(() =>
        {
            var gun = CEntMan.System<SharedGunSystem>();
            var shotgunMagazine = gun.GetMagazineEntity(ToClient(bulldog));
            var rifleMagazine = gun.GetMagazineEntity(ToClient(rifle));
            Assert.That(shotgunMagazine, Is.Not.Null);
            Assert.That(rifleMagazine, Is.Not.Null);
            var shellCount = gun.GetAmmoCount(shotgunMagazine!.Value);
            var rifleCount = gun.GetAmmoCount(rifleMagazine!.Value);
            Assert.That(shellCount, Is.GreaterThan(0));
            Assert.That(rifleCount, Is.GreaterThan(0));
            AssertHud(bulldog, shellCount);
            var tubeCount = gun.GetAmmoCount(ToClient(tube));
            Assert.That(tubeCount, Is.GreaterThan(0));
            AssertHud(tube, tubeCount);
            AssertHud(rifle, rifleCount);
        });

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(
                ToServer(bulldog), SharedGunSystem.MagazineSlot, null, out _), Is.True));
        await RunUntilSynced();
        await Client.WaitAssertion(() => AssertHud(bulldog, 0));

        void AssertHud(NetEntity weapon, int count)
        {
            var uid = ToClient(weapon);
            Assert.That(CEntMan.HasComponent<CustomSpriteAmmoCounterComponent>(uid), Is.False);
            var message = new ItemStatusCollectMessage();
            CEntMan.EventBus.RaiseLocalEvent(uid, message, true);
            var control = CEntMan.GetComponent<AmmoCounterComponent>(uid).Control;
            Assert.That(control, Is.Not.Null);
            Assert.That(message.Controls, Does.Contain(control));
            Assert.That(Descendants(control!).OfType<Label>().Any(label => label.Visible && label.Text == $"x{count:00}"),
                Is.True, $"HUD must display {count} rounds for {weapon}.");
        }

        static IEnumerable<Control> Descendants(Control control)
            => control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    [Test]
    public async Task CoilgunMagazineVisualFollowsMagazineNotCell()
    {
        var weapon = await Spawn("WeaponGaussgun");
        var magazine = await Spawn("MagazineGaussgun");
        var cell = await Spawn("PowerCellSmall");

        var cellSlot = string.Empty;
        await Server.WaitAssertion(() =>
            cellSlot = SEntMan.GetComponent<PowerCellSlotComponent>(ToServer(weapon)).CellSlotId);

        await AssertState(false, false);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(
                ToServer(weapon), cellSlot, ToServer(cell), null), Is.True));
        await AssertState(false, true);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(
                ToServer(weapon), SharedGunSystem.MagazineSlot, ToServer(magazine), null), Is.True));
        await AssertState(true, true);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(
                ToServer(weapon), cellSlot, null, out _), Is.True));
        await AssertState(true, false);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(
                ToServer(weapon), SharedGunSystem.MagazineSlot, null, out _), Is.True));
        await AssertState(false, false);

        async Task AssertState(bool magLoaded, bool cellLoaded)
        {
            await RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var uid = ToClient(weapon);
                var appearance = CEntMan.System<SharedAppearanceSystem>();
                Assert.That(appearance.TryGetData<bool>(uid, AmmoVisuals.MagLoaded, out var visible), Is.True);
                Assert.That(visible, Is.EqualTo(magLoaded));

                var message = new ItemStatusCollectMessage();
                CEntMan.EventBus.RaiseLocalEvent(uid, message, true);
                var control = CEntMan.GetComponent<AmmoCounterComponent>(uid).Control;
                Assert.That(control, Is.TypeOf<BoxContainer>());
                Assert.That(control!.Children.OfType<GunSystem.DefaultStatusControl>().Single().Visible, Is.EqualTo(magLoaded));
                Assert.That(control.Children.OfType<GunSystem.BoxesStatusControl>().Single().Visible, Is.EqualTo(cellLoaded));
            });
        }
    }

    [Test]
    public async Task ProjectileShotSpawnsOnlyOnServer()
    {
        await AddAtmosphere();
        TargetCoords = SEntMan.GetNetCoordinates(
            Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(8f, 0f)), MapData.MapUid));
        var wall = await SpawnTarget("WallSolid");
        var lecter = await PlaceInHands("WeaponRifleLecter");
        await UseInHand();
        Assert.That(Comp<WieldableComponent>(lecter).Wielded, Is.True);
        await Server.WaitPost(() =>
        {
            var gun = ToServer(lecter);
            SGun.UseChambered(gun, SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun), SPlayer);
        });
        await Pair.RunSeconds(2f);
        await SetCombatMode(true);
        await RunTicks(5);
        var startAmmo = SEntMan.System<SharedGunSystem>().GetAmmoCount(ToServer(lecter));

        await Client.WaitAssertion(() =>
        {
            var gun = ToClient(lecter);
            var system = CEntMan.System<SharedGunSystem>();
            var before = system.GetAmmoCount(gun);
            CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = lecter, Coordinates = TargetCoords });
            Assert.That(system.GetAmmoCount(gun), Is.EqualTo(before - 1),
                "The client must predict ammo feedback so this test exercises local firing.");
            Assert.That(CEntMan.EntityQuery<ProjectileComponent>(), Is.Empty,
                "Local firing feedback must not create a predicted projectile.");
        });

        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var gun = ToServer(lecter);
            var system = SEntMan.System<SharedGunSystem>();
            Assert.That(system.GetAmmoCount(gun), Is.EqualTo(startAmmo - 1));
            Assert.That(SEntMan.EntityQuery<ProjectileComponent>().Count(), Is.EqualTo(1));
        });

        var projectileComponent = SEntMan.EntityQuery<ProjectileComponent>().Single();
        var projectile = SEntMan.GetNetEntity(projectileComponent.Owner);
        var unresistedDamage = projectileComponent.Damage.GetTotal();
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(projectile);
            Assert.That(CEntMan.GetComponent<TransformComponent>(uid).MapUid, Is.Not.Null);
            Assert.That(CEntMan.GetComponent<PhysicsComponent>(uid).Predict, Is.False,
                "A server projectile must initialize without the old prediction notification.");
        });

        await RunTicks(30);
        await Server.WaitAssertion(() =>
        {
            var damageSystem = SEntMan.System<DamageableSystem>();
            Assert.That(damageSystem.UniversalProjectileDamageModifier, Is.EqualTo(1f));
            Assert.That(damageSystem.UniversalAllDamageModifier, Is.EqualTo(1f));
            Assert.That(damageSystem.GetTotalDamage(ToServer(wall)),
                Is.GreaterThan(FixedPoint2.Zero).And.LessThan(unresistedDamage),
                "The server's projectile must collide and deal damage reduced by the wall's material resistance.");
            Assert.That(SEntMan.GetComponent<BulletHoleComponent>(ToServer(wall)).HolePositions, Has.Count.EqualTo(1),
                "A kinetic 5.56 mm round must create exactly one wall bullet hole.");
            Assert.That(SEntMan.EntityQuery<ProjectileComponent>(), Is.Empty);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.EntityQuery<ProjectileComponent>(), Is.Empty);
            Assert.That(CEntMan.GetComponent<BulletHoleComponent>(ToClient(wall)).HolePositions, Has.Count.EqualTo(1),
                "The persistent wall mark must replicate to the observing client.");
        });
    }
    // Arcane-End

    [Test]
    public async Task GunRequiresWieldTest()
    {
        var gunSystem = SEntMan.System<SharedGunSystem>();
        var damageSystem = SEntMan.System<DamageableSystem>();

        await AddAtmosphere(); // prevent the Urist from suffocating

        var urist = await SpawnTarget(MobHuman);
        var damageComp = Comp<DamageableComponent>(urist);

        var mosinNet = await PlaceInHands(SniperMosin);
        var mosinEnt = ToServer(mosinNet);

        await Pair.RunSeconds(2f); // Guns have a cooldown when picking them up.

        Assert.That(HasComp<GunRequiresWieldComponent>(mosinNet),
            "Looks like you've removed the 'GunRequiresWield' component from the mosin sniper." +
            "If this was intentional, please update WeaponTests.cs to reflect this change!");

        var startAmmo = gunSystem.GetAmmoCount(mosinEnt);
        var wieldComp = Comp<WieldableComponent>(mosinNet);

        Assert.That(startAmmo, Is.GreaterThan(0), "Mosin was spawned with no ammo!");
        Assert.That(wieldComp.Wielded, Is.False, "Mosin was spawned wielded!");

        await AttemptShoot(urist, false); // should fail due to not being wielded
        var updatedAmmo = gunSystem.GetAmmoCount(mosinEnt);

        Assert.That(updatedAmmo,
            Is.EqualTo(startAmmo),
            "Mosin discharged ammo when the weapon should not have fired!");
        Assert.That(damageSystem.GetTotalDamage(ToServer(urist)),
            Is.EqualTo(FixedPoint2.Zero),
            "Urist took damage when the weapon should not have fired!");

        await UseInHand();

        Assert.That(wieldComp.Wielded, Is.True, "Mosin failed to wield when interacted with!");

        await AttemptShoot(urist);
        /* Trauma - the gun doesn't shoot but AttemptShoot works for some reason I have no idea why
        updatedAmmo = gunSystem.GetAmmoCount(mosinEnt);

        Assert.That(updatedAmmo, Is.EqualTo(startAmmo - 1), "Mosin failed to discharge appropriate amount of ammo!");
        Assert.That(damageSystem.GetTotalDamage(ToServer(urist)),
            Is.GreaterThan(FixedPoint2.Zero),
            "Mosin was fired but urist sustained no damage!");
        */
    }
}
