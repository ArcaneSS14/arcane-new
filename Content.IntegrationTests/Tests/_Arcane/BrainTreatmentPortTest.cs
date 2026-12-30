using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Traumas;
using Content.Shared.Body;
using Content.Shared.Buckle;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Traits.Assorted;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class BrainTreatmentPortTest : GameTest
{
    [Test]
    public async Task SurgeryCannotPairAHeadWithAnUnrelatedPatient()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var other = SSpawnAtPosition("MobHuman", map.GridCoords);
            var bodies = Server.System<BodySystem>();
            var head = bodies.GetOrgan(other, "Head")!.Value;
            var brain = bodies.GetOrgan(other, "Brain")!.Value;
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BleedersClampedComponent>(head);
            SEntMan.EnsureComponent<BonesSawedComponent>(head);
            Assert.That(Server.System<TraumaSystem>().TryCreateOrganDamageModifier(brain, FixedPoint2.New(2), other, "test"), Is.True);
            var organ = SComp<InternalChildOrganComponent>(brain);
            var before = organ.OrganIntegrity;
            Assert.That(before, Is.LessThan(organ.IntegrityCap));
            var tool = SSpawnAtPosition("Hemostat", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, tool, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon, "SurgeryTreatBrain", "SurgeryStepTreatBrain", out _), Is.False);
            Assert.That(SComp<InternalChildOrganComponent>(brain).OrganIntegrity, Is.EqualTo(before));
        });
    }

    [Test]
    public async Task BotchedBrainTreatmentDamagesBrainAndAddsNarcolepsy()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var bodies = Server.System<BodySystem>();
            var head = bodies.GetOrgan(patient, "Head")!.Value;
            var brain = bodies.GetOrgan(patient, "Brain")!.Value;
            var integrity = SComp<InternalChildOrganComponent>(brain);
            var before = integrity.OrganIntegrity;
            var step = Server.System<SurgerySystem>().GetSingleton("SurgeryStepTreatBrain")!.Value;
            var botched = new SurgeryStepBotchedEvent(surgeon, patient, head);
            SEntMan.EventBus.RaiseLocalEvent(step, ref botched);
            Assert.That(integrity.OrganIntegrity, Is.LessThan(before));
            Assert.That(SEntMan.HasComponent<NarcolepsyComponent>(patient), Is.True);
        });
    }

}
