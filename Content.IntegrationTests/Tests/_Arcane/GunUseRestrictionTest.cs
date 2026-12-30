using System.Linq;
using System.Numerics;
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
using Content.Trauma.Shared.Genetics.Mutations;
using Content.Trauma.Shared.Wizard.Mutate;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(GunUseRestrictionSystem))]
public sealed class GunUseRestrictionTest : GameTest
{
    private static readonly EntProtoId<MutationComponent> Hulk = "MutationHulk";
    private static readonly EntProtoId<MutationComponent> ThermalWeakness = "MutationThermalWeakness";
    private static readonly EntProtoId MutateSpell = "ActionMutateSpell";
    private static readonly ProtoId<TagPrototype> Sidearm = "Sidearm";
    private static readonly ProtoId<TagPrototype> WideTriggerGuard = "WideTriggerGuard";

    [Test]
    public async Task RestrictionsCombineAndFollowTheirOwnSources()
    {
        var map = await Pair.CreateTestMap();
        EntityUid actor = default;
        EntityUid target = default;
        EntityUid pistol = default;
        EntityUid disabler = default;
        EntityUid station = default;
        GunUseRestrictionComponent actorRestriction = default!;
        await Server.WaitAssertion(() =>
        {
            actor = SSpawnAtPosition("MobHuman", map.GridCoords);
            target = SSpawnAtPosition("MobHuman", map.GridCoords);
            pistol = SSpawnAtPosition("WeaponPistolMk58", map.GridCoords);
            disabler = SSpawnAtPosition("WeaponDisabler", map.GridCoords);
            // The test owns its rule inputs instead of freezing the live weapon catalog.
            var tags = SEntMan.System<TagSystem>();
            tags.AddTag(pistol, Sidearm);
            tags.RemoveTag(pistol, WideTriggerGuard);
            tags.AddTags(disabler, Sidearm, WideTriggerGuard);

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
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var knife = SSpawnAtPosition("KitchenKnife", map.GridCoords);
            var strikeRate = melee.GetAttackRate(actor, actor);
            var heldRate = melee.GetAttackRate(knife, actor);
            var grabRate = melee.GetAttackRate(actor, actor, context: MeleeAttackRateContext.Grab);
            var disarmRate = melee.GetAttackRate(actor, actor, context: MeleeAttackRateContext.Disarm);
            Assert.That(mutations.AddMutation(actor, Hulk), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.True);
            Assert.That(IsBlocked(actor, disabler), Is.True);
            Assert.That(SEntMan.GetComponent<GunUseRestrictionComponent>(actor), Is.SameAs(actorRestriction));
            var hulk = SComp<HulkComponent>(actor);
            Assert.That(melee.GetAttackRate(actor, actor), Is.EqualTo(strikeRate * hulk.FistAttackRateMultiplier).Within(0.00001f));
            Assert.That(melee.GetAttackRate(knife, actor), Is.EqualTo(heldRate).Within(0.00001f));
            Assert.That(melee.GetAttackRate(actor, actor, context: MeleeAttackRateContext.Grab), Is.EqualTo(grabRate).Within(0.00001f));
            Assert.That(melee.GetAttackRate(actor, actor, context: MeleeAttackRateContext.Disarm), Is.EqualTo(disarmRate).Within(0.00001f));

            var stamina = SEntMan.System<SharedStaminaSystem>();
            var staminaBefore = SComp<StaminaComponent>(actor).StaminaDamage;
            stamina.TakeStaminaDamage(actor, 10f, ignoreResist: true);
            Assert.That(SComp<StaminaComponent>(actor).StaminaDamage, Is.EqualTo(staminaBefore));

            // Normal disarm really reaches PhysicalShove instead of testing a synthetic cancellation alone.
            var combat = SEntMan.System<SharedCombatModeSystem>();
            SEntMan.System<SharedTransformSystem>().SetCoordinates(target, map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            var shoveAttacker = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(-0.5f, 0f)));
            var originalShoveImmunity = hulk.PhysicalShoveImmune;
            hulk.PhysicalShoveImmune = true;
            combat.SetInCombatMode(shoveAttacker, true);
            Assert.That(melee.AttemptDisarmAttack(shoveAttacker, shoveAttacker, SComp<MeleeWeaponComponent>(shoveAttacker), actor), Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(actor), Is.False);
            hulk.PhysicalShoveImmune = originalShoveImmunity;
            combat.SetInCombatMode(shoveAttacker, false);

            var cuffs = SSpawnAtPosition("Handcuffs", map.GridCoords);
            var expectedBreakout = SComp<HandcuffComponent>(cuffs).BreakoutTime * hulk.BreakoutDurationMultiplier;
            var cuffing = SEntMan.System<SharedCuffableSystem>();
            Assert.That(cuffing.TryAddNewCuffs(actor, target, cuffs), Is.True);
            Assert.That(cuffing.IsCuffed(actor), Is.True);
            cuffing.TryUncuff(actor, actor);
            if (hulk.BreakoutDurationMultiplier > 0f)
            {
                Assert.That(cuffing.IsCuffed(actor), Is.True);
                var uncuffAction = SComp<DoAfterComponent>(actor).DoAfters.Values.Single(d =>
                    d.Args.Event is UnCuffDoAfterEvent && !d.Cancelled && !d.Completed);
                Assert.That(uncuffAction.Args.Delay.TotalSeconds, Is.EqualTo(expectedBreakout).Within(0.01));
                SEntMan.System<SharedDoAfterSystem>().Cancel(uncuffAction.Id);
                cuffing.Uncuff(actor, null, cuffs);
            }
            else
                Assert.That(cuffing.IsCuffed(actor), Is.False);

            // Use the real mech gun path: the pilot's gene must not restrict the mech as the shooter.
            var shooterHands = SEntMan.System<SharedHandsSystem>();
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

            var formerHulk = SSpawnAtPosition("MobHuman", map.GridCoords);
            var unmutatedAttacker = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(-0.5f, 0f)));
            Assert.That(mutations.AddMutation(formerHulk, Hulk), Is.True);
            Assert.That(mutations.RemoveMutation(formerHulk, Hulk), Is.True);
            combat.SetInCombatMode(unmutatedAttacker, true);
            Assert.That(melee.AttemptDisarmAttack(unmutatedAttacker, unmutatedAttacker,
                SComp<MeleeWeaponComponent>(unmutatedAttacker), formerHulk), Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(formerHulk), Is.True);
            combat.SetInCombatMode(unmutatedAttacker, false);

            alerts.SetLevel(station, "Amber", playSound: false, announce: false, force: true);
            var glove = SSpawnAtPosition("ClothingHandsGlovesLatex", map.GridCoords);
            var equipmentRule = SEntMan.AddComponent<EquippedGunUseRestrictionComponent>(glove);
            equipmentRule.Slots = SlotFlags.GLOVES;
            equipmentRule.Rules.Add("equipment", new GunUseRestrictionRule
            {
                Whitelist = new EntityWhitelist { Tags = [WideTriggerGuard] },
            });
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(actor, glove, "gloves", force: true), Is.True);
            Assert.That(IsBlocked(actor, pistol), Is.True);
            Assert.That(IsBlocked(actor, disabler), Is.False);

            // Keep the rule probes unfired. Only the mutation changes between these two shots.
            var firingDisabler = SSpawnAtPosition("WeaponDisabler", map.GridCoords);
            SEntMan.System<TagSystem>().AddTag(firingDisabler, WideTriggerGuard);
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
            var damage = SComp<TemperatureDamageComponent>(subject);
            var bodyTemp = SComp<TemperatureComponent>(subject);
            var tempAlerts = SEntMan.System<AlertsSystem>();
            var temperatureKey = AlertKey.ForCategory(TemperatureSystem.TemperatureAlertCategory);
            var startTemperature = bodyTemp.Temperature;
            var hadAlert = tempAlerts.TryGetAlertState(subject, temperatureKey, out var initialAlert);

            temperature.ShouldUpdateDamage.Remove((subject, damage));
            Assert.That(mutations.AddMutation(subject, Hulk), Is.True);
            var modifier = SComp<ColdTemperatureModifierComponent>(subject);
            var hasModifier = modifier.ThresholdOffset != 0f || modifier.DamageMultiplier != 1f;
            if (hasModifier)
                Assert.That(temperature.ShouldUpdateDamage.Contains((subject, damage)), Is.True);
            Assert.That(bodyTemp.Temperature, Is.EqualTo(startTemperature));

            temperature.ShouldUpdateDamage.Remove((subject, damage));
            Assert.That(mutations.RemoveMutation(subject, Hulk), Is.True);
            if (hasModifier)
                Assert.That(temperature.ShouldUpdateDamage.Contains((subject, damage)), Is.True);
            Assert.That(bodyTemp.Temperature, Is.EqualTo(startTemperature));
            Assert.That(SEntMan.HasComponent<ColdTemperatureModifierComponent>(subject), Is.False);
            Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out var restoredAlert), Is.EqualTo(hadAlert));
            if (hadAlert)
                Assert.That(restoredAlert.Type, Is.EqualTo(initialAlert.Type));

            // Check overlapping thresholds only when current mutation data produces an overlap.
            Assert.That(mutations.AddMutation(subject, ThermalWeakness), Is.True);
            Assert.That(mutations.AddMutation(subject, Hulk), Is.True);
            var thermalModifier = SComp<ColdTemperatureModifierComponent>(subject);
            var effectiveCold = damage.ColdDamageThreshold + thermalModifier.ThresholdOffset;
            if ((thermalModifier.ThresholdOffset != 0f || thermalModifier.DamageMultiplier != 1f) &&
                effectiveCold >= damage.HeatDamageThreshold && damage.HeatDamage.AnyPositive() && damage.ColdDamage.AnyPositive())
            {
                temperature.SetTemperature(subject, damage.HeatDamageThreshold);
                Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out var alert), Is.True);
                Assert.That(alert.Type, Is.EqualTo(damage.HotAlert));
                temperature.SetTemperature(subject, damage.HeatDamageThreshold - 1f);
                Assert.That(tempAlerts.TryGetAlertState(subject, temperatureKey, out alert), Is.True);
                Assert.That(alert.Type, Is.EqualTo(damage.ColdAlert));
            }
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
            var stun = SEntMan.System<SharedStunSystem>();
            Assert.That(gravity.IsWeightless(caster), Is.False, "Weightlessness also prevents knockdowns.");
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

            // Losing immunity to knockdown does not remove ordinary stun or stamina immunity.
            Assert.That(stun.TryUpdateStunDuration(caster, TimeSpan.FromSeconds(2)), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(caster), Is.False);
            var geneticKnockdownImmune = SComp<HulkComponent>(caster).KnockdownImmune;
            Assert.That(stun.TryKnockdown(caster, TimeSpan.FromSeconds(2)), Is.EqualTo(!geneticKnockdownImmune));
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(caster), Is.EqualTo(!geneticKnockdownImmune));
            Assert.That(mutations.RemoveMutation(caster, Hulk), Is.True);

            Assert.That(mutations.AddMutation(donor, Hulk), Is.True);
            var slippery = SEntMan.System<SlipperySystem>();
            var peel = SSpawnAtPosition("TrashBananaPeel", map.GridCoords);
            var beforeSlip = SComp<StaminaComponent>(donor).StaminaDamage;
            var donorHulk = SComp<HulkComponent>(donor);
            Assert.That(slippery.CanSlip(peel, donor), Is.EqualTo(!donorHulk.SlipImmune));
            if (!donorHulk.SlipImmune)
                slippery.TrySlip(peel, SComp<SlipperyComponent>(peel), donor, requiresContact: false);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(donor), Is.EqualTo(!donorHulk.SlipImmune && !donorHulk.KnockdownImmune));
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
}
