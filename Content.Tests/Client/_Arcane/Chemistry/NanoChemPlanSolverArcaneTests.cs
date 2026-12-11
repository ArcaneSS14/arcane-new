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
