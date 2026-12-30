#nullable enable
using System.Linq;
using Content.Arcane.Common.Medical.Heart;
using Content.Arcane.Common.Medical.Defibrillator;
using Content.Arcane.Server.Medical.Defibrillator;
using Content.Arcane.Shared.Medical.Defibrillator;
using Content.Arcane.Shared.Medical.Heart;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Medical.Shared.DelayedDeath;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Medical;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Medical.Common.Targeting;
using Content.Shared.FixedPoint;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(HeartRateSystem))]
public sealed class HeartRateTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly HeartRateSystem _heart = null!;
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly SharedBuckleSystem _buckle = null!;

    private const string ShockMedicine = "TestArcaneShockMedicine";
    private const string ShockGroupMedicine = "TestArcaneShockGroupMedicine";
    private const string ShockCriticalMedicine = "TestArcaneShockCriticalMedicine";
    private const string ShockOverdoseMedicine = "TestArcaneShockOverdoseMedicine";

    [TestPrototypes]
    private const string Prototypes = """
- type: reagent
  id: TestArcaneShockMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:HealthChange
        damage:
          types:
            Asphyxiation: -1

- type: reagent
  id: TestArcaneShockGroupMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:EvenHealthChange
        damage:
          Airloss: -2

- type: reagent
  id: TestArcaneShockCriticalMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:HealthChange
        conditions:
        - !type:NestedCondition
          proto: MobCritical
        damage:
          types:
            Asphyxiation: -3

- type: reagent
  id: TestArcaneShockOverdoseMedicine
  name: reagent-name-nothing
  desc: reagent-desc-nothing
  physicalDesc: reagent-physical-desc-nothing
  metabolisms:
    Bloodstream:
      effects:
      - !type:HealthChange
        damage:
          types:
            Asphyxiation: -1
      - !type:HealthChange
        conditions:
        - !type:ReagentCondition
          reagent: TestArcaneShockOverdoseMedicine
          min: 1
        damage:
          types:
            Asphyxiation: 3
""";

    [Test]
    [RunOnSide(Side.Server)]
    public void BleedingPausesOnlyWhileDead()
    {
        var patient = SSpawn("MobHuman");
        var blood = SEntMan.System<BloodstreamSystem>();
        var states = SEntMan.System<MobStateSystem>();
        var stream = SComp<BloodstreamComponent>(patient);
        Assert.That(blood.TryModifyBleedAmount(patient, 5));
        var initial = blood.GetBloodLevel(patient);
        states.ChangeMobState(patient, MobState.Dead);
        blood.TickBleed((patient, stream));
        Assert.That(blood.GetBloodLevel(patient), Is.EqualTo(initial));
        Assert.That(stream.BleedAmount, Is.Positive);
        states.ChangeMobState(patient, MobState.Critical);
        blood.TickBleed((patient, stream));
        Assert.That(blood.GetBloodLevel(patient), Is.LessThan(initial));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void RateUpdatesRespectRestartCapsAndStabilisation()
    {
        var uid = SSpawn("OrganHumanHeart");
        var heart = SComp<HeartRateComponent>(uid);
        var restartRate = heart.FibrillationCaps.X / 2f;
        _heart.SetRate(uid, heart, 0f, false);
        _heart.UpdateRate(uid, heart, restartRate, false);
        Assert.That(_heart.GetState(heart), Is.EqualTo(HeartState.Stopped));

        _heart.UpdateRate(uid, heart, restartRate, true);
        Assert.That(heart.CurrentRate, Is.EqualTo(restartRate));
        Assert.That(_heart.GetState(heart), Is.EqualTo(HeartState.Fibrillating));

        _heart.UpdateRate(uid, heart, heart.NormalRate, false, highCap: heart.NormalRate);
        Assert.That(heart.CurrentRate, Is.EqualTo(heart.NormalRate));
        Assert.That(_heart.GetState(heart), Is.EqualTo(HeartState.Stable));

        _heart.SetRate(uid, heart, 250f, true);
        _heart.UpdateRate(uid, heart, 3f, false, highCap: 230f);
        Assert.That(heart.CurrentRate, Is.EqualTo(250f));

        _heart.SetRate(uid, heart, 30f, true);
        _heart.UpdateRate(uid, heart, -2f, false, lowCap: 55f);
        Assert.That(heart.CurrentRate, Is.EqualTo(30f));

        _heart.SetRate(uid, heart, heart.NormalRate + 1f, true);
        _heart.UpdateRate(uid, heart, 5f, false, autoStabilisation: true);
        Assert.That(heart.CurrentRate, Is.EqualTo(heart.NormalRate));
        _heart.UpdateRate(uid, heart, 5f, false, autoStabilisation: true);
        Assert.That(heart.CurrentRate, Is.EqualTo(heart.NormalRate), "Stabilising medicine must not oscillate around the resting rate.");
        _heart.UpdateRate(uid, heart, -5f, false, autoStabilisation: true);
        Assert.That(heart.CurrentRate, Is.EqualTo(heart.NormalRate - 5f), "A destabilising effect must retain its direction at the resting rate.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void CirculationAndStasisFollowThePatient()
    {
        var patient = SSpawn("MobHuman");
        var uid = _body.GetOrgan(patient, "Heart")!.Value;
        var heart = SComp<HeartRateComponent>(uid);

        var healthy = new FindWorkingHeartEvent();
        SEntMan.EventBus.RaiseLocalEvent(patient, ref healthy);
        Assert.That(healthy.Found, Is.True);

        SEntMan.RemoveComponent<HeartRateComponent>(uid);
        var unsimulated = new FindWorkingHeartEvent();
        SEntMan.EventBus.RaiseLocalEvent(patient, ref unsimulated);
        Assert.That(unsimulated.Found, Is.True, "A legacy heart must retain circulation without pulse simulation.");
        heart = SEntMan.AddComponent<HeartRateComponent>(uid);

        _heart.SetRate(uid, heart, 0f, false);
        var stopped = new FindWorkingHeartEvent();
        SEntMan.EventBus.RaiseLocalEvent(patient, ref stopped);
        Assert.That(stopped.Found, Is.False);
        Assert.That(stopped.DoEffects, Is.True);

        var bed = SSpawn("StasisBed");
        Assert.That(_buckle.TryBuckle(patient, null, bed), Is.True);
        var stasis = new FindWorkingHeartEvent();
        SEntMan.EventBus.RaiseLocalEvent(patient, ref stasis);
        Assert.That(stasis.DoEffects, Is.False);

        _body.RemoveOrgan(patient, uid);
        Assert.That(SEntMan.HasComponent<DelayedDeathComponent>(patient), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    [RunOnSide(Side.Server)]
    public void BrainReinsertionKeepsTheAppropriateMissingHeartBehavior(bool hasCirculation)
    {
        var patient = SSpawn("MobHuman");
        if (!hasCirculation)
            SEntMan.RemoveComponent<BloodstreamComponent>(patient);

        var heart = _body.GetOrgan(patient, "Heart")!.Value;
        var brain = _body.GetOrgan(patient, "Brain")!.Value;
        Assert.That(_body.RemoveOrgan(patient, heart), Is.True);
        Assert.That(SEntMan.HasComponent<DelayedDeathComponent>(patient), Is.EqualTo(!hasCirculation));

        Assert.That(_body.RemoveOrgan(patient, brain), Is.True);
        Assert.That(SEntMan.HasComponent<DelayedDeathComponent>(patient), Is.True);
        Assert.That(_body.InsertOrgan(patient, brain), Is.True);
        Assert.That(SEntMan.HasComponent<DelayedDeathComponent>(patient), Is.EqualTo(!hasCirculation));
        Assert.That(_body.InsertOrgan(patient, heart), Is.True);
    }

    [Test]
    public async Task FullBloodVolumeDoesNotCureBradycardia()
    {
        var hearts = new List<(EntityUid Uid, float UpperBound)>();
        await Server.WaitPost(() =>
        {
            foreach (var fibrillating in new[] { true, false })
            {
                var patient = SSpawn("MobHuman");
                var heartUid = _body.GetOrgan(patient, "Heart")!.Value;
                var heart = SComp<HeartRateComponent>(heartUid);
                var upperBound = fibrillating ? heart.FibrillationCaps.X : heart.NormalRate;
                var rate = fibrillating ? upperBound / 2f : (heart.FibrillationCaps.X + upperBound) / 2f;
                _heart.SetRate(heartUid, heart, rate, true);
                hearts.Add((heartUid, upperBound));
            }
        });

        await RunSeconds(1.1f);
        await Server.WaitPost(() =>
        {
            foreach (var (uid, upperBound) in hearts)
            {
                Assert.That(SComp<HeartRateComponent>(uid).CurrentRate, Is.GreaterThan(0f).And.LessThan(upperBound),
                    "A full bloodstream must not instantly restore a low pulse to its resting rate.");
            }
        });
    }

    [Test]
    public async Task NaturalStabilisationLeavesStableBoundsAndStopsAtNormal()
    {
        var hearts = new Dictionary<float, EntityUid>();
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                var patient = SSpawn("MobHuman");
                var uid = _body.GetOrgan(patient, "Heart")!.Value;
                var heart = SComp<HeartRateComponent>(uid);
                heart.RateUpdateModifier = 0.02f;
                var offset = i switch
                {
                    0 => heart.FibrillationCaps.X - heart.NormalRate,
                    1 => heart.FibrillationCaps.Y - heart.NormalRate,
                    _ => 0.05f,
                };
                _heart.SetRate(uid, heart, heart.NormalRate + offset, true);
                hearts.Add(offset, uid);
            }
        });

        await RunSeconds(1.1f);
        await Server.WaitPost(() =>
        {
            foreach (var (offset, uid) in hearts)
            {
                var heart = SComp<HeartRateComponent>(uid);
                Assert.That(MathF.Abs(heart.CurrentRate - heart.NormalRate), Is.LessThan(MathF.Abs(offset)));
            }
            var nearNormal = SComp<HeartRateComponent>(hearts[0.05f]);
            Assert.That(nearNormal.CurrentRate, Is.EqualTo(nearNormal.NormalRate));
        });
        await RunSeconds(2.1f);
        await Server.WaitPost(() =>
        {
            var nearNormal = SComp<HeartRateComponent>(hearts[0.05f]);
            Assert.That(nearNormal.CurrentRate, Is.EqualTo(nearNormal.NormalRate));
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void AutomaticRestartRespectsTheImplantedHeart()
    {
        var patient = SSpawn("MobHuman");
        var uid = _body.GetOrgan(patient, "Heart")!.Value;
        var heart = SComp<HeartRateComponent>(uid);
        var defib = SSpawn("DefibrillatorCompact");
        var defibHeart = SComp<HeartDefibrillatorComponent>(defib);
        defibHeart.AutoStabilisation = true;
        defibHeart.BpmZapHealFlatline = heart.FibrillationCaps.Y + 1f;
        _heart.SetRate(uid, heart, 0f, false);
        var zap = new DefibrillatorTreatmentEvent(defib, patient, true);
        SEntMan.EventBus.RaiseLocalEvent(patient, ref zap);
        Assert.That(_heart.GetState(heart), Is.EqualTo(HeartState.Stable));
        Assert.That(heart.CurrentRate, Is.GreaterThan(0f));

        var donor = SSpawn("OrganMothHeart");
        Assert.That(_body.RemoveOrgan(patient, uid), Is.True);
        Assert.That(_body.InsertOrgan(patient, donor), Is.True);
        var transplanted = SComp<HeartRateComponent>(donor);
        defibHeart.BpmZapHealFlatline = transplanted.FibrillationCaps.Y + 1f;
        _heart.SetRate(donor, transplanted, 0f, false);
        SEntMan.EventBus.RaiseLocalEvent(patient, ref zap);
        Assert.That(_heart.GetState(transplanted), Is.EqualTo(HeartState.Stable));
        Assert.That(transplanted.CurrentRate, Is.EqualTo(transplanted.FibrillationCaps.Y));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ShockMedicineUsesTherapeuticConditionsAndDistinctReagents()
    {
        var patient = SSpawn("MobHuman");
        var blood = SComp<BloodstreamComponent>(patient);
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.ResolveSolution(patient, blood.BloodSolutionName, ref blood.BloodSolution, out var solution), Is.True);
        var medicine = SEntMan.System<OxygenMedicineSystem>();

        var dose = OxygenMedicineSystem.ShockDose;
        Add(ShockMedicine, dose / 2f);
        var half = Healing();
        Assert.That(half, Is.Positive);
        Add(ShockMedicine, dose / 4f);
        Assert.That(Healing(), Is.EqualTo(half * 1.5f).Within(0.001f));
        Add(ShockMedicine, dose / 4f);
        var full = Healing();
        Assert.That(full, Is.EqualTo(half * 2f).Within(0.001f));
        Add(ShockMedicine, 1);
        Assert.That(Healing(), Is.EqualTo(full), "More of the same reagent must not count as another dose.");

        Add(ShockGroupMedicine, dose);
        Assert.That(Healing(), Is.GreaterThan(full), "A separate Airloss-group medicine contributes to suffocation treatment.");
        Remove(ShockGroupMedicine, dose);
        Remove(ShockMedicine, dose + 1);

        Add(ShockCriticalMedicine, dose);
        var critical = Healing();
        Assert.That(critical, Is.Positive, "A critical-only medicine qualifies without changing the living patient's state.");
        Add(ShockMedicine, dose);
        Assert.That(Healing(), Is.EqualTo(Math.Max(critical, full)), "Critical and general treatment must not stack.");
        Remove(ShockCriticalMedicine, dose);
        Remove(ShockMedicine, dose);

        Add(ShockOverdoseMedicine, 0.5f);
        Assert.That(Healing(), Is.Positive);
        Add(ShockOverdoseMedicine, 1);
        Assert.That(Healing(), Is.Zero, "Simultaneous damage must outweigh the healing branch in an overdose.");
        Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Alive));

        float Healing() => medicine.GetShockHealing(patient, blood.BloodSolution!.Value);
        void Add(string reagent, float quantity)
            => Assert.That(solutions.TryAddReagent(blood.BloodSolution!.Value, reagent, quantity), Is.True);
        void Remove(string reagent, float quantity)
            => solutions.RemoveReagent(blood.BloodSolution!.Value, reagent, quantity);
    }

    [Test]
    public async Task ManualModesAreAvailableLocallyAndReplicateSelection()
    {
        await Pair.CreateTestMap();
        NetEntity defibNet = default;
        NetEntity userNet = default;
        EntityUid? previousAttachment = null;
        int modeCount = default, selectedMode = default;
        try
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawnAtPosition("MobHuman", TestMap!.GridCoords);
                var defib = SSpawnAtPosition("Defibrillator", TestMap.GridCoords);
                previousAttachment = ServerSession!.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(ServerSession, user);
                var manual = SComp<ManualDefibrillatorComponent>(defib);
                var configuredModes = manual.BpmZapMode.Keys.Intersect(manual.BpmZapFlatlineMode.Keys).ToArray();
                Assert.That(configuredModes, Is.Not.Empty);
                modeCount = configuredModes.Length;
                Assert.That(configuredModes.Any(mode => mode != manual.Mode), Is.True, "A second mode is required to exercise selection.");
                selectedMode = configuredModes.First(mode => mode != manual.Mode);
                defibNet = SEntMan.GetNetEntity(defib);
                userNet = SEntMan.GetNetEntity(user);
            });
            await RunSeconds(0.2f);
            await RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var verbs = CEntMan.System<SharedVerbSystem>().GetLocalVerbs(CEntMan.GetEntity(defibNet),
                    CEntMan.GetEntity(userNet), new List<Type> { typeof(ActivationVerb), typeof(AlternativeVerb), typeof(Verb), typeof(ExamineVerb) }).ToList();
                var modes = verbs.Where(v => v.Category?.Text == Loc.GetString("arcane-defibrillator-mode-category")).ToList();
                Assert.That(modes, Has.Count.EqualTo(modeCount), "Modes must exist without requesting server verbs.");
                var firstMode = verbs.IndexOf(modes[0]);
                Assert.That(modes.All(v => v.GetType() == typeof(Verb)), Is.True,
                    "Mode choices must not replace Z or Alt+Z actions.");
                Assert.That(verbs.FindIndex(v => v is ActivationVerb), Is.GreaterThanOrEqualTo(0).And.LessThan(firstMode));
                Assert.That(verbs.FindIndex(v => v is AlternativeVerb), Is.GreaterThanOrEqualTo(0).And.LessThan(firstMode),
                    "Battery ejection must keep its Alt+Z priority.");
                Assert.That(verbs.IndexOf(modes[^1]), Is.LessThan(verbs.FindIndex(v => v is ExamineVerb)));
            });
            await Server.WaitPost(() => Assert.That(SEntMan.System<ManualDefibrillatorSystem>()
                .SetMode((SEntMan.GetEntity(defibNet), SComp<ManualDefibrillatorComponent>(SEntMan.GetEntity(defibNet))), selectedMode), Is.True));
            await RunSeconds(0.2f);
            await RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(CEntMan.GetComponent<ManualDefibrillatorComponent>(
                CEntMan.GetEntity(defibNet)).Mode, Is.EqualTo(selectedMode)));
        }
        catch (Exception error)
        {
            TestContext.Error.WriteLine(error);
            throw;
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previousAttachment));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void DeliveredShockTreatsBeforeRevivalAndPenalizesAnotherDevice()
    {
        var patient = SSpawn("MobHuman");
        var damage = SEntMan.System<DamageableSystem>();
        var mob = SEntMan.System<MobStateSystem>();
        var blood = SComp<BloodstreamComponent>(patient);
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.ResolveSolution(patient, blood.BloodSolutionName, ref blood.BloodSolution, out _), Is.True);
        var medicine = SEntMan.System<OxygenMedicineSystem>();
        var dose = OxygenMedicineSystem.ShockDose;
        Assert.That(solutions.TryAddReagent(blood.BloodSolution!.Value, ShockCriticalMedicine, dose + 1), Is.True);
        var healing = medicine.GetShockHealing(patient, blood.BloodSolution!.Value);
        Assert.That(healing, Is.Positive);
        damage.TryChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = healing + 20, ["Bloodloss"] = healing / 2f + 10 } }, true,
            targetPart: TargetBodyPart.Vital);
        var thresholds = SEntMan.System<MobThresholdSystem>();
        var deathThreshold = thresholds.CheckVitalDamage(patient) - FixedPoint2.New(0.1f);
        Assert.That(deathThreshold, Is.GreaterThan(FixedPoint2.Zero));
        thresholds.SetMobStateThreshold(patient, deathThreshold / 2, MobState.SoftCrit);
        thresholds.SetMobStateThreshold(patient, deathThreshold * 3 / 4, MobState.Critical);
        thresholds.SetMobStateThreshold(patient, deathThreshold, MobState.Dead);
        mob.ChangeMobState(patient, MobState.Dead);
        var heartUid = _body.GetOrgan(patient, "Heart")!.Value;
        var heart = SComp<HeartRateComponent>(heartUid);
        _heart.SetRate(heartUid, heart, 0f, false);

        var defib = SSpawn("DefibrillatorOneHandedUnpowered");
        SComp<DefibrillatorComponent>(defib).ZapHeal = new DamageSpecifier();
        SComp<DefibrillatorComponent>(defib).ZapDelay = TimeSpan.FromSeconds(1);
        SComp<HeartDefibrillatorComponent>(defib).BpmZapHealFlatline = heart.FibrillationCaps.X;
        Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(defib), Is.True);
        var system = SEntMan.System<SharedDefibrillatorSystem>();
        Assert.That(system.CanZap(defib, patient), Is.True);
        system.Zap(defib, patient, patient);
        Assert.That(damage.GetAllDamage(patient).DamageDict["Asphyxiation"], Is.EqualTo(FixedPoint2.New(20)));
        Assert.That(damage.GetAllDamage(patient).DamageDict["Bloodloss"], Is.EqualTo(FixedPoint2.New(10)));
        Assert.That(thresholds.CheckVitalDamage(patient), Is.LessThan(deathThreshold));
        Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.Not.EqualTo(MobState.Dead));
        Assert.That(heart.CurrentRate, Is.GreaterThan(0f));
        Assert.That(blood.BloodSolution!.Value.Comp.Solution.GetTotalPrototypeQuantity(ShockCriticalMedicine),
            Is.EqualTo(FixedPoint2.New(1)));

        damage.TryChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = healing } }, true,
            targetPart: TargetBodyPart.Vital);
        mob.ChangeMobState(patient, MobState.Dead);
        var heat = damage.GetAllDamage(patient).DamageDict.GetValueOrDefault("Heat");
        var anotherDefib = SSpawn("DefibrillatorCompact");
        SComp<DefibrillatorComponent>(anotherDefib).ZapHeal = new DamageSpecifier();
        Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(anotherDefib), Is.True);
        system.Zap(anotherDefib, patient, SSpawn("MobHuman"));
        Assert.That(damage.GetAllDamage(patient).DamageDict["Asphyxiation"], Is.EqualTo(FixedPoint2.New(20 + healing)));
        Assert.That(damage.GetAllDamage(patient).DamageDict["Heat"] - heat, Is.GreaterThan(FixedPoint2.Zero));
        Assert.That(blood.BloodSolution!.Value.Comp.Solution.GetTotalPrototypeQuantity(ShockCriticalMedicine),
            Is.EqualTo(FixedPoint2.New(1)), "An early repeat shock must not consume medicine.");

        foreach (var prototype in new[] { "DefibrillatorCompact", "DefibrillatorSyndicate" })
        {
            var untreated = SSpawn("MobHuman");
            damage.TryChangeDamage(untreated, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = 60 } }, true,
                targetPart: TargetBodyPart.Vital);
            mob.ChangeMobState(untreated, MobState.Dead);
            var automatic = SSpawn(prototype);
            SComp<DefibrillatorComponent>(automatic).ZapHeal = new DamageSpecifier();
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(automatic), Is.True);
            system.Zap(automatic, untreated, patient);
            Assert.That(damage.GetAllDamage(untreated).DamageDict["Asphyxiation"], Is.EqualTo(FixedPoint2.New(60)),
                "Automatic defibrillators must not heal suffocation without medicine.");
        }

        var partialPatient = SSpawn("MobHuman");
        var partialBlood = SComp<BloodstreamComponent>(partialPatient);
        Assert.That(solutions.ResolveSolution(partialPatient, partialBlood.BloodSolutionName,
            ref partialBlood.BloodSolution, out _), Is.True);
        Assert.That(solutions.TryAddReagent(partialBlood.BloodSolution!.Value, ShockMedicine,
            dose / 2f), Is.True);
        var partialHealing = medicine.GetShockHealing(partialPatient, partialBlood.BloodSolution!.Value);
        Assert.That(partialHealing, Is.Positive);
        damage.TryChangeDamage(partialPatient,
            new DamageSpecifier { DamageDict = { ["Asphyxiation"] = partialHealing + 20, ["Bloodloss"] = partialHealing / 2f + 10 } }, true,
            targetPart: TargetBodyPart.Vital);
        mob.ChangeMobState(partialPatient, MobState.Dead);
        var partialShock = new DefibrillatorTreatmentEvent(defib, patient, true);
        SEntMan.EventBus.RaiseLocalEvent(partialPatient, ref partialShock);
        Assert.That(damage.GetAllDamage(partialPatient).DamageDict["Asphyxiation"], Is.EqualTo(FixedPoint2.New(20)));
        Assert.That(damage.GetAllDamage(partialPatient).DamageDict["Bloodloss"], Is.EqualTo(FixedPoint2.New(10)));
        Assert.That(partialBlood.BloodSolution!.Value.Comp.Solution.GetTotalPrototypeQuantity(ShockMedicine), Is.EqualTo(FixedPoint2.Zero));

        var stoppedPatient = SSpawn("MobHuman");
        mob.ChangeMobState(stoppedPatient, MobState.Dead);
        var stoppedHeartUid = _body.GetOrgan(stoppedPatient, "Heart")!.Value;
        _heart.SetRate(stoppedHeartUid, SComp<HeartRateComponent>(stoppedHeartUid), 0f, false);
        var loweringDefib = SSpawn("DefibrillatorOneHandedUnpowered");
        var manual = SEntMan.EnsureComponent<ManualDefibrillatorComponent>(loweringDefib);
        var noRestartMode = manual.BpmZapMode.Keys.Intersect(manual.BpmZapFlatlineMode.Keys).First();
        manual.BpmZapFlatlineMode[noRestartMode] = 0f;
        Assert.That(SEntMan.System<ManualDefibrillatorSystem>().SetMode((loweringDefib, manual), noRestartMode), Is.True);
        Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(loweringDefib), Is.True);
        system.Zap(loweringDefib, stoppedPatient, patient);
        Assert.That(SComp<MobStateComponent>(stoppedPatient).CurrentState, Is.EqualTo(MobState.Dead),
            "A mode which cannot restart the required heart must not report a revival.");
    }
}
