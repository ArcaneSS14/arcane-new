using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Client.Chemistry;
using Content.Arcane.Shared.Chemistry;
using NUnit.Framework;
using static Content.Arcane.Client.Chemistry.NanoChemPlanSolver;

namespace Content.Tests.Client._Arcane.Chemistry;

[TestFixture]
public sealed class NanoChemPlanSolverArcaneTests
{
    [Test]
    public void SharedCatalystReserveCannotBeSpentOnAnotherOrder()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Base"), I("C", 2, catalyst: true)], [A("A")], quantized: true),
            R("B", [I("C", 3)], [A("B")]),
            R("D", [I("Base"), I("C", 8, catalyst: true)], [A("D")]),
        ], new HashSet<string> { "Base", "C" });

        var plan = solver.Calculate([A("A"), A("B"), A("D")]);

        Assert.That(plan.Catalysts["C"], Is.EqualTo(2m));
        Assert.That(plan.Stock["C"], Is.EqualTo(5m));
        Assert.That(plan.Orders[2].Steps.Single().Inputs.Single(input => input.Catalyst).Amount, Is.EqualTo(0.01m));
        Assert.That(plan.Incomplete, Is.Empty);
    }

    [Test]
    public void MutagenicFertilizerStocksEachCatalystDoseForFiftyUnitBeaker()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("EZNutrient", [I("Nitrogen"), I("Phosphorus"), I("Potassium")], [A("EZNutrient", 3)]),
            R("UnstableMutagen", [I("Radium"), I("Phosphorus"), I("Chlorine")], [A("UnstableMutagen", 3)]),
            R("MutagenicFertilizer", [I("EZNutrient"), I("UnstableMutagen", catalyst: true)], [A("MutagenicFertilizer")]),
        ], new HashSet<string> { "Nitrogen", "Phosphorus", "Potassium", "Radium", "Chlorine" });

        var plan = solver.Calculate([A("MutagenicFertilizer", 150)], equipment:
            new Equipment(true, 50, ChemMaster: true, Settings: NanoChemSettings.Standard, TriggerMaxPour: 120));

        Assert.That(plan.Incomplete, Is.Empty);
        var order = plan.Orders.Single();
        Assert.That(order.PlannedQuantity, Is.EqualTo(150m));
        var production = order.Steps.Single(step => step.Output.Id == "UnstableMutagen");
        var fertilizer = order.Steps.Single(step => step.Output.Id == "MutagenicFertilizer");
        var withdrawals = fertilizer.Batches!.Sum(batch => batch.Repeat *
            batch.InputSources!["UnstableMutagen"].Where(source => source.StepIndex == production.Index).Sum(source => source.Quantity));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(withdrawals, Is.EqualTo(4m));
            Assert.That(plan.Catalysts["UnstableMutagen"], Is.EqualTo(withdrawals));
            Assert.That(BufferWithdrawals(order)["UnstableMutagen"], Is.EqualTo(withdrawals));
            Assert.That(production.Used, Is.EqualTo(withdrawals));
            Assert.That(production.Output.Quantity, Is.EqualTo(6m));
        }
    }

    [Test]
    public void CreditOnlyUndeliveredByproductFromEarlierOperations()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Raw")], [A("A"), A("By")]),
            R("B", [I("By")], [A("B")]),
        ], new HashSet<string> { "Raw", "By" });

        var plan = solver.Calculate([A("A"), A("B"), A("A")]);

        Assert.That(plan.Stock["Raw"], Is.EqualTo(2m));
        Assert.That(plan.Stock.ContainsKey("By"), Is.False);
        Assert.That(plan.Orders.Select(order => order.Steps.Count), Is.EqualTo(new[] { 1, 1, 1 }));
    }

    [Test]
    public void PreferredAuthorizedRecipeBeatsDefault()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Default")], [A("A")]),
            R("Alternate", [I("Chosen")], [A("A")]),
        ], new HashSet<string> { "Default", "Chosen" });

        var plan = solver.Calculate([A("A")], new Dictionary<string, string> { ["A"] = "Alternate" });

        Assert.That(plan.Orders.Single().Steps.Single().Recipe.Id, Is.EqualTo("Alternate"));
        Assert.That(plan.Stock, Does.ContainKey("Chosen"));
        Assert.That(plan.Stock, Does.Not.ContainKey("Default"));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void PreferredRecipeAlsoAppliesToIntermediatesAndCatalysts(bool catalyst, bool stocked)
    {
        var stock = new HashSet<string> { "Feed", "Default", "Chosen" };
        if (stocked)
            stock.Add("B");
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Feed"), I("B", catalyst: catalyst)], [A("A")]),
            R("B", [I("Default")], [A("B")]),
            R("Alternate", [I("Chosen")], [A("B")]),
        ], stock);

        var plan = solver.Calculate([A("A")], new Dictionary<string, string> { ["B"] = "Alternate" });

        Assert.That(plan.Orders.Single().Steps.Any(step => step.Recipe.Id == "Alternate"), Is.True);
        Assert.That(plan.Stock, Does.ContainKey("Chosen").And.Not.ContainKey("Default"));
    }

    [Test]
    public void PreferredCyclicOrUnknownRecipeFallsBackWithoutLeakingStock()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Raw")], [A("A")]),
            R("Loop", [I("Temporary"), I("B")], [A("A")]),
            R("B", [I("A")], [A("B")]),
            R("Temporary", [I("Waste")], [A("Temporary")]),
        ], new HashSet<string> { "Raw", "Waste" });

        foreach (var choice in new[] { "Loop", "NotAuthorized" })
        {
            var plan = solver.Calculate([A("A")], new Dictionary<string, string> { ["A"] = choice });
            Assert.That(plan.Orders.Single().Steps.Single().Recipe.Id, Is.EqualTo("A"));
            Assert.That(plan.Stock, Does.ContainKey("Raw"));
            Assert.That(plan.Stock, Does.Not.ContainKey("Waste"));
            Assert.That(plan.Incomplete, Is.Empty);
        }
    }

    [TestCase(false, 1)]
    [TestCase(true, 2)]
    public void ConsolidateIntermediatesOnlyIfTheirInputsAreAlreadyAvailable(bool dependsOnByproduct, int expected)
    {
        var solver = new NanoChemPlanSolver(
        [
            R("M", [I("Feed")], [A("M")]),
            R("P", [I("M")], dependsOnByproduct ? [A("P"), A("Feed")] : [A("P")]),
            R("Q", [I("M")], [A("Q")]),
            R("Final", [I("P"), I("Q")], [A("Final")]),
        ], new HashSet<string> { "Feed" });

        var plan = solver.Calculate([A("Final")]);
        var steps = plan.Orders.Single().Steps;
        Assert.That(steps.Count(step => step.Recipe.Id == "M"), Is.EqualTo(expected));
        Assert.That(steps[^1].Recipe.Id, Is.EqualTo("Final"));
        Assert.That(plan.Stock["Feed"], Is.EqualTo(dependsOnByproduct ? 1m : 2m));
    }

    [Test]
    public void ConsolidateAcrossOrdersButDoNotMergeTheirFinalBatches()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("M", [I("Raw")], [A("M")]),
            R("Final", [I("M")], [A("Final")]),
        ], new HashSet<string> { "Raw" });

        var plan = solver.Calculate([A("Final"), A("Final")]);

        Assert.That(plan.Orders[0].Steps.Select(step => step.Output), Is.EqualTo(new[] { A("M", 2), A("Final") }));
        Assert.That(plan.Orders[1].Steps.Single().Output, Is.EqualTo(A("Final")));
        var merged = plan.Orders[0].Steps[0];
        Assert.That(merged.InputSources!["Raw"], Is.EqualTo(new[] { new SupplySource(null, 2) }));
        Assert.That(plan.Orders[1].Steps.Single().InputSources!["M"],
            Is.EqualTo(new[] { new SupplySource(merged.Index, 1) }));
        Assert.That(plan.Stock["Raw"], Is.EqualTo(2m));
    }

    [Test]
    public void FractionalRunCreditsOnlyItsRepresentableSurplus()
    {
        var solver = new NanoChemPlanSolver([R("A", [I("Raw")], [A("A", 2)])], new HashSet<string> { "Raw" });

        var plan = solver.Calculate([A("A", 0.01m), A("A", 0.01m), A("A", 0.01m)]);

        Assert.That(plan.Stock["Raw"], Is.EqualTo(0.02m));
        Assert.That(plan.Orders.Select(order => order.Steps.Count), Is.EqualTo(new[] { 1, 0, 1 }));
        Assert.That(plan.Orders[0].Steps.Single().Output.Quantity, Is.EqualTo(0.02m));
    }

    [Test]
    public void BruizineWithDispenserRoundsOnlyTheIntermediateAndPreservesRatios()
    {
        var plan = BruizineSolver().Calculate([A("Bruizine", 100)], equipment: new Equipment(true, 960));
        var order = plan.Orders.Single();
        Assert.That(plan.Incomplete, Is.Empty);
        Assert.That(order.PlannedQuantity, Is.EqualTo(100m));
        Assert.That(order.Steps.Select(step => step.Output.Quantity), Is.EqualTo(new[] { 27m, 50m, 100m }));
        Assert.That(plan.Stock["Oxygen"], Is.EqualTo(9m));
        Assert.That(plan.Stock["Carbon"], Is.EqualTo(34m));
        Assert.That(plan.Stock["Lithium"], Is.EqualTo(45m));
        Assert.That(plan.Stock["Sugar"], Is.EqualTo(59m));
        Assert.That(order.Steps[^1].Batches!.Single().Peak, Is.EqualTo(145m));
    }

    [Test]
    public void SmallBeakerFitsInputsAndOutputsInEverySeparateBatch()
    {
        var plan = BruizineSolver().Calculate([A("Bruizine", 100)], equipment: new Equipment(true, 60));
        var steps = plan.Orders.Single().Steps;
        Assert.That(plan.Incomplete, Is.Empty);
        Assert.That(steps.SelectMany(step => step.Batches!).All(batch => batch.Peak <= 60), Is.True);
        Assert.That(steps[^1].Batches!.Select(batch => (batch.Repeat, batch.Output)),
            Is.EqualTo(new[] { (2, 40m), (1, 20m) }));
    }

    [TestCase(89, 80)]
    [TestCase(90, 100)]
    [TestCase(111, 120)]
    public void FinalOrderRoundsEitherWayButReportsActualOutput(int requested, int expected)
    {
        var plan = BruizineSolver().Calculate([A("Bruizine", requested)], equipment: new Equipment(true, 240));
        var order = plan.Orders.Single();
        Assert.That(order.Target.Quantity, Is.EqualTo(requested));
        Assert.That(order.PlannedQuantity, Is.EqualTo(expected));
        Assert.That(order.Steps[^1].Output.Quantity, Is.EqualTo(expected));
    }

    [Test]
    public void ReportsInfeasibleCapacityWithoutSpeculativeShoppingList()
    {
        var plan = BruizineSolver().Calculate([A("Bruizine", 100)], equipment: new Equipment(true, 28));
        Assert.That(plan.Incomplete, Does.Contain("Bruizine"));
        Assert.That(plan.Stock, Is.Empty);
        Assert.That(plan.Orders.Single().Steps, Is.Empty);
    }

    [Test]
    public void ReservesCatalystsAndExpandedByproductsInVessel()
    {
        var solver = new NanoChemPlanSolver(
            [R("A", [I("Feed"), I("C", 2, catalyst: true)], [A("A", 2), A("By", 1)], quantized: true)],
            new HashSet<string> { "Feed", "C" });

        var plan = solver.Calculate([A("A", 4)], equipment: new Equipment(true, 6));
        var batch = plan.Orders.Single().Steps.Single().Batches!.Single();
        Assert.That(batch.Repeat, Is.EqualTo(2));
        Assert.That(batch.Peak, Is.EqualTo(5m));
        Assert.That(plan.Catalysts["C"], Is.EqualTo(4m));
        Assert.That(plan.Stock["C"], Is.EqualTo(4m));
        Assert.That(plan.Stock["Feed"], Is.EqualTo(2m));
    }

    [Test]
    public void ChoosesExactDispenserButtonsRatherThanBlindRounding()
    {
        foreach (var fromBuffer in new[] { false, true })
        {
            foreach (var quantity in new[] { 45, 9, 1025, 1137, 10000 })
            {
                var doses = NanoChemDoses.Split(quantity, fromBuffer);
                Assert.That(doses.Sum(dose => dose.Button * dose.Repeat), Is.EqualTo(quantity));
                Assert.That(NanoChemDoses.Actions(quantity, fromBuffer),
                    Is.EqualTo(doses.Sum(dose => dose.Repeat) + (fromBuffer ? 0 : doses.Length)));
            }
        }

        Assert.That(NanoChemDoses.Split(9, false), Is.EqualTo(new[] { (5, 1), (1, 4) }));
    }

    [TestCase(45, false, 4)]
    [TestCase(45, true, 2)]
    [TestCase(1025, false, 14)]
    [TestCase(1137, false, 18)]
    [TestCase(10000, true, 84)]
    public void ChargeTheExpectedNumberOfDoseButtonActions(int volume, bool fromBuffer, int actions)
    {
        Assert.That(NanoChemDoses.Actions(volume, fromBuffer), Is.EqualTo(actions));
        if (volume == 45 && !fromBuffer)
            Assert.That(NanoChemDoses.Split(volume, fromBuffer), Is.EqualTo(new[] { (15, 3) }));
    }

    [Test]
    public void ChemMasterKeepsExactOutputWhenLocalSavingsRequireAnExtraPrecursorBatch()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Mid")], [A("A")]),
            R("Mid", [I("Feed", 2)], [A("Mid")]),
        ], new HashSet<string>());
        var equipment = new Equipment(true, 66, ChemMaster: true, Settings: NanoChemSettings.Standard);

        // 35 fits in two buffer-button presses instead of four at 33, but needs a second precursor batch.
        var order = solver.Calculate([A("A", 33)], equipment: equipment).Orders.Single();

        Assert.That(order.PlannedQuantity, Is.EqualTo(33));
        Assert.That(order.Steps.SelectMany(step => step.Batches!).Sum(batch => batch.Repeat), Is.EqualTo(2));
        Assert.That(solver.EstimateActions(order, equipment), Is.EqualTo(10));
    }

    [TestCase(2, 96, 0)]
    [TestCase(12, 100, 1)]
    public void AcceptsBufferOnlyDeliveryWhenItMeetsToleranceAndSavesEnoughActions(int minimumSavings,
        int output, int steps)
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Feed")], [A("A"), A("C", 96)]),
            R("C", [I("Feed")], [A("C")]),
        ], new HashSet<string>());
        var equipment = new Equipment(true, 120, ChemMaster: true,
            Settings: NanoChemSettings.Standard with { MinimumSavings = (byte) minimumSavings });

        var plan = solver.Calculate([A("A"), A("C", 100)], equipment: equipment);
        var order = plan.Orders.Last();

        Assert.That(plan.Incomplete, Is.Empty);
        Assert.That(order.PlannedQuantity, Is.EqualTo(output));
        Assert.That(order.Steps, Has.Count.EqualTo(steps));
        Assert.That(order.DeliverySources![0], Is.EqualTo(new SupplySource(0, 96)));
    }

    [Test]
    public void MarksExternalOrderIncompleteWhenTheShoppingListLimitRejectsIt()
    {
        var solver = new NanoChemPlanSolver(
            [R("A", [I("Feed", 20)], [A("A")])], new HashSet<string>());
        var orders = Enumerable.Repeat(A("A", 10000), 5).Append(A("Feed")).ToArray();

        var plan = solver.Calculate(orders, equipment: new Equipment(true, null));

        Assert.That(plan.Stock["Feed"], Is.EqualTo(1000000));
        Assert.That(plan.Incomplete, Is.EquivalentTo(new[] { "Feed" }));
        Assert.That(plan.Orders.Last().PlannedQuantity, Is.Zero);
    }

    [Test]
    public void AlreadyMeasuredExternalTriggerAvoidsStagingAnOversizedMachineDose()
    {
        var solver = new NanoChemPlanSolver(
            [R("A", [I("Bulk", 3), I("Trigger")], [A("A", 4)])],
            new HashSet<string> { "Bulk" });
        var equipment = new Equipment(true, 960, Dispenser: true,
            Settings: NanoChemSettings.Standard with { Shortfall = 0, Surplus = 0 }, TriggerMaxPour: 120);

        var order = solver.Calculate([A("A", 400)], equipment: equipment).Orders.Single();
        var batch = order.Steps.Single().Batches!.Single();

        Assert.That(batch.Repeat, Is.EqualTo(1));
        Assert.That(batch.Inputs[0].Amount, Is.EqualTo(300));
        Assert.That(solver.SelectTrigger(batch, equipment), Is.EqualTo(new BatchTrigger("Trigger", TriggerKind.External)));
        Assert.That(solver.EstimateActions(order, equipment), Is.EqualTo(8));
    }

    [Test]
    public void DoesNotRoundExternalStockAsIfItWereInChemMaster()
    {
        var solver = new NanoChemPlanSolver(
            [R("A", [I("External")], [A("A")])], new HashSet<string>());

        var plan = solver.Calculate([A("A", 9)], equipment: new Equipment(true, null, ChemMaster: true,
            Settings: NanoChemSettings.Standard with { Shortfall = 0, Surplus = 1, ToleranceUnit = NanoChemToleranceUnit.Units }));

        Assert.That(plan.Orders.Single().PlannedQuantity, Is.EqualTo(9m));
        Assert.That(plan.Stock["External"], Is.EqualTo(9m));
    }

    [Test]
    public void CompatibleVesselCanDoseLargeInputsBeforeSmallFinalTrigger()
    {
        var solver = new NanoChemPlanSolver(
            [R("A", [I("Bulk", 3), I("Trigger")], [A("A", 4)])],
            new HashSet<string> { "Bulk", "Trigger" });

        var plan = solver.Calculate([A("A", 400)], equipment: new Equipment(true, 960, Dispenser: true,
            Settings: NanoChemSettings.Standard with { Shortfall = 0, Surplus = 0 }, TriggerMaxPour: 120));

        Assert.That(plan.Incomplete, Is.Empty);
        var batch = plan.Orders.Single().Steps.Single().Batches!.Single();
        Assert.That(batch.Repeat, Is.EqualTo(1));
        Assert.That(batch.Inputs.Single(input => input.Id == "Bulk").Amount, Is.EqualTo(300m));
        Assert.That(batch.Inputs.Single(input => input.Id == "Trigger").Amount, Is.EqualTo(100m));
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(10001)]
    public void InvalidQuantityIsReportedAsAnIncompleteOrder(int quantity)
    {
        var plan = BruizineSolver().Calculate([A("Bruizine", quantity)], equipment: new Equipment(true, 60));

        Assert.That(plan.Incomplete, Does.Contain("Bruizine"));
        Assert.That(plan.Orders.Single().Steps, Is.Empty);
        Assert.That(plan.Stock, Is.Empty);
    }

    [Test]
    public void OptimizesNineDoseToTenWithExactFinalYield()
    {
        var order = BruizineSolver().Calculate([A("Bruizine", 100)],
            equipment: new Equipment(true, 240, Dispenser: true, Settings: NanoChemSettings.Standard)).Orders.Single();
        Assert.That(order.PlannedQuantity, Is.EqualTo(100m));
        var precursor = order.Steps.First();
        Assert.That(precursor.Output.Quantity, Is.EqualTo(30m));
        Assert.That(precursor.Used, Is.EqualTo(25m));
        Assert.That(precursor.Inputs.Select(input => input.Amount), Is.All.EqualTo(10m));
    }

    [Test]
    public void KeepsSixWhenDroppingToFiveMissesTheAcceptedYield()
    {
        var solver = new NanoChemPlanSolver([R("A", [I("Feed")], [A("A", 20)], quantized: true)],
            new HashSet<string> { "Feed" });
        var plan = solver.Calculate([A("A", 120)],
            equipment: new Equipment(true, 120, Dispenser: true, Settings: NanoChemSettings.Standard));
        var order = plan.Orders.Single();
        Assert.That(order.PlannedQuantity, Is.EqualTo(120m));
        Assert.That(order.Steps.Single().Inputs.Single().Amount, Is.EqualTo(6m));
        Assert.That(NanoChemDoses.Split(6, false), Is.EqualTo(new[] { (5, 1), (1, 1) }));
    }

    [Test]
    public void FixedAllowanceAndPercentAllowanceAreDistinct()
    {
        var solver = new NanoChemPlanSolver([R("A", [I("Feed")], [A("A", 2)], quantized: true)],
            new HashSet<string> { "Feed" });
        var policy = NanoChemSettings.Standard with { Surplus = 10 };
        var machine = new Equipment(true, 120, Dispenser: true, Settings: policy);
        Assert.That(solver.Calculate([A("A", 90)], equipment: machine).Orders.Single().PlannedQuantity, Is.EqualTo(90));
        Assert.That(solver.Calculate([A("A", 90)], equipment: machine with
        {
            Settings = policy with { ToleranceUnit = NanoChemToleranceUnit.Units },
        }).Orders.Single().PlannedQuantity, Is.EqualTo(100));
    }

    [TestCase(false, 2)]
    [TestCase(true, 1)]
    public void PracticalPlansReuseIntermediateExcessOnlyWithBuffer(bool buffer, int raw)
    {
        var solver = new NanoChemPlanSolver(
        [
            R("M", [I("Raw")], [A("M", 3)], quantized: true),
            R("A", [I("M")], [A("A")]),
            R("B", [I("M")], [A("B")]),
        ], new HashSet<string> { "Raw" });
        var plan = solver.Calculate([A("A"), A("B")], equipment: new Equipment(true, 60,
            ChemMaster: buffer, Settings: NanoChemSettings.Standard));
        Assert.That(plan.Stock["Raw"], Is.EqualTo(raw));
    }

    [Test]
    public void DoesNotSilentlyExceedToleranceWhenNoAllowedYieldExists()
    {
        var policy = NanoChemSettings.Standard with { Shortfall = 0, Surplus = 0 };
        var machine = new Equipment(true, 120, Dispenser: true, Settings: policy);
        var plan = BruizineSolver().Calculate([A("Bruizine", 99)], equipment: machine);
        Assert.That(plan.Incomplete, Does.Contain("Bruizine"));
        Assert.That(plan.Stock, Is.Empty);
    }

    [Test]
    public void RespectsConfiguredYieldWithoutDispenser()
    {
        var solver = new NanoChemPlanSolver([R("A", [I("Feed")], [A("A", 20)], quantized: true)],
            new HashSet<string> { "Feed" });
        var policy = NanoChemSettings.Standard with
        {
            AtLeastRequested = true,
            ToleranceUnit = NanoChemToleranceUnit.Units,
            Surplus = 11,
        };
        var machine = new Equipment(true, 20, Settings: policy);
        var accepted = solver.Calculate([A("A", 89)], equipment: machine);
        Assert.That(accepted.Orders.Single().PlannedQuantity, Is.EqualTo(100m));
        Assert.That(accepted.Orders.Single().Steps.Single().Batches!.Single().Repeat, Is.EqualTo(5));

        var rejected = solver.Calculate([A("A", 89)], equipment: machine with { Settings = policy with { Surplus = 10 } });
        Assert.That(rejected.Incomplete, Does.Contain("A"));
    }

    [Test]
    public void PartialBufferUsesTheOriginalOrdersPercentage()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Raw")], [A("A"), A("C", 85)]),
            R("C", [I("Raw")], [A("C", 20)], quantized: true),
        ], new HashSet<string> { "Raw" });
        var equipment = new Equipment(true, 100, ChemMaster: true, Settings: NanoChemSettings.Standard);
        var plan = solver.Calculate([A("A"), A("C", 100)], equipment: equipment);
        var order = plan.Orders.Last();
        Assert.That(plan.Incomplete, Is.Empty);
        Assert.That(order.PlannedQuantity, Is.EqualTo(105m));
        Assert.That(order.DeliverySources, Is.EqualTo(new[] { new SupplySource(0, 85), new SupplySource(1, 20) }));
    }

    [Test]
    public void RetainsEveryBufferProviderAndExternalRemainder()
    {
        var solver = new NanoChemPlanSolver(
        [
            R("A", [I("Raw")], [A("A"), A("Feed", 4)]),
            R("B", [I("Raw")], [A("B"), A("Feed", 2)]),
            R("C", [I("Feed", 3)], [A("C")], quantized: true),
        ], new HashSet<string> { "Raw", "Feed" });
        var equipment = new Equipment(true, 6, Dispenser: true, ChemMaster: true,
            Settings: NanoChemSettings.Standard with { AtLeastRequested = true, Surplus = 0 });
        var plan = solver.Calculate([A("A"), A("B"), A("C", 3)], equipment: equipment);
        var order = plan.Orders.Last();
        var step = order.Steps.Single();
        Assert.That(step.InputSources!["Feed"], Is.EqualTo(new[]
        {
            new SupplySource(0, 4), new SupplySource(1, 2), new SupplySource(null, 3),
        }));
        Assert.That(step.Batches!.SelectMany(batch => batch.InputSources!["Feed"]), Does.Contain(new SupplySource(1, 2)));
        Assert.That(plan.Stock["Feed"], Is.EqualTo(3m));
        var expectedActions = step.Batches!.Sum(batch =>
        {
            var buffered = batch.InputSources!["Feed"].Where(source => source.StepIndex.HasValue).Sum(source => source.Quantity);
            var external = batch.Inputs.Single().Amount - buffered;
            var bufferActions = buffered > 0 ? NanoChemDoses.Actions(buffered, true) + 1 : 0;
            var dispenserActions = external > 0 ? NanoChemDoses.Actions(external, false) : 0;
            return (long) batch.Repeat * (1 + bufferActions + dispenserActions);
        });
        Assert.That(solver.EstimateActions(order, equipment), Is.EqualTo(expectedActions));
    }

    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    [TestCase(960)]
    public void FiveHundredUnitsNeverExceedVesselSize(int capacity)
    {
        var equipment = new Equipment(true, capacity, Dispenser: true, ChemMaster: true,
            Settings: NanoChemSettings.Standard, MaxPour: 120);
        var plan = BruizineSolver().Calculate([A("Bruizine", 500)], equipment: equipment);
        Assert.That(plan.Incomplete, Is.Empty);
        var order = plan.Orders.Single();
        Assert.That(order.PlannedQuantity, Is.InRange(475m, 550m));
        Assert.That(order.Steps.SelectMany(step => step.Batches!).All(batch => batch.Peak <= capacity), Is.True);
    }

    [Test]
    public async Task SettingsPresetAcceptsOnlyTheBoundedSchema()
    {
        var settings = NanoChemSettings.Standard with
        {
            ToleranceUnit = NanoChemToleranceUnit.Units,
            Surplus = 55,
            SecondVessel = true,
        };
        using var valid = new MemoryStream();
        await NanoChemPresetFile.WriteAsync(valid, settings, CancellationToken.None);
        var raw = Encoding.UTF8.GetString(valid.ToArray());
        valid.Position = 0;
        Assert.That(await NanoChemPresetFile.ReadAsync(valid, CancellationToken.None), Is.EqualTo(settings));

        foreach (var invalid in new[]
        {
            raw.Replace("\"unit\": 1", "\"unit\": 99"),
            raw.Replace("\"version\": 1", "\"version\": 1, \"version\": 1"),
            raw.Replace("\"unit\": 1", "\"path\": \"../settings.json\""),
            raw.Replace("\"surplus\": 55", "\"surplus\": 255"),
            raw.Replace("\"secondVessel\": true", "\"secondVessel\": 1"),
            raw + new string(' ', NanoChemPresetFile.MaximumBytes),
            "{\"version\": 1,",
            "[1, 2, 3]",
        })
        {
            using var file = new MemoryStream(Encoding.UTF8.GetBytes(invalid));
            Assert.That(await NanoChemPresetFile.ReadAsync(file, CancellationToken.None), Is.Null);
        }
    }

    private static NanoChemPlanSolver BruizineSolver() => new(
    [
        R("Inaprovaline", [I("Oxygen"), I("Carbon"), I("Sugar")], [A("Inaprovaline", 3)]),
        R("Bicaridine", [I("Inaprovaline"), I("Carbon")], [A("Bicaridine", 2)]),
        R("Bruizine", [I("Bicaridine"), I("Lithium", 0.9m), I("Sugar")], [A("Bruizine", 2)]),
    ], new HashSet<string> { "Oxygen", "Carbon", "Sugar", "Lithium" });

    private static Amount A(string id, decimal amount = 1) => new(id, amount);

    private static Ingredient I(string id, decimal amount = 1, bool catalyst = false) => new(id, amount, catalyst);

    private static Recipe R(string id, Ingredient[] inputs, Amount[] products, bool quantized = false) =>
        new(id, inputs, products, 0, 1000, [], quantized, false);
}
