#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Medical.Common.Traumas;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Metabolism;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(MetabolizerSystem))]
public sealed class GroupedMedicineHealingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";
    private static readonly ProtoId<DamageGroupPrototype> BruteDamage = "Brute";
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly WoundSystem _wounds = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damage = null!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = null!;
    [SidedDependency(Side.Server)] private readonly MetabolizerSystem _metabolism = null!;

    private const string GroupedMedicine = "TestArcaneGroupedMedicine";
    private const string MixedMedicine = "TestArcaneMixedMedicine";
    private const string TypedMedicine = "TestArcaneTypedMedicine";
    private const string TemperatureMedicine = "TestArcaneTemperatureMedicine";

    [TestPrototypes]
    private const string Prototypes = """
- type: reagent
  id: TestArcaneGroupedMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:EvenHealthChange
        conditions:
        - !type:ReagentCondition
          reagent: TestArcaneGroupedMedicine
          max: 10
        damage:
          Brute: -4
      - !type:HealthChange
        conditions:
        - !type:ReagentCondition
          reagent: TestArcaneGroupedMedicine
          min: 11
        damage:
          types:
            Blunt: 3

- type: reagent
  id: TestArcaneMixedMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:EvenHealthChange
        damage:
          Brute: -2
          Burn: -2
          Toxin: -2
          Airloss: -2
          Genetic: -2

- type: reagent
  id: TestArcaneTypedMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:HealthChange
        damage:
          types:
            Heat: -4
            Cold: -4

- type: reagent
  id: TestArcaneTemperatureMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:EvenHealthChange
        conditions:
        - !type:TemperatureCondition
          max: 213
        scaleByTemperature:
          min: 100
          max: 213
          scale: 1.6
        damage:
          Brute: -2
""";

    [Test]
    public async Task MedicineTreatsResidualWoundOnlyAfterBleedingStops()
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var slash = Wound(torso, "Slash", 8);
            var bleed = SComp<BleedInflicterComponent>(slash);
            bleed.IsBleeding = true;
            _damage.SetDamage(torso, new DamageSpecifier { DamageDict = { ["Slash"] = 4 } });
            var blood = SComp<BloodstreamComponent>(patient).BloodSolution!.Value;
            Assert.That(_solutions.TryAddReagent(blood, GroupedMedicine, 5), Is.True);

            Tick(patient);
            Assert.That(_damage.GetAllDamage(torso).DamageDict.GetValueOrDefault("Slash"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(slash.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 8), "bleeding blocks wound healing");
            bleed.IsBleeding = false;
            Assert.That(_wounds.CanHealWound(slash), Is.True);
            Tick(patient);
            Assert.That(slash.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 4),
                "medicine must still see the wound once raw damage is gone");
        });
    }

    [Test]
    public async Task OneMetabolicTickSharesItsBudgetWithoutCountingDamageTwice()
    {
        await WithFreshPatient(patient =>
        {
            var arm = _body.GetOrgan(patient, "ArmLeft")!.Value;
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var slash = Wound(torso, "Slash", 8);
            var piercing = Wound(torso, "Piercing", 6);
            var heat = Wound(torso, "Heat", 1);
            _damage.TryChangeDamage(torso, new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } }, ignoreResistances: true);
            _damage.TryChangeDamage(arm, new DamageSpecifier { DamageDict = { ["Slash"] = 4 } }, ignoreResistances: true);
            var fresh = _wounds.GetWoundableWounds((arm, SComp<WoundableComponent>(arm))).Single(w => w.Comp.DamageType == "Slash");
            SComp<BleedInflicterComponent>(fresh).IsBleeding = false;
            SComp<BleedInflicterComponent>(slash).IsBleeding = false;
            SComp<BleedInflicterComponent>(piercing).IsBleeding = true;
            Assert.That(_wounds.CanHealWound(slash), Is.True);
            Assert.That(_wounds.CanHealWound(piercing), Is.False);
            Assert.That(_solutions.TryAddReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, GroupedMedicine, 5), Is.True);

            Tick(patient);
            Assert.That(_damage.GetAllDamage(torso).DamageDict.GetValueOrDefault("Blunt"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Severity(torso, "Blunt"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(slash.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 5), "1 overlapping blunt + 3 residual slash");
            Assert.That(piercing.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 6), "blocked type must not take a share");
            Assert.That(heat.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 1), "outside the Brute group");
            Assert.That(_damage.GetAllDamage(arm).DamageDict.GetValueOrDefault("Slash"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Severity(arm, "Slash"), Is.EqualTo(FixedPoint2.Zero), "each limb keeps its existing budget");
        });
    }

    [TestCase(0.01f, 1f, 6.99f)]
    [TestCase(1f, 0.5f, 6.5f)]
    [TestCase(4f, 0f, 4f)]
    [TestCase(8f, 0f, 0f)]
    [TestCase(12f, 0f, 0f)]
    public async Task TypedHealingRedistributesUnusedShares(float budget, float remainingSmall, float remainingLarge)
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            // Slash and Laceration have the same damage type, but are separate wound prototypes.
            var large = Wound(torso, "Slash", 7);
            var small = Wound(torso, "Laceration", 1, SlashDamage);
            // Isolate wound healing from randomly generated trauma on the laceration.
            var trauma = SEntMan.System<TraumaSystem>();
            foreach (var injury in trauma.GetAllWoundTraumas(small.Owner).ToArray())
                trauma.RemoveTrauma(injury);

            var scar = Wound(torso, "SlashScar", 2, SlashDamage);
            var other = Wound(torso, "Blunt", 2);
            var arm = _body.GetOrgan(patient, "ArmLeft")!.Value;
            var blocked = Wound(arm, "Slash", 3);
            SComp<BleedInflicterComponent>(large).IsBleeding = false;
            SComp<BleedInflicterComponent>(small).IsBleeding = false;
            SComp<BleedInflicterComponent>(blocked).IsBleeding = true;
            Assert.That(_wounds.CanHealWound(large), Is.True);
            Assert.That(_wounds.CanHealWound(small), Is.True);
            Assert.That(_wounds.CanHealWound(scar), Is.False);
            Assert.That(_wounds.CanHealWound(blocked), Is.False);

            Assert.That(_wounds.TryHealWoundsOfType(torso, FixedPoint2.New(budget), SlashDamage, out var healed), Is.True);
            var remaining = FixedPoint2.New(remainingSmall) + FixedPoint2.New(remainingLarge);
            Assert.That(healed, Is.EqualTo((FixedPoint2) 8 - remaining), "spend the full useful budget");
            Assert.That(Severity(torso, "Slash"), Is.EqualTo(remaining));
            Assert.That(small.Comp.WoundSeverityPoint, Is.EqualTo(FixedPoint2.New(remainingSmall)));
            Assert.That(large.Comp.WoundSeverityPoint, Is.EqualTo(FixedPoint2.New(remainingLarge)));
            Assert.That(scar.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 2));
            Assert.That(other.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 2));
            Assert.That(_wounds.TryHealWoundsOfType(arm, FixedPoint2.New(budget), SlashDamage, out var blockedHeal), Is.False);
            Assert.That(blockedHeal, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(blocked.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 3));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SameTypeBlockedWoundsDoNotConsumeAnotherWoundsHealing(bool traumatic)
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var treatable = Wound(torso, "Slash", 7);
            var blocked = Wound(torso, "Laceration", 1, SlashDamage);
            SComp<BleedInflicterComponent>(treatable).IsBleeding = false;
            var trauma = SEntMan.System<TraumaSystem>();
            foreach (var injury in trauma.GetAllWoundTraumas(blocked.Owner).ToArray())
                trauma.RemoveTrauma(injury);

            SComp<BleedInflicterComponent>(blocked).IsBleeding = !traumatic;
            if (traumatic)
            {
                ProtoId<OrganCategoryPrototype>? traumaSource = null;
                trauma.AddTrauma(torso, torso, (blocked.Owner, SComp<TraumaInflicterComponent>(blocked)),
                    TraumaType.OrganDamage, 1, traumaSource);
            }
            Assert.That(_wounds.CanHealWound(treatable), Is.True);
            Assert.That(_wounds.CanHealWound(blocked), Is.False);
            Assert.That(_wounds.TryHealWoundsOfType(torso, 4, SlashDamage, out var healed), Is.True);
            Assert.That(healed, Is.EqualTo((FixedPoint2) 4));
            Assert.That(treatable.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 3));
            Assert.That(blocked.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 1));

            // Explicit override already permits healing blocked wounds. Keep that contract.
            Assert.That(_wounds.TryHealWoundsOfType(torso, 2, SlashDamage, out var overridden, ignoreBlockers: true), Is.True);
            Assert.That(overridden, Is.EqualTo((FixedPoint2) 2));
            Assert.That(treatable.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 2));
            Assert.That(blocked.Comp.WoundSeverityPoint, Is.EqualTo(FixedPoint2.Zero));
        });
    }

    [Test]
    public async Task MixedDamageGroupsHealResidualWounds()
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var types = new[] { "Blunt", "Heat", "Poison", "Asphyxiation", "Cellular" };
            foreach (var type in types)
            {
                var wound = Wound(torso, type, 6);
                Assert.That(_wounds.CanHealWound(wound), Is.True, type);
            }
            Assert.That(_damage.GetAllDamage(torso).GetTotal(), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(_solutions.TryAddReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, MixedMedicine, 5), Is.True);

            Tick(patient);
            using (Assert.EnterMultipleScope())
            {
                foreach (var type in types)
                    Assert.That(Severity(torso, type), Is.EqualTo((FixedPoint2) 4), type);
            }
        });
    }

    [Test]
    public async Task TypedMedicineUsesIndependentDamageTypeBudgets()
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var small = Wound(torso, "Heat", 1);
            var large = Wound(torso, "Burns", 7, HeatDamage);
            var trauma = SEntMan.System<TraumaSystem>();
            foreach (var injury in trauma.GetAllWoundTraumas(large.Owner).ToArray())
                trauma.RemoveTrauma(injury);
            var cold = Wound(torso, "Cold", 6);
            Assert.That(_wounds.CanHealWound(small), Is.True);
            Assert.That(_wounds.CanHealWound(large), Is.True);
            Assert.That(_wounds.CanHealWound(cold), Is.True);

            Assert.That(_solutions.TryAddReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, TypedMedicine, 5), Is.True);
            Tick(patient);

            Assert.That(Severity(torso, "Heat"), Is.EqualTo((FixedPoint2) 4));
            Assert.That(Severity(torso, "Cold"), Is.EqualTo((FixedPoint2) 2));
            Assert.That(small.Comp.WoundSeverityPoint, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(large.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 4));
        });
    }

    [Test]
    public async Task NonMedicineEvenHealingRetainsRawOnlyBehavior()
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var wound = Wound(torso, "Blunt", 6);
            Assert.That(_wounds.CanHealWound(wound), Is.True);
            _damage.HealEvenly(torso, -4, BruteDamage);
            Assert.That(wound.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 6));
        });
    }

    [TestCase(100f, 4)]
    [TestCase(310f, 6)]
    public async Task GroupedMedicineRespectsTemperatureScaling(float temperature, int expected)
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var wound = Wound(torso, "Blunt", 6);
            Assert.That(_wounds.CanHealWound(wound), Is.True);
            SComp<TemperatureComponent>(patient).Temperature = temperature;
            Assert.That(_solutions.TryAddReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, TemperatureMedicine, 5), Is.True);
            Tick(patient);
            Assert.That(Severity(torso, "Blunt"), Is.EqualTo((FixedPoint2) expected));
        });
    }

    [Test]
    public async Task MetaphysicalGroupUsesTheSameHealingPath()
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var wound = Wound(torso, "Holy", 6);
            Assert.That(_wounds.CanHealWound(wound), Is.True);
            // Eldritch Essence applies this effect in digestion, gated behind a Heretic/Ghoul mind.
            // Test the actual effect directly, independently of those antagonist mechanics.
            SEntMan.System<SharedEntityEffectsSystem>().ApplyEffect(patient,
                new EvenHealthChange { Damage = { ["Metaphysical"] = -3 } });
            Assert.That(Severity(torso, "Holy"), Is.EqualTo((FixedPoint2) 3));
        });
    }

    [Test]
    public async Task GroupedMedicinesCanDisableHealingAtOverdose()
    {
        await WithFreshPatient(patient =>
        {
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var wound = Wound(torso, "Blunt", 5);
            Assert.That(_wounds.CanHealWound(wound), Is.True);
            Assert.That(_solutions.TryAddReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, GroupedMedicine, 15), Is.True);
            Tick(patient);
            Assert.That(_damage.GetAllDamage(torso).GetTotal(), Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(Severity(torso, "Blunt"), Is.GreaterThanOrEqualTo((FixedPoint2) 5));
        });
    }

    private async Task WithFreshPatient(Action<EntityUid> check)
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            // Keep the entire check in one server action so vacuum damage cannot spend part of the treatment.
            var patient = SSpawnAtPosition("MobHuman", TestMap!.GridCoords);
            var bloodstream = SComp<BloodstreamComponent>(patient);
            Assert.That(_solutions.ResolveSolution(patient, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution), Is.True);
            Assert.That(_damage.GetAllDamage(patient).GetTotal(), Is.EqualTo(FixedPoint2.Zero), "patient must start undamaged");
            check(patient);
        });
    }

    private Entity<WoundComponent> Wound(EntityUid part, EntProtoId proto, int severity, ProtoId<DamageTypePrototype>? type = null)
    {
        Assert.That(_wounds.TryInduceWound((part, SComp<WoundableComponent>(part)), proto, severity, out var wound, damageType: type), Is.True);
        return wound!.Value;
    }

    private FixedPoint2 Severity(EntityUid part, string type) =>
        _wounds.GetWoundableWounds((part, SComp<WoundableComponent>(part)))
            .Where(w => w.Comp.DamageType == type && !w.Comp.IsScar)
            .Aggregate(FixedPoint2.Zero, (sum, w) => sum + w.Comp.WoundSeverityPoint);

    private void Tick(EntityUid patient)
    {
        // Run exactly one real bloodstream metabolism pass without independent wound/bleeding ticks.
        foreach (var organ in _body.GetOrgans<MetabolizerComponent>(patient))
            organ.Comp.NextUpdate = SGameTiming.CurTime;
        _metabolism.Update(0f);
    }
}
