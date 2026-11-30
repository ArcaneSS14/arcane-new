// Arcane-Start
#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;

namespace Content.IntegrationTests.Tests._Arcane.Chemistry;

public sealed class MicrodoseMedicineTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestArcaneMicrodoseMetabolism
  components:
  - type: Damageable
  - type: Injurable
    damageContainer: Biological
  - type: Solution
    id: bloodstream
    solution:
      maxVol: 200
  - type: Metabolizer
    solutionOnBody: false
    solutions:
      Bloodstream:
        solutionName: bloodstream
        solutionOnBody: false
    stages: [Bloodstream]
""";

    [TestCase("Syriniver", 3, "Poison", 36, "Musiver", 6, 15)]
    [TestCase("Ebifin", 3, "Heat", 30, "Tehifin", 3, 0)]
    [TestCase("Ebifin", 6, "Heat", 30, "Tehifin", 3, 30)]
    [TestCase("Tehifin", 1, "Heat", 4, "Tehifin", 0.5f, 0.033f, 0.5f)]
    [TestCase("Tehifin", 10, "Heat", 4, "Tehifin", 9.5f, 5.033f, 9.5f)]
    public async Task BloodstreamStagePreservesDoseHealingMetabolitesAndOverdose(
        string reagent, int dose, string damageType, int healing, string product, float productAmount, float blunt,
        float remaining = 0f)
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition("TestArcaneMicrodoseMetabolism", map.GridCoords);
            Server.System<DamageableSystem>().SetDamage(patient,
                new DamageSpecifier { DamageDict = { [damageType] = 100 } });
            var solutions = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(patient, "bloodstream", out var solution), Is.True);
            Assert.That(solutions.TryAddReagent(solution!.Value, reagent, FixedPoint2.New(dose)), Is.True);
        });
        await Pair.RunTicksSync((int) Math.Ceiling(1.1 / SGameTiming.TickPeriod.TotalSeconds));
        await Server.WaitAssertion(() =>
        {
            var damage = Server.System<DamageableSystem>().GetAllDamage(patient);
            Assert.That(damage.DamageDict[damageType], Is.EqualTo(FixedPoint2.New(100 - healing)));
            Assert.That(damage.DamageDict.GetValueOrDefault("Blunt"), Is.EqualTo(FixedPoint2.New(blunt)));
            var solutions = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(patient, "bloodstream", out _, out var solution), Is.True);
            Assert.That(solution!.GetReagentQuantity(new ReagentId(reagent, null)), Is.EqualTo(FixedPoint2.New(remaining)));
            Assert.That(solution.GetReagentQuantity(new ReagentId(product, null)), Is.EqualTo(FixedPoint2.New(productAmount)));
        });
    }
}
// Arcane-End
