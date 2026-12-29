using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Temperature;
using Content.Arcane.Shared.Weapons.Ranged;
using Content.Server.Gravity;
using Content.Server.Station.Systems;
using Content.Server.Temperature.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Alert;
using Content.Shared.AlertLevel;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Magic;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Slippery;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Temperature.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Content.Trauma.Common.Cuffs;
using Content.Trauma.Shared.Genetics.Mutations;
using Content.Trauma.Shared.Wizard.Mutate;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(GunUseRestrictionSystem))]
public sealed class GunUseRestrictionTest : GameTest
{
    private static readonly EntProtoId<MutationComponent> Hulk = "MutationHulk";
    private static readonly EntProtoId<MutationComponent> Ork = "MutationOrk";
    private static readonly EntProtoId<MutationComponent> ThermalWeakness = "MutationThermalWeakness";
    private static readonly EntProtoId MutateSpell = "ActionMutateSpell";
    private static readonly ProtoId<TagPrototype> Sidearm = "Sidearm";
    private static readonly ProtoId<TagPrototype> Pickaxe = "Pickaxe";
    private static readonly ProtoId<TagPrototype> WideTriggerGuard = "WideTriggerGuard";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";

    [Test]
    public async Task RestrictionsCombineAndFollowTheirOwnSources()
    {
        try
        {
            await RunRestrictionsScenario();
        }
        catch (Exception error)
        {
            TestContext.Out.WriteLine($"Gun restriction regression failure: {error}");
            try
            {
                var directory = TestContext.CurrentContext.WorkDirectory;
                System.IO.Directory.CreateDirectory(directory);
                System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "gun-restriction-failure.txt"), error.ToString());
            }
            catch (Exception outputError)
            {
                TestContext.Out.WriteLine($"Unable to write gun restriction diagnostic: {outputError}");
            }
            throw;
        }
    }

    private async Task RunRestrictionsScenario()
    {
        var map = await Pair.CreateTestMap();
        EntityUid actor = default;
        EntityUid target = default;
        EntityUid pistol = default;
        EntityUid disabler = default;
        EntityUid crusher = default;
        EntityUid[] taggedGuns = [];
        EntityUid station = default;
        GunUseRestrictionComponent actorRestriction = default!;
        float rateBefore = default;
        await Server.WaitAssertion(() =>
        {
            actor = SSpawnAtPosition("MobHuman", map.GridCoords);
            target = SSpawnAtPosition("MobHuman", map.GridCoords);
            pistol = SSpawnAtPosition("WeaponPistolMk58", map.GridCoords);
            disabler = SSpawnAtPosition("WeaponDisabler", map.GridCoords);
            var secDisabler = SSpawnAtPosition("WeaponDisablerSEC", map.GridCoords);
            var practiceDisabler = SSpawnAtPosition("WeaponDisablerPractice", map.GridCoords);
            var tags = SEntMan.System<TagSystem>();
            Assert.That(tags.HasTag(disabler, WideTriggerGuard), Is.True);
            Assert.That(tags.HasTag(secDisabler, WideTriggerGuard), Is.False);
            Assert.That(tags.HasTag(practiceDisabler, WideTriggerGuard), Is.False);

            // Check effective prototype tags without spawning every special weapon variant.
            string[] specialWeapons =
            [
                "WeaponDisabler",
                "WeaponProtoKineticAccelerator",
                "WeaponProtoKineticShotgun",
                "WeaponProtoKineticRepeater",
                "WeaponProtoKineticPistol",
                "WeaponProtoKineticAcceleratorSpace",
                "WeaponProtoKineticShotgunSpace",
                "WeaponProtoKineticRepeaterSpace",
                "WeaponProtoKineticPistolSpace",
                "WeaponPlasmaCutter",
                "WeaponPlasmaCutterEmpty",
                "WeaponSuperPlasmaCutter",
                "WeaponSuperPlasmaCutterEmpty",
                "WeaponGrapplingGun",
                "WeaponCrusher",
                "WeaponCrusherGlaive",
                "WeaponCrusherHammer",
                "WeaponCrusherHalberd",
                "WeaponCrusherFilledRandom",
                "WeaponCrusherGlaiveFilledRandom",
                "WeaponCrusherHammerFilledRandom",
                "WeaponCrusherHalberdFilledRandom",
                "WeaponStaffHealing",
                "WeaponStaffPolymorphDoor",
                "WeaponStaffChange",
                "WeaponStaffChaos",
                "WeaponStaffSlipping",
                "WeaponWandLocker",
                "WeaponWandPolymorphCarp",
                "WeaponWandPolymorphMonkey",
                "WeaponWandFireball",
                "WeaponWandDeath",
                "WeaponWandPolymorphDoor",
                "WeaponWandCluwne",
                "WeaponWandPolymorphBread",
                "MultiWand",
                "MultiWandWizard",
                "ArcaneBarrage",
                "BloodBoltBarrage",
                "HolyClaymore",
                "ScytheCosmicCult",
                "BowImprovised",
                "BowHardlight",
                "WeaponPistolIradomini",
                "WeaponLaserArm",
                "DartGunChangeling",
                "WeaponAlien",
                "WeaponDecloner",
                "LauncherCreamPie",
                "BorgLauncherCreamPie",
                "LauncherCreamPieRegenerating",
                "WeaponBoltActionEnchanted",
                "WeaponLauncherFulton",
                "WeaponNailgun",
                "WeaponImprovisedPneumaticCannonGun",
                "WeaponFlareGun",
            ];
            foreach (var id in specialWeapons)
            {
                var proto = SProtoMan.Index<EntityPrototype>(id);
                Assert.That(proto.TryComp<TagComponent>(out var tagComponent, SEntMan.ComponentFactory)
                    && tags.HasTag(tagComponent, WideTriggerGuard), Is.True, id);
            }

            string[] ordinaryWeapons =
            [
                "WeaponPistolMk58",
                "WeaponRifleAk",
                "WeaponLaserGun",
                "WeaponDisablerSEC",
                "WeaponDisablerPractice",
                "WeaponDisablerSMG",
                "WeaponPlasmaRifle",
                "WeaponPlasmaRifleEmpty",
                "WeaponEnergyCrossbow",
                "WeaponPistolFaith",
                "WeaponPistolCasul",
                "WeaponPistolJackal",
                "WeaponFlareGunSecurity",
                "WeaponLauncherM81",
                "WeaponLauncherNonLethal",
                "DartGun",
            ];
            foreach (var id in ordinaryWeapons)
            {
                var proto = SProtoMan.Index<EntityPrototype>(id);
                Assert.That(proto.TryComp<TagComponent>(out var tagComponent, SEntMan.ComponentFactory)
                    && tags.HasTag(tagComponent, WideTriggerGuard), Is.False, id);
            }

            (string Id, ProtoId<TagPrototype> Tag)[] preservedTags =
            [
                ("WeaponStaffHealing", "WizardStaff"),
                ("WeaponWandFireball", "WizardWand"),
                ("MultiWandWizard", "WizardWand"),
                ("MultiWandWizard", "GunCanAimShooter"),
                ("HolyClaymore", "HolyClaymore"),
                ("BowImprovised", "BowImprovised"),
                ("BowImprovised", "Trash"),
                ("WeaponLaserArm", "LaserWeapon"),
                ("WeaponAlien", Sidearm),
            ];
            foreach (var (id, tag) in preservedTags)
            {
                var proto = SProtoMan.Index<EntityPrototype>(id);
                Assert.That(proto.TryComp<TagComponent>(out var tagComponent, SEntMan.ComponentFactory)
                    && tags.HasTag(tagComponent, tag), Is.True, $"{id} must retain {tag}.");
            }

            var cutter = SSpawnAtPosition("WeaponSuperPlasmaCutterEmpty", map.GridCoords);
            var pka = SSpawnAtPosition("WeaponProtoKineticAccelerator", map.GridCoords);
            var grappler = SSpawnAtPosition("WeaponGrapplingGun", map.GridCoords);
            var wand = SSpawnAtPosition("WeaponWandFireball", map.GridCoords);
            var flareGun = SSpawnAtPosition("WeaponFlareGun", map.GridCoords);
            taggedGuns = [disabler, pka, cutter, grappler, wand, flareGun];
            crusher = SSpawnAtPosition("WeaponCrusher", map.GridCoords);
            Assert.That(tags.HasTag(cutter, Sidearm), Is.True);
            Assert.That(tags.HasTag(crusher, Pickaxe), Is.True);
            Assert.That(SEntMan.HasComponent<GunComponent>(crusher), Is.False);
            var upgrade = SSpawnAtPosition("CrusherUpgradeMainMarker", map.GridCoords);
            var upgradeContainers = SEntMan.System<SharedContainerSystem>();
            Assert.That(upgradeContainers.Insert(upgrade, upgradeContainers.GetContainer(crusher, "upgrade_slot_main")), Is.True);
            Assert.That(SEntMan.HasComponent<GunComponent>(crusher), Is.True);

            var restrictions = SEntMan.System<GunUseRestrictionSystem>();
            Assert.That(restrictions.TryAddRule(actor, "officer", new GunUseRestrictionRule
            {
                Whitelist = new EntityWhitelist { Tags = [Sidearm] },
                Blacklist = new EntityWhitelist { Tags = [WideTriggerGuard] },
                BypassAlertWhitelist = ["Amber", "Red"],
                BypassAlertBlacklist = ["Red"],
            }), Is.True);
            Assert.That(restrictions.TryAddRule(actor, "officer", new GunUseRestrictionRule()), Is.False);
            actorRestriction = SComp<GunUseRestrictionComponent>(actor);

            // Unknown station on the server keeps the rule active.
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(IsBlocked(actor, disabler), Is.True);

            station = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<StationDataComponent>(station);
            SEntMan.AddComponent<AlertLevelComponent>(station);
            SEntMan.System<ServerStationSystem>().AddGridToStation(station, map.Grid);
            var alerts = SEntMan.System<AlertLevelSystem>();
            alerts.SetLevel(station, "Amber", playSound: false, announce: false, force: true);
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(IsBlocked(actor, disabler), Is.False);

            var mutations = SEntMan.System<MutationSystem>();
            rateBefore = GetRate(actor, actor);
            var heldRateBefore = GetRate(actor, pistol);
            var grabRateBefore = GetRate(actor, actor, MeleeAttackRateContext.Grab);
            var disarmRateBefore = GetRate(actor, actor, MeleeAttackRateContext.Disarm);
            var bonusBefore = GetMeleeBonus(actor, map.GridCoords);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.True);
            Assert.That(IsBlocked(actor, secDisabler), Is.True);
            foreach (var gun in taggedGuns)
                Assert.That(IsBlocked(actor, gun), Is.True, SPrettyString(gun));
            // The upgraded crusher has independent wield/map requirements; isolate the actor's restriction.
            var crusherAttempt = MakeShot(actor, crusher);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref crusherAttempt);
            Assert.That(crusherAttempt.Cancelled, Is.True);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(actor), Is.SameAs(actorRestriction));
            Assert.That(SComp<HulkComponent>(actor).FlatFistDamage, Is.EqualTo(15f));
            Assert.That(SComp<HulkComponent>(actor).BreakoutDurationMultiplier, Is.EqualTo(1f / 3f).Within(0.00001f));
            Assert.That(SComp<ColdTemperatureModifierComponent>(actor).ThresholdOffset, Is.EqualTo(25f));
            Assert.That(SComp<ColdTemperatureModifierComponent>(actor).DamageMultiplier, Is.EqualTo(2f));
            Assert.That(GetRate(actor, actor), Is.EqualTo(rateBefore * 0.8f).Within(0.00001f));
            Assert.That(GetRate(actor, pistol), Is.EqualTo(heldRateBefore).Within(0.00001f));
            Assert.That(GetRate(actor, actor, MeleeAttackRateContext.Grab), Is.EqualTo(grabRateBefore).Within(0.00001f));
            Assert.That(GetRate(actor, actor, MeleeAttackRateContext.Disarm), Is.EqualTo(disarmRateBefore).Within(0.00001f));
            var bonusAfter = GetMeleeBonus(actor, map.GridCoords);
            Assert.That(bonusAfter.DamageDict.GetValueOrDefault(Blunt).Double(),
                Is.EqualTo(bonusBefore.DamageDict.GetValueOrDefault(Blunt).Double() + 15));
            Assert.That(bonusAfter.DamageDict.GetValueOrDefault(Structural).Double(),
                Is.EqualTo(bonusBefore.DamageDict.GetValueOrDefault(Structural).Double() + 50));

            var stamina = SEntMan.System<SharedStaminaSystem>();
            var staminaBefore = SComp<StaminaComponent>(actor).StaminaDamage;
            stamina.TakeStaminaDamage(actor, 10f, ignoreResist: true);
            Assert.That(SComp<StaminaComponent>(actor).StaminaDamage, Is.EqualTo(staminaBefore));

            // Normal disarm really reaches PhysicalShove instead of testing a synthetic cancellation alone.
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var combat = SEntMan.System<SharedCombatModeSystem>();
            SEntMan.System<SharedTransformSystem>().SetCoordinates(target, map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            var shoveAttacker = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(-0.5f, 0f)));
            combat.SetInCombatMode(shoveAttacker, true);
            Assert.That(melee.AttemptDisarmAttack(shoveAttacker, shoveAttacker, SComp<MeleeWeaponComponent>(shoveAttacker), actor), Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(actor), Is.False);
            combat.SetInCombatMode(shoveAttacker, false);

            // A gun in the inactive hand does not incur the hand-selection cooldown.
            // Test the actual firing path without bypassing the gun restriction or changing its rules.
            var shooterHands = SEntMan.System<SharedHandsSystem>();
            var activeHand = shooterHands.GetActiveHand(actor);
            var inactiveHand = shooterHands.EnumerateHands(actor).First(id => id != activeHand);
            var shooting = SEntMan.System<SharedGunSystem>();
            var destination = map.GridCoords.Offset(new Vector2(4, 4));
            Assert.That(shooterHands.TryPickup(actor, pistol, inactiveHand, checkActionBlocker: false), Is.True);
            var actualPistol = (pistol, SComp<GunComponent>(pistol));
            Assert.That(actualPistol.Item2.NextFire, Is.LessThanOrEqualTo(Server.Timing.CurTime));
            Assert.That(shooting.AttemptShoot(actor, actualPistol, destination), Is.False);
            Assert.That(shooterHands.TryDrop(actor, pistol, checkActionBlocker: false), Is.True);

            var selfUncuff = new ModifyUncuffDurationEvent(actor, actor, 15f);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref selfUncuff);
            Assert.That(selfUncuff.Duration, Is.EqualTo(5f).Within(0.00001f));
            var otherUncuff = new ModifyUncuffDurationEvent(actor, target, 3.5f);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref otherUncuff);
            Assert.That(otherUncuff.Duration, Is.EqualTo(3.5f));
            var ensnare = new EnsnareModifyFreeDurationEvent(actor, 2.5f);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref ensnare);
            Assert.That(ensnare.FreeTime, Is.EqualTo(2.5f / 3f).Within(0.00001f));

            var cuffs = SSpawnAtPosition("Handcuffs", map.GridCoords);
            var cuffing = SEntMan.System<SharedCuffableSystem>();
            Assert.That(cuffing.TryAddNewCuffs(actor, target, cuffs), Is.True);
            Assert.That(cuffing.IsCuffed(actor), Is.True);
            cuffing.TryUncuff(actor, actor);
            Assert.That(cuffing.IsCuffed(actor), Is.True, "The genetic Hulk must not remove cuffs instantly.");
            var uncuffAction = SComp<DoAfterComponent>(actor).DoAfters.Values.Single(d =>
                d.Args.Event is UnCuffDoAfterEvent && !d.Cancelled && !d.Completed);
            Assert.That(uncuffAction.Args.Delay.TotalSeconds, Is.EqualTo(5.0).Within(0.01));
            SEntMan.System<SharedDoAfterSystem>().Cancel(uncuffAction.Id);
            cuffing.Uncuff(actor, null, cuffs);

            // Use the real mech gun path: the pilot's gene must not restrict the mech as the shooter.
            var mechs = SEntMan.System<SharedMechSystem>();
            var guns = SEntMan.System<SharedGunSystem>();
            var mechPosition = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var mech = SSpawnAtPosition("MechRipleyBattery", mechPosition);
            var mechGun = SSpawnAtPosition("WeaponMechDebugLaser", mechPosition);
            mechs.InsertEquipment(mech, mechGun);
            mechs.CycleEquipment(mech);
            Assert.That(guns.TryGetGun(mech, out var selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(mechGun));
            Assert.That(mechs.TryInsert(mech, actor), Is.True);
            Assert.That(shooterHands.GetEmptyHandCount(actor), Is.Zero);
            Assert.That(guns.AttemptShoot(mech, selected, mechPosition.Offset(new Vector2(4, 0))), Is.True);
            Assert.That(mechs.TryEject(mech), Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(actor, map.GridCoords);
            Assert.That(IsBlocked(actor, pistol), Is.True);
            SDel(mech);
        });

        // Mech ejection queues deletion of its virtual hand blockers; let that lifecycle finish.
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.EnumerateHeld(actor), Is.Empty);
            Assert.That(IsBlocked(target, disabler), Is.False, "An unrestricted shooter must be able to use the rule probe.");
            var alerts = SEntMan.System<AlertLevelSystem>();
            var mutations = SEntMan.System<MutationSystem>();
            var restrictions = SEntMan.System<GunUseRestrictionSystem>();
            var combat = SEntMan.System<SharedCombatModeSystem>();
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();

            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            Assert.That(IsBlocked(actor, pistol), Is.True);
            Assert.That(IsBlocked(actor, disabler), Is.True);
            Assert.That(mutations.RemoveMutation(actor, Hulk), Is.True);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(actor), Is.SameAs(actorRestriction));
            Assert.That(restrictions.TryAddRule(actor, "officer", new GunUseRestrictionRule()), Is.False);
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(IsBlocked(actor, disabler), Is.True, "An alert bypass blacklist also vetoes the bypass whitelist.");
            Assert.That(SEntMan.HasComponent<ColdTemperatureModifierComponent>(actor), Is.False);

            var formerHulk = SSpawnAtPosition("MobHuman", map.GridCoords);
            var shoveTarget = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            Assert.That(mutations.AddMutation(formerHulk, Hulk), Is.True);
            Assert.That(mutations.RemoveMutation(formerHulk, Hulk), Is.True);
            combat.SetInCombatMode(formerHulk, true);
            Assert.That(melee.AttemptDisarmAttack(formerHulk, formerHulk, SComp<MeleeWeaponComponent>(formerHulk), shoveTarget), Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(shoveTarget), Is.True);
            combat.SetInCombatMode(formerHulk, false);

            alerts.SetLevel(station, "Amber", playSound: false, announce: false, force: true);
            var glove = SSpawnAtPosition("ClothingHandsGlovesColorYellow", map.GridCoords);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(actor, glove, "gloves", force: true), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.True);
            foreach (var gun in taggedGuns)
                Assert.That(IsBlocked(actor, gun), Is.False, SPrettyString(gun));
            var crusherAttempt = MakeShot(actor, crusher);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref crusherAttempt);
            Assert.That(crusherAttempt.Cancelled, Is.False);

            // Keep the rule probes unfired. Only the mutation changes between these two shots.
            var firingDisabler = SSpawnAtPosition("WeaponDisabler", map.GridCoords);
            var inactiveHand = hands.EnumerateHands(actor).First(id => id != hands.GetActiveHand(actor));
            Assert.That(hands.TryPickup(actor, firingDisabler, inactiveHand, checkActionBlocker: false), Is.True);
            var actualDisabler = (firingDisabler, SComp<GunComponent>(firingDisabler));
            var shooting = SEntMan.System<SharedGunSystem>();
            var destination = map.GridCoords.Offset(new Vector2(4, 4));
            Assert.That(actualDisabler.Item2.NextFire, Is.LessThanOrEqualTo(Server.Timing.CurTime));
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            Assert.That(shooting.AttemptShoot(actor, actualDisabler, destination), Is.False);
            Assert.That(mutations.RemoveMutation(actor, Hulk), Is.True);
            Assert.That(shooting.AttemptShoot(actor, actualDisabler, destination), Is.True);
            Assert.That(hands.TryDrop(actor, firingDisabler, checkActionBlocker: false), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.True, "Removing the gene must not remove the equipped rule.");

            Assert.That(inventory.TryUnequip(actor, "gloves", force: true), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(hands.TryPickupAnyHand(actor, glove, checkActionBlocker: false), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.False, "A held item is not equipped.");

            var backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            Assert.That(inventory.TryEquip(actor, backpack, "back", force: true), Is.True);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(glove, SComp<StorageComponent>(backpack).Container), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.False, "Items in equipped storage do not impose restrictions.");

            var conductiveGloves = SSpawnAtPosition("ClothingHandsGlovesConducting", map.GridCoords);
            Assert.That(inventory.TryEquip(actor, conductiveGloves, "gloves", force: true), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(inventory.TryUnequip(actor, "gloves", force: true), Is.True);

            var preCancelled = MakeShot(actor, disabler);
            preCancelled.Cancel();
            SEntMan.EventBus.RaiseLocalEvent(actor, ref preCancelled);
            Assert.That(preCancelled.Cancelled, Is.True);

            Assert.That(restrictions.TryAddRule(actor, "unrelated", new GunUseRestrictionRule
            {
                Blacklist = new EntityWhitelist { Tags = [WideTriggerGuard] },
            }), Is.True);
            Assert.That(IsBlocked(actor, disabler), Is.True);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.True);

            var mob = SEntMan.System<MobStateSystem>();
            mob.ChangeMobState(actor, MobState.SoftCrit);
            Assert.That(mutations.HasMutation(actor, Hulk), Is.True);
            mob.ChangeMobState(actor, MobState.Critical);
            Assert.That(mutations.HasMutation(actor, Hulk), Is.False);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.False);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(actor), Is.SameAs(actorRestriction));
            Assert.That(restrictions.TryAddRule(actor, "officer", new GunUseRestrictionRule()), Is.False);
            Assert.That(restrictions.TryAddRule(actor, "unrelated", new GunUseRestrictionRule()), Is.False);

            mob.ChangeMobState(actor, MobState.Alive);
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(IsBlocked(actor, disabler), Is.True);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            mob.ChangeMobState(actor, MobState.Dead);
            Assert.That(mutations.HasMutation(actor, Hulk), Is.False);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(actor), Is.SameAs(actorRestriction));
            mob.ChangeMobState(actor, MobState.Alive);
            Assert.That(IsBlocked(actor, pistol), Is.False);
            Assert.That(IsBlocked(actor, disabler), Is.True);

            Assert.That(restrictions.RemoveRule(actor, "unrelated"), Is.True);
            Assert.That(restrictions.RemoveRule(actor, "unrelated"), Is.False);
            Assert.That(mutations.AddMutation(actor, Ork), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.False, "Ork must not inherit the Hulk gun restriction.");
            Assert.That(SComp<HulkComponent>(actor).FlatFistDamage, Is.Zero);
            Assert.That(SComp<HulkComponent>(actor).PhysicalShoveImmune, Is.False);
            Assert.That(SComp<HulkComponent>(actor).SlipImmune, Is.True);
            Assert.That(SComp<HulkComponent>(actor).KnockdownImmune, Is.True);
            Assert.That(SEntMan.HasComponent<ColdTemperatureModifierComponent>(actor), Is.False);
            Assert.That(GetRate(actor, actor), Is.EqualTo(rateBefore).Within(0.00001f));
            Assert.That(mutations.RemoveMutation(actor, Ork), Is.True);

            mob.ChangeMobState(target, MobState.Critical);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            mutations.TransferMutations(mutations.GetMutatable(actor)!.Value, mutations.GetMutatable(target)!.Value);
            Assert.That(mutations.HasMutation(actor, Hulk), Is.False);
            Assert.That(mutations.HasMutation(target, Hulk), Is.False);
            Assert.That(SEntMan.HasComponent<HulkComponent>(target), Is.False);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(actor), Is.SameAs(actorRestriction));

            // A healthy polymorph transfer reattaches the actual gene source, not a second actor component.
            mob.ChangeMobState(target, MobState.Alive);
            Assert.That(restrictions.TryAddRule(target, "independent", new GunUseRestrictionRule
            {
                Blacklist = new EntityWhitelist { Tags = [WideTriggerGuard] },
            }), Is.True);
            var targetRestriction = SComp<GunUseRestrictionComponent>(target);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            mutations.TransferMutations(mutations.GetMutatable(actor)!.Value, mutations.GetMutatable(target)!.Value);
            Assert.That(mutations.HasMutation(actor, Hulk), Is.False);
            Assert.That(mutations.HasMutation(target, Hulk), Is.True);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(target), Is.SameAs(targetRestriction));
            Assert.That(IsBlocked(target, pistol), Is.True);
            Assert.That(IsBlocked(target, disabler), Is.True);
            Assert.That(mutations.RemoveMutation(target, Hulk), Is.True);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(target), Is.SameAs(targetRestriction));
            Assert.That(IsBlocked(target, pistol), Is.False);
            Assert.That(IsBlocked(target, disabler), Is.True);
            Assert.That(restrictions.RemoveRule(target, "independent"), Is.True);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(target), Is.SameAs(targetRestriction));
            Assert.That(IsBlocked(target, disabler), Is.False);

            var subject = SSpawnAtPosition("MobHuman", map.GridCoords);
            var temperature = SEntMan.System<TemperatureSystem>();
            var tempAlerts = SEntMan.System<AlertsSystem>();
            var damage = SComp<TemperatureDamageComponent>(subject);
            var bodyTemp = SComp<TemperatureComponent>(subject);
            var temperatureKey = AlertKey.ForCategory(TemperatureSystem.TemperatureAlertCategory);

            temperature.SetTemperature(subject, 300f);
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out _), Is.False);
            temperature.ShouldUpdateDamage.Remove((subject, damage));
            Assert.That(mutations.AddMutation(subject, Hulk), Is.True);
            Assert.That(temperature.ShouldUpdateDamage.Contains((subject, damage)), Is.True);
            Assert.That(bodyTemp.Temperature, Is.EqualTo(300f));
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out var state), Is.True);
            Assert.That(state.Type, Is.EqualTo(damage.ColdAlert));

            temperature.ShouldUpdateDamage.Remove((subject, damage));
            Assert.That(mutations.RemoveMutation(subject, Hulk), Is.True);
            Assert.That(temperature.ShouldUpdateDamage.Contains((subject, damage)), Is.True);
            Assert.That(bodyTemp.Temperature, Is.EqualTo(300f));
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out _), Is.False);

            // Homeostatic + Hulk overlap: follow the actual hot-before-cold damage branch.
            Assert.That(mutations.AddMutation(subject, ThermalWeakness), Is.True);
            Assert.That(mutations.AddMutation(subject, Hulk), Is.True);
            Assert.That(damage.ColdDamageThreshold, Is.EqualTo(313.15f).Within(0.01f));
            Assert.That(damage.HeatDamageThreshold, Is.EqualTo(304.15f).Within(0.01f));
            temperature.SetTemperature(subject, 310.15f);
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out state), Is.True);
            Assert.That(state.Type, Is.EqualTo(damage.HotAlert));
            temperature.SetTemperature(subject, 300f);
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out state), Is.True);
            Assert.That(state.Type, Is.EqualTo(damage.ColdAlert));
            temperature.SetTemperature(subject, damage.HeatDamageThreshold);
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out state), Is.True);
            Assert.That(state.Type, Is.EqualTo(damage.HotAlert));
            Assert.That(mutations.RemoveMutation(subject, Hulk), Is.True);
            Assert.That(mutations.RemoveMutation(subject, ThermalWeakness), Is.True);

            var gravity = SEntMan.System<GravitySystem>();
            gravity.EnableGravity(map.GridCoords.EntityId);

            // The real Mutate action must reject an active gene without spending the cast cooldown.
            var caster = SSpawnAtPosition("MobHuman", map.GridCoords);
            var robe = SSpawnAtPosition("ClothingOuterWizardReal", map.GridCoords);
            var hat = SSpawnAtPosition("ClothingHeadHatWizardReal", map.GridCoords);
            Assert.That(inventory.TryEquip(caster, robe, "outerClothing", force: true), Is.True);
            Assert.That(inventory.TryEquip(caster, hat, "head", force: true), Is.True);
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.AddAction(caster, MutateSpell.Id);
            Assert.That(action, Is.Not.Null);
            var spell = (action!.Value, SComp<ActionComponent>(action.Value));

            Assert.That(mutations.AddMutation(caster, Hulk), Is.True);
            var genetic = SComp<HulkComponent>(caster);
            Assert.That(SEntMan.System<SharedMagicSystem>().PassesSpellPrerequisites(action.Value, caster), Is.True);
            Assert.That(actions.PerformAction(caster, spell), Is.False);
            Assert.That(spell.Item2.Cooldown, Is.Null);
            Assert.That(genetic.Duration, Is.Null);
            Assert.That(SComp<HulkComponent>(caster), Is.SameAs(genetic));
            Assert.That(mutations.RemoveMutation(caster, Hulk), Is.True);

            Assert.That(actions.PerformAction(caster, spell), Is.True);
            Assert.That(spell.Item2.Cooldown, Is.Not.Null);
            var magical = SComp<HulkComponent>(caster);
            Assert.That(magical.Duration, Is.GreaterThan(0f));
            Assert.That(magical.LaserEyes, Is.True);
            Assert.That(magical.SlipImmune, Is.True);
            Assert.That(magical.KnockdownImmune, Is.True);
            var stun = SEntMan.System<SharedStunSystem>();
            Assert.That(gravity.IsWeightless(caster), Is.False, "Weightlessness also prevents knockdowns.");
            Assert.That(stun.TryKnockdown(caster, TimeSpan.FromSeconds(2)), Is.False);
            Assert.That(mutations.AddMutation(caster, Hulk), Is.False);
            Assert.That(SComp<HulkComponent>(caster), Is.SameAs(magical));

            var donor = SSpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(mutations.AddMutation(donor, Hulk), Is.True);
            mutations.TransferMutations(mutations.GetMutatable(donor)!.Value, mutations.GetMutatable(caster)!.Value);
            Assert.That(mutations.HasMutation(donor, Hulk), Is.False);
            Assert.That(mutations.HasMutation(caster, Hulk), Is.False);
            Assert.That(SComp<HulkComponent>(caster), Is.SameAs(magical));

            // Normal timed removal leaves admission available again.
            SEntMan.RemoveComponent<HulkComponent>(caster);
            Assert.That(mutations.AddMutation(caster, Hulk), Is.True);
            Assert.That(SComp<HulkComponent>(caster).Duration, Is.Null);
            Assert.That(SComp<HulkComponent>(caster).LaserEyes, Is.False);

            // Losing immunity to knockdown does not remove ordinary stun or stamina immunity.
            Assert.That(stun.TryUpdateStunDuration(caster, TimeSpan.FromSeconds(2)), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(caster), Is.False);
            Assert.That(stun.TryKnockdown(caster, TimeSpan.FromSeconds(2)), Is.True);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(caster), Is.True);
            Assert.That(mutations.RemoveMutation(caster, Hulk), Is.True);

            Assert.That(mutations.AddMutation(donor, Hulk), Is.True);
            var slippery = SEntMan.System<SlipperySystem>();
            var peel = SSpawnAtPosition("TrashBananaPeel", map.GridCoords);
            var beforeSlip = SComp<StaminaComponent>(donor).StaminaDamage;
            Assert.That(slippery.CanSlip(peel, donor), Is.True);
            slippery.TrySlip(peel, SComp<SlipperyComponent>(peel), donor, requiresContact: false);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(donor), Is.True);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(donor), Is.False);
            Assert.That(SComp<StaminaComponent>(donor).StaminaDamage, Is.EqualTo(beforeSlip));
            Assert.That(mutations.RemoveMutation(donor, Hulk), Is.True);

            SEntMan.DeleteEntity(station);
        });
    }

    private ShotAttemptedEvent MakeShot(EntityUid actor, EntityUid gun)
        => new()
        {
            User = actor,
            Used = (gun, SComp<GunComponent>(gun)),
            Quiet = true,
        };

    private bool IsBlocked(EntityUid actor, EntityUid gun)
    {
        var attempt = MakeShot(actor, gun);
        SEntMan.EventBus.RaiseLocalEvent(gun, ref attempt);
        if (!attempt.Cancelled)
            SEntMan.EventBus.RaiseLocalEvent(actor, ref attempt);
        return attempt.Cancelled;
    }

    private DamageSpecifier GetMeleeBonus(EntityUid actor, EntityCoordinates position)
    {
        var blunt = SProtoMan.Index(Blunt);
        var hit = new MeleeHitEvent([], actor, actor, new DamageSpecifier(blunt, 5), null, position)
        {
            BonusDamage = new DamageSpecifier(blunt, 2),
            IsHit = false,
        };
        SEntMan.EventBus.RaiseLocalEvent(actor, hit);
        return hit.BonusDamage;
    }

    private float GetRate(EntityUid actor, EntityUid weapon, MeleeAttackRateContext context = MeleeAttackRateContext.Strike)
    {
        // An arbitrary base rate of 2 highlights that the Hulk rule is multiplicative, not a fixed attack rate.
        var rate = new GetMeleeAttackRateEvent(weapon, 2f, 1f, actor, context);
        SEntMan.EventBus.RaiseLocalEvent(weapon, ref rate);
        if (actor != weapon)
            SEntMan.EventBus.RaiseLocalEvent(actor, ref rate);
        return rate.Rate * rate.Multipliers;
    }
}
