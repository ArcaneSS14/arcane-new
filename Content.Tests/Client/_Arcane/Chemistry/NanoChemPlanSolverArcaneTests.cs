using System.Collections.Generic;
using System.Linq;
using Content.Client._Arcane.Chemistry;
using NUnit.Framework;
using static Content.Client._Arcane.Chemistry.NanoChemPlanSolver;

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

    private static Amount A(string id, decimal amount = 1) => new(id, amount);

    private static Ingredient I(string id, decimal amount = 1, bool catalyst = false) => new(id, amount, catalyst);

    private static Recipe R(string id, Ingredient[] inputs, Amount[] products, bool quantized = false) =>
        new(id, inputs, products, 0, 1000, [], quantized, false);
}
