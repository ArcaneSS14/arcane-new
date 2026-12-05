using System.Globalization;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Console;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class AddReagentCultureTest : GameTest
{
    [TestCase("en-US", "0.5", 0.5)]
    [TestCase("en-US", "0,5", 0.5)]
    [TestCase("ru-RU", "0.5", 0.5)]
    [TestCase("ru-RU", "0,5", 0.5)]
    [TestCase("ru-RU", "1e2", 100)]
    [TestCase("en-US", "1,5e1", 15)]
    [TestCase("ru-RU", "1e1000", 0)]
    public async Task ParsesQuantity(string culture, string quantity, double expected)
    {
        await Server.WaitAssertion(() =>
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var beaker = SSpawn("LargeBeaker");
                var solutions = SEntMan.System<SharedSolutionContainerSystem>();
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var solution), Is.True);

                var console = Server.ResolveDependency<IConsoleHost>();
                console.ExecuteCommand($"addreagent {SEntMan.GetNetEntity(beaker)} beaker Water {quantity}");

                Assert.That(solution!.Value.Comp.Solution.GetTotalPrototypeQuantity("Water"),
                    Is.EqualTo(FixedPoint2.New(expected)));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        });
    }
}
