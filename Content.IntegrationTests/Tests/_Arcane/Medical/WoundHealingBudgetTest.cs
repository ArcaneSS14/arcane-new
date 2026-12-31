#nullable enable
using System.Linq;
using Content.Arcane.Common.Medical.Skills;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Healing;
using Content.Medical.Common.Targeting;
using Content.Medical.Common.Traumas;
using Content.Medical.Shared.DoAfter;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Medical;
using Content.Shared.Medical.Healing;
using Content.Shared.Metabolism;
using Content.Shared.Stacks;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(HealingSystem))]
public sealed class WoundHealingBudgetTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private static readonly EntProtoId BluntWound = "Blunt";
    private static readonly EntProtoId FirstAid = "FirstAidKnowledge";
    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly ProtoId<ReagentPrototype> Sugar = "Sugar";
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly WoundSystem _wounds = null!;
    [SidedDependency(Side.Server)] private readonly TraumaSystem _trauma = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damage = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = null!;

    [TestCase("MobHuman", "Blood")]
    [TestCase("MobGingerbread", "Butter")]
    public async Task BloodPackFillsOnlyUsefulSpace(string species, string reagent)
    {
        await SpawnTarget(species);
        var pack = await PlaceInHands("Bloodpack", 2);
        var expected = FixedPoint2.Zero;
        var sugar = FixedPoint2.Zero;
        var water = FixedPoint2.Zero;
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var stream = SComp<BloodstreamComponent>(patient);
            stream.NextUpdate = STiming.CurTime + TimeSpan.FromMinutes(1);
            foreach (var organ in _body.GetOrgans<MetabolizerComponent>(patient))
                organ.Comp.NextUpdate = stream.NextUpdate;
            Assert.That(_solutions.ResolveSolution(patient, stream.BloodSolutionName, ref stream.BloodSolution, out var blood), Is.True);
            blood!.RemoveAllSolution();
            var reference = stream.BloodReferenceSolution;
            var equilibrium = Math.Min(1f, stream.MaxVolumeModifier);
            var normal = reference.GetTotalPrototypeQuantity(reagent) * equilibrium;
            var missing = FixedPoint2.Min((FixedPoint2) 20, normal * 0.5f);
            var room = missing * 0.5f;
            Assert.That(room, Is.GreaterThan(FixedPoint2.Zero));
            foreach (var (referenceReagent, quantity) in reference)
            {
                var amount = quantity * equilibrium;
                if (referenceReagent.Prototype == reagent)
                    amount -= missing;
                blood.AddReagent(referenceReagent, amount);
            }
            expected = blood.GetTotalPrototypeQuantity(reagent) + room;
            sugar = blood.GetTotalPrototypeQuantity(Sugar);
            water = blood.AvailableVolume - room;
            Assert.That(water, Is.GreaterThan(FixedPoint2.Zero));
            blood.AddReagent(Water.Id, water);
            var uid = SEntMan.GetEntity(pack);
            var heal = SComp<HealingComponent>(uid);
            // A controlled dose can replace more than the remaining space.
            heal.ModifyBloodLevel = -reference.Volume.Float();
            heal.Delay = TimeSpan.FromSeconds(0.1);
            SEntMan.Dirty(uid, heal);
        });

        await Interact(awaitDoAfters: false);
        await RunSeconds(0.4f);
        await Server.WaitPost(() =>
        {
            var blood = SComp<BloodstreamComponent>(STarget!.Value).BloodSolution!.Value.Comp.Solution;
            Assert.That(blood.Volume, Is.EqualTo(blood.MaxVolume));
            Assert.That(blood.GetTotalPrototypeQuantity(reagent), Is.EqualTo(expected));
            Assert.That(blood.GetTotalPrototypeQuantity(Sugar), Is.EqualTo(sugar));
            Assert.That(blood.GetTotalPrototypeQuantity(Water), Is.EqualTo(water));
            Assert.That(SComp<StackComponent>(SEntMan.GetEntity(pack)).Count, Is.EqualTo(1));
            Assert.That(SComp<DoAfterComponent>(SPlayer).DoAfters.Values.Any(d =>
                !d.Cancelled && !d.Completed && d.Args.Event is HealingDoAfterEvent), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnePackCannotSpendTheSameHealingOnTwoLimbs(bool mixedDamage)
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 1);
        (int Level, int Experience) beforePractice = default;
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            _knowledge.EnsureKnowledge(brain, FirstAid);
            var practice = _knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp;
            beforePractice = (practice.LearnedLevel, practice.Experience);
            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            Assert.That(selection.Part, Is.Not.Null);
            var first = selection.Part!.Value;
            var second = _body.GetOrgan(patient, "ArmLeft")!.Value;
            if (second == first)
                second = _body.GetOrgan(patient, "Torso")!.Value;
            if (mixedDamage)
                _damage.TryChangeDamage(first, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, ignoreResistances: true);
            Assert.That(_wounds.TryInduceWound((first, SComp<WoundableComponent>(first)), BluntWound,
                mixedDamage ? 5 : 10, out _), Is.True);
            Assert.That(_wounds.TryInduceWound((second, SComp<WoundableComponent>(second)), BluntWound, 10, out _), Is.True);
            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -10 } };
            healing.Delay = TimeSpan.FromSeconds(0.1);
            SEntMan.Dirty(uid, healing);
        });
        await RunSeconds(0.2f);
        await Interact();
        await RunSeconds(0.4f);
        await Server.WaitPost(() =>
        {
            Assert.That(_wounds.TryGetBodyWounds(STarget!.Value, out var wounds), Is.True);
            Assert.That(wounds.Where(w => w.Comp.DamageType == "Blunt").Sum(w => w.Comp.WoundSeverityPoint.Int()), Is.EqualTo(10));
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            var practice = _knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp;
            Assert.That(practice.LearnedLevel > beforePractice.Level ||
                practice.LearnedLevel == beforePractice.Level && practice.Experience > beforePractice.Experience, Is.True);
        });
    }

    [Test]
    public async Task PartialTreatmentConsumesADoseAndGrantsFirstAidPractice()
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 2);
        (int Level, int Experience) beforePractice = default;
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            _knowledge.EnsureKnowledge(brain, FirstAid);
            var practice = _knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp;
            beforePractice = (practice.LearnedLevel, practice.Experience);
            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            var first = selection.Part!.Value;
            var second = _body.GetOrgan(patient, "ArmLeft")!.Value;
            if (second == first)
                second = _body.GetOrgan(patient, "ArmRight")!.Value;

            Assert.That(_wounds.TryInduceWound((first, SComp<WoundableComponent>(first)), BluntWound, 5, out _), Is.True);
            Assert.That(_wounds.TryInduceWound((second, SComp<WoundableComponent>(second)), BluntWound, 5, out var blocked), Is.True);
            var wound = blocked!.Value.Owner;
            ProtoId<OrganCategoryPrototype>? traumaSource = null;
            _trauma.AddTrauma(second, second, (wound, SComp<TraumaInflicterComponent>(wound)), TraumaType.OrganDamage, 1, traumaSource);
            var attempt = new PartHealAttemptEvent();
            SEntMan.EventBus.RaiseLocalEvent(second, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);

            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -10 } };
            healing.Delay = TimeSpan.FromSeconds(1);
            healing.BloodlossModifier = 0;
            healing.ModifyBloodLevel = 0;
            Assert.That(SComp<StackComponent>(uid).Count, Is.EqualTo(2), "starting dose count");
            SEntMan.Dirty(uid, healing);
        });

        await RunSeconds(0.2f);
        await Interact(awaitDoAfters: false);
        await RunSeconds(1.25f); // Past the first dose, but not a second application.
        await Server.WaitPost(() =>
        {
            Assert.That(_wounds.TryGetBodyWounds(STarget!.Value, out var wounds), Is.True);
            Assert.That(wounds.Where(w => w.Comp.DamageType == "Blunt").Sum(w => w.Comp.WoundSeverityPoint.Int()), Is.EqualTo(5));
            Assert.That(SComp<StackComponent>(SEntMan.GetEntity(pack)).Count, Is.EqualTo(1));
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            var practice = _knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp;
            Assert.That(practice.LearnedLevel > beforePractice.Level ||
                practice.LearnedLevel == beforePractice.Level && practice.Experience > beforePractice.Experience, Is.True);
        });
    }

    [TestCase(0.5f, 0.8f)]
    [TestCase(0.9f, 0.6f)]
    public async Task RepeatedHealingKeepsConfiguredDelayAndTheUsersModifier(float baseDelay, float limbMultiplier)
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 3);
        var expectedDelay = 0d;
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var hand = _body.GetOrgan(SPlayer, "HandLeft")!.Value;
            SEntMan.EnsureComponent<DoAfterDelayMultiplierComponent>(hand).Multiplier = limbMultiplier;
            _knowledge.EnsureKnowledge(_knowledge.GetContainer(SPlayer)!.Value, FirstAid, 5);
            var skillTime = new GetHealingTimeMultiplierEvent(1f);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref skillTime);
            expectedDelay = baseDelay * limbMultiplier * skillTime.Multiplier;

            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            Assert.That(selection.Part, Is.Not.Null);
            var part = selection.Part!.Value;
            Assert.That(_wounds.TryInduceWound((part, SComp<WoundableComponent>(part)), BluntWound, 10, out _), Is.True);

            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -5 } };
            healing.Delay = TimeSpan.FromSeconds(baseDelay);
            SEntMan.Dirty(uid, healing);
        });

        await RunSeconds(0.2f);
        await Interact(awaitDoAfters: false);
        var started = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            var after = GetActiveHealing();
            started = after.StartTime;
            Assert.That(after.Args.Delay.TotalSeconds, Is.EqualTo(expectedDelay).Within(0.001), "first dose");
        });

        await RunSeconds((float) expectedDelay + 0.1f);
        await Server.WaitPost(() =>
        {
            var after = GetActiveHealing();
            Assert.That(after.StartTime, Is.GreaterThan(started), "the first dose really completed");
            Assert.That(after.Args.Delay.TotalSeconds, Is.EqualTo(expectedDelay).Within(0.001), "repeated dose");
        });

        Content.Shared.DoAfter.DoAfter GetActiveHealing() => SComp<DoAfterComponent>(SPlayer).DoAfters.Values
            .Single(d => !d.Cancelled && !d.Completed && d.Args.Event is HealingDoAfterEvent);
    }

}
