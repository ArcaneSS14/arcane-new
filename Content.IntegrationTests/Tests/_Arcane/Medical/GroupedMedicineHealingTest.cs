#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Metabolism;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(MetabolizerSystem))]
public sealed class GroupedMedicineHealingTest : InteractionTest
{
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly WoundSystem _wounds = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damage = null!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = null!;
    [SidedDependency(Side.Server)] private readonly MetabolizerSystem _metabolism = null!;

    [TestCase("SalicylicAcid", 4)]
    [TestCase("Bicaridine", 1)]
    public async Task MedicineTreatsResidualWoundOnlyAfterBleedingStops(string reagent, int perTick)
    {
        await SpawnTarget("MobHuman");
        await Server.WaitAssertion(() =>
        {
            var patient = STarget!.Value;
            var torso = _body.GetOrgan(patient, "Torso")!.Value;
            var slash = Wound(torso, "Slash", 8);
            var bleed = SComp<BleedInflicterComponent>(slash);
            bleed.IsBleeding = true;
            _damage.SetDamage(torso, new DamageSpecifier { DamageDict = { ["Slash"] = perTick } });
            var blood = SComp<BloodstreamComponent>(patient).BloodSolution!.Value;
            Assert.That(_solutions.TryAddReagent(blood, reagent, 5), Is.True);

            Tick(patient);
            Assert.That(_damage.GetAllDamage(torso).DamageDict.GetValueOrDefault("Slash"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(slash.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) 8), "bleeding blocks wound healing");
            bleed.IsBleeding = false;
            Assert.That(_wounds.CanHealWound(slash), Is.True);
            Tick(patient);
            Assert.That(slash.Comp.WoundSeverityPoint, Is.EqualTo((FixedPoint2) (8 - perTick)),
                "medicine must still see the wound once raw damage is gone");
        });
    }

    [Test]
    public async Task OneMetabolicTickSharesItsBudgetWithoutCountingDamageTwice()
    {
        await SpawnTarget("MobHuman");
        await Server.WaitAssertion(() =>
        {
            var patient = STarget!.Value;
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
            Assert.That(_solutions.TryAddReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, "SalicylicAcid", 5), Is.True);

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

    private Entity<WoundComponent> Wound(EntityUid part, EntProtoId proto, int severity)
    {
        Assert.That(_wounds.TryInduceWound((part, SComp<WoundableComponent>(part)), proto, severity, out var wound), Is.True);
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
            organ.Comp.NextUpdate = STiming.CurTime;
        _metabolism.Update(0f);
    }
}
