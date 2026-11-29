// Arcane-Start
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
            Server.System<TraumaSystem>().TryCreateOrganDamageModifier(brain, FixedPoint2.New(2), other, "test");
            var tool = SSpawnAtPosition("Hemostat", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, tool, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon, "SurgeryTreatBrain", "SurgeryStepTreatBrain", out _), Is.False);
            Assert.That(SComp<InternalChildOrganComponent>(brain).OrganIntegrity, Is.EqualTo(FixedPoint2.New(198)));
        });
    }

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
        await Pair.RunTicksSync(660);
        await Server.WaitAssertion(() =>
        {
            var integrity = SComp<InternalChildOrganComponent>(brain);
            Assert.That(integrity.OrganIntegrity, Is.EqualTo(integrity.IntegrityCap));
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
            var step = Server.System<SurgerySystem>().GetSingleton("SurgeryStepTreatBrain")!.Value;
            var botched = new SurgeryStepBotchedEvent(surgeon, patient, head);
            SEntMan.EventBus.RaiseLocalEvent(step, ref botched);
            Assert.That(integrity.OrganIntegrity, Is.EqualTo(integrity.IntegrityCap * 0.7f));
            Assert.That(SEntMan.HasComponent<NarcolepsyComponent>(patient), Is.True);
        });
    }

    [Test]
    public async Task FloorAndSelfSurgeryApplyTheExpectedTimingAndRisk()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var head = Server.System<BodySystem>().GetOrgan(patient, "Head")!.Value;
            var step = Server.System<SurgerySystem>().GetSingleton("SurgeryStepTreatBrain")!.Value;
            var normal = new SurgeryStepTimingEvent(surgeon, patient, head, 10f, 10f);
            SEntMan.EventBus.RaiseLocalEvent(step, ref normal);
            Assert.That(normal.Duration, Is.EqualTo(20f).Within(0.001f));
            Assert.That(normal.FailureChance, Is.EqualTo(0f));

            var self = new SurgeryStepTimingEvent(patient, patient, head, 10f, 15f);
            SEntMan.EventBus.RaiseLocalEvent(step, ref self);
            Assert.That(self.Duration, Is.EqualTo(25f).Within(0.001f));
            Assert.That(self.FailureChance, Is.EqualTo(0.5f).Within(0.001f));
        });
    }


    [Test]
    public async Task OperatingSurfacesKeepTheirIntendedSpeed()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var conditions = Server.System<SurgeryConditionsSystem>();
            var buckles = Server.System<SharedBuckleSystem>();
            foreach (var (prototype, expected) in new[]
            {
                ("Bed", 0.67f),
                ("RollerBed", 0.67f),
                ("StasisBed", 0.87f),
                ("OperatingTable", 1f),
                ("StasisOperatingTable", 1f),
            })
            {
                var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
                var surface = SSpawnAtPosition(prototype, map.GridCoords);
                Assert.That(buckles.TryBuckle(patient, null, surface), Is.True, prototype);
                Assert.That(conditions.GetSpeedModifier(surgeon, patient), Is.EqualTo(expected).Within(0.001f), prototype);
                if (prototype.EndsWith("OperatingTable"))
                    Assert.That(SComp<OperatingTableComponent>(surface).SpeedModifier, Is.EqualTo(1f), prototype);
            }
        });
    }

}
// Arcane-End
