// Arcane-Start
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Traumas;
using Content.Shared.Body;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class BrainTreatmentPortTest : GameTest
{
    [Test]
    public async Task DamagedBrainCanBeRepairedBySurgery()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default, brain = default;
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var bodies = Server.System<BodySystem>();
            var head = bodies.GetOrgan(patient, "Head")!.Value;
            brain = bodies.GetOrgan(patient, "Brain")!.Value;
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BleedersClampedComponent>(head);
            SEntMan.EnsureComponent<BonesSawedComponent>(head);
            var tool = SSpawnAtPosition("Hemostat", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, tool, checkActionBlocker: false), Is.True);
            var surgery = Server.System<SurgerySystem>();
            Assert.That(surgery.TryDoSurgeryStep(patient, head, surgeon, "SurgeryTreatBrain", "SurgeryStepTreatBrain", out _), Is.False);
            var integrity = SComp<InternalChildOrganComponent>(brain);
            Assert.That(Server.System<TraumaSystem>().TryCreateOrganDamageModifier(brain, FixedPoint2.New(2), patient, "test"), Is.True);
            Assert.That(integrity.OrganIntegrity, Is.EqualTo(integrity.IntegrityCap - FixedPoint2.New(2)));
            Assert.That(surgery.TryDoSurgeryStep(patient, head, surgeon, "SurgeryTreatBrain", "SurgeryStepTreatBrain", out var reason), Is.True, reason.ToString());
        });
        await Pair.RunTicksSync(340);
        await Server.WaitAssertion(() =>
        {
            var integrity = SComp<InternalChildOrganComponent>(brain);
            Assert.That(integrity.OrganIntegrity, Is.EqualTo(integrity.IntegrityCap));
        });
    }
}
// Arcane-End
