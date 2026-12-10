// Arcane-Start
using System.Linq;
using Content.Goobstation.Shared.EntityEffects.Effects;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Metabolism;

namespace Content.IntegrationTests.Tests._Trauma;

public sealed partial class BodyTest
{
    private static readonly ProtoId<ReagentPrototype> RawMeatProtein = "UncookedAnimalProteins";

    [TestCase("MobVulpkanin", false)]
    [TestCase("MobHuman", true)]
    public async Task RawMeatParasiteConditionUsesTheSpeciesMetabolism(string prototype, bool canInfect)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(prototype, map.GridCoords);
            try
            {
                var stomach = _body.GetOrgans<MetabolizerComponent>(mob)
                    .Single(organ => organ.Comp.Stages.Contains("Digestion"));
                if (prototype == "MobVulpkanin")
                    Assert.That(stomach.Comp.MetabolizerTypes, Does.Contain(new ProtoId<MetabolizerTypePrototype>("Animal")),
                        "Parasite immunity must retain the existing animal metabolism.");
                var solutions = SEntMan.System<SharedSolutionContainerSystem>();
                Assert.That(solutions.TryGetSolution(stomach.Owner, "stomach", out var solution, out _), Is.True);
                Assert.That(solutions.TryAddSolution(solution!.Value,
                    new Solution(RawMeatProtein, FixedPoint2.New(5))), Is.True);
                var infection = SProtoMan.Index(RawMeatProtein).Metabolisms!.Metabolisms["Digestion"]
                    .Effects.OfType<InfectDisease>().Single();
                Assert.That(SEntMan.System<MetabolizerSystem>()
                    .CanMetabolizeEffect(mob, stomach.Owner, solution.Value, infection.Conditions!), Is.EqualTo(canInfect));
            }
            finally
            {
                SDel(mob);
            }
        });
    }
}
// Arcane-End
