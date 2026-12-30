#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Targeting;
using Content.Medical.Shared.Targeting;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Server.Atmos.Components;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Repairable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

public sealed class IpcWeldingTest : InteractionTest
{
    private EntityUid _patient;
    private EntityUid _welder;
    private DamageableSystem Damage => SEntMan.System<DamageableSystem>();
    private WoundSystem Wounds => SEntMan.System<WoundSystem>();

    private async Task SetUpRepair()
    {
        await SpawnTarget("MobIPC");
        _welder = ToServer(await PlaceInHands("Welder"));
        await Server.WaitPost(() =>
        {
            _patient = STarget!.Value;
            var repair = SComp<RepairableComponent>(_patient);
            repair.DamageValue = null;
            repair.Damage = new DamageSpecifier { DamageDict = { ["Piercing"] = -10, ["Slash"] = -10 } };
            repair.BleedStopAmount = 100;
            repair.DoAfterDelay = 1;
            repair.FuelCost = 0;
            repair.AutoDoAfter = true;
            SEntMan.Dirty(_patient, repair);
            // Keep the test map's vacuum from adding unrelated damage.
            if (SEntMan.HasComponent<BarotraumaComponent>(_patient))
                SEntMan.RemoveComponent<BarotraumaComponent>(_patient);
        });
    }

    private Entity<WoundableComponent?> Part(string category)
    {
        var uid = SEntMan.System<BodySystem>().GetOrgan(_patient, category)!.Value;
        return (uid, SComp<WoundableComponent>(uid));
    }

    private Entity<WoundComponent> Injure(Entity<WoundableComponent?> part, string type, int amount, bool woundOnly = false)
    {
        Damage.ChangeDamage(part.Owner, new DamageSpecifier { DamageDict = { [type] = amount } }, ignoreResistances: true);
        if (woundOnly)
        {
            var rawOnly = new DamageSpecifier { DamageDict = { [type] = -amount }, Flags = DamageSpecifier.DamageFlags.NoWounds };
            Damage.ChangeDamage(part.Owner, rawOnly, ignoreResistances: true);
        }

        return Wounds.GetWoundableWounds(part).Single(w => w.Comp.DamageType == type);
    }

    private float Severity(Entity<WoundableComponent?> part, string type)
        => Wounds.GetWoundableWounds(part).Where(w => w.Comp.DamageType == type).Sum(w => w.Comp.WoundSeverityPoint.Float());

    private bool StartWelding()
    {
        InteractSys.InteractUsing(SPlayer, _welder, _patient, SEntMan.GetCoordinates(TargetCoords));
        return ActiveDoAfters.Any();
    }

    private async Task CompleteRepairPass()
    {
        var ticks = 1;
        await Server.WaitAssertion(() =>
        {
            var pending = ActiveDoAfters.Single(after => after.Args.Event is RepairDoAfterEvent);
            var remaining = pending.StartTime + pending.Args.Delay - SGameTiming.CurTime;
            ticks = Math.Max(1, (int) Math.Ceiling(remaining / SGameTiming.TickPeriod) + 1);
        });
        await RunTicks(ticks);
    }

    [Test]
    public async Task WeldingClosesTheLeakBeforeHealingItsWound()
    {
        await SetUpRepair();
        await Server.WaitAssertion(() =>
        {
            var wound = Injure(Part("ArmLeft"), "Piercing", 20);
            Assert.That(SComp<BleedInflicterComponent>(wound.Owner).IsBleeding, Is.True);
            Assert.That(StartWelding(), Is.True);
        });
        await CompleteRepairPass();
        await Server.WaitAssertion(() =>
        {
            var part = Part("ArmLeft");
            Assert.That(Damage.GetTotalDamage(part.Owner), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(Severity(part, "Piercing"), Is.EqualTo(10));
        });
        await CompleteRepairPass();
        await Server.WaitAssertion(() =>
        {
            var part = Part("ArmLeft");
            Assert.That(Damage.GetTotalDamage(part.Owner), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Severity(part, "Piercing"), Is.Zero);
            Assert.That(ActiveDoAfters.Any(), Is.False);
        });
    }

    [TestCase("Piercing", true, true)]
    [TestCase("Piercing", false, false)]
    [TestCase("Heat", true, false)]
    public async Task WeldingStartsOnlyForTreatableResidualWounds(string type, bool healable, bool expected)
    {
        await SetUpRepair();
        await Server.WaitAssertion(() =>
        {
            var part = Part("ArmLeft");
            var wound = Injure(part, type, 5, woundOnly: true);
            wound.Comp.CanBeHealed = healable;
            Assert.That(Damage.GetTotalDamage(part.Owner), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(StartWelding(), Is.EqualTo(expected));
        });
        if (expected)
            await CompleteRepairPass();
        else
            await RunTicks(2);
        await Server.WaitAssertion(() => Assert.That(Severity(Part("ArmLeft"), type), Is.EqualTo(expected ? 0 : 5)));
    }

    [Test]
    public async Task WoundOnlyDamageConsumesOneBudgetAcrossLimbs()
    {
        await SetUpRepair();
        string[] limbs = ["ArmLeft", "ArmRight", "LegLeft"];
        await Server.WaitAssertion(() =>
        {
            foreach (var limb in limbs)
                Injure(Part(limb), "Piercing", 5, woundOnly: true);
            Assert.That(StartWelding(), Is.True);
        });
        await CompleteRepairPass();
        await Server.WaitAssertion(() => Assert.That(limbs.Sum(limb => Severity(Part(limb), "Piercing")), Is.EqualTo(5)));
        await CompleteRepairPass();
        await Server.WaitAssertion(() => Assert.That(limbs.Sum(limb => Severity(Part(limb), "Piercing")), Is.Zero));
    }

    [TestCase(1f, 5f, 1f)]
    [TestCase(1.25f, 6f, 1.5f)]
    public async Task BleedBudgetFlowsAcrossWoundsAndLimbsWithoutBypassingBlockers(float scaling, float budget, float expectedRemaining)
    {
        await SetUpRepair();
        var bleeds = new List<BleedInflicterComponent>();
        await Server.WaitAssertion(() =>
        {
            var toolSettings = SComp<RepairableComponent>(_patient);
            toolSettings.AutoDoAfter = false;
            toolSettings.BleedStopAmount = budget;
            SEntMan.EnsureComponent<TargetingComponent>(SPlayer);
            SEntMan.System<SharedTargetingSystem>().SetTarget(SPlayer, TargetBodyPart.LeftArm);
            foreach (var (limb, type) in new[] { ("ArmLeft", "Slash"), ("ArmLeft", "Piercing"), ("ArmRight", "Piercing") })
            {
                var wound = Injure(Part(limb), type, 10, woundOnly: true);
                wound.Comp.CanBeHealed = false;
                var bleed = SComp<BleedInflicterComponent>(wound.Owner);
                bleed.BleedingAmountRaw = 2;
                bleed.Scaling = scaling;
                bleed.IsBleeding = true;
                bleeds.Add(bleed);
            }
            Assert.That(StartWelding(), Is.True);
        });
        await CompleteRepairPass();
        await Server.WaitAssertion(() =>
        {
            Assert.That(bleeds.Sum(b => b.BleedingAmount.Float()), Is.EqualTo(expectedRemaining));
            Assert.That(bleeds[2].BleedingAmount.Float(), Is.EqualTo(expectedRemaining));
            Assert.That(bleeds.Count(b => b.IsBleeding), Is.EqualTo(1));
            Assert.That(Severity(Part("ArmLeft"), "Slash") + Severity(Part("ArmLeft"), "Piercing")
                + Severity(Part("ArmRight"), "Piercing"), Is.EqualTo(30));
            Assert.That(ActiveDoAfters.Any(), Is.False);
        });
    }
}
