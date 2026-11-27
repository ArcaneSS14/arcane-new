// Arcane-Start: verify painkillers actually affect surgery through metabolism
using Content.Arcane.Shared.Surgery;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.StatusEffectNew;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SurgeryAnalgesiaPortTest : GameTest
{
    [Test]
    public async Task StrongPainkillersTemporarilyImproveSurgeryConditions()
    {
        var map = await Pair.CreateTestMap();
        var patients = new List<(EntityUid Patient, string Reagent)>();
        EntityUid surgeon = default;
        await Server.WaitAssertion(() =>
        {
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var solutions = Server.System<SharedSolutionContainerSystem>();
            foreach (var reagent in new[] { "Morphine", "Tramadol", "Oxycodone" })
            {
                var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
                var blood = SComp<BloodstreamComponent>(patient);
                Assert.That(solutions.ResolveSolution(patient, blood.BloodSolutionName, ref blood.BloodSolution, out _), Is.True);
                Assert.That(solutions.TryAddReagent(blood.BloodSolution!.Value, reagent, 5), Is.True);
                patients.Add((patient, reagent));
            }
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            var status = Server.System<StatusEffectsSystem>();
            var conditions = Server.System<SurgeryConditionsSystem>();
            var solutions = Server.System<SharedSolutionContainerSystem>();
            foreach (var (patient, reagent) in patients)
            {
                Assert.That(status.HasEffectComp<AnalgesiaStatusEffectComponent>(patient), Is.True, reagent);
                Assert.That(conditions.GetSpeedModifier(surgeon, patient), Is.EqualTo(0.625f).Within(0.001f), reagent);
                solutions.RemoveReagent(SComp<BloodstreamComponent>(patient).BloodSolution!.Value, reagent, 5);
            }
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            var status = Server.System<StatusEffectsSystem>();
            foreach (var (patient, reagent) in patients)
                Assert.That(status.HasEffectComp<AnalgesiaStatusEffectComponent>(patient), Is.False, reagent);
        });
    }
}
// Arcane-End
