using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery;
using Content.Shared.Body;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed partial class SurgeryCavityPortTest
{
    [Test]
    public async Task TechleadDeletingSelectedPartClearsToolAndChartPlansAndAllowsAnotherPlan()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var body = Server.System<BodySystem>();
            var part = body.GetOrgan(patient, "ArmRight")!.Value;
            var tools = Server.System<SharedSurgeryToolSystem>();
            var ui = Server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(patient, SurgeryUIKey.Key, surgeon), Is.True);
            var message = new ArcaneSurgeryPlanBuiMsg(SEntMan.GetNetEntity(part), null)
            {
                Actor = surgeon,
                UiKey = SurgeryUIKey.Key,
            };
            SEntMan.EventBus.RaiseLocalEvent(patient, message);
            Assert.That(SComp<ArcaneSurgeryPlanComponent>(surgeon).Part, Is.EqualTo(part));
            tools.SetPlan(surgeon, part, "SurgeryInsertItem");
            SEntMan.DeleteEntity(part);
            Assert.That(SComp<SurgeryPlanComponent>(surgeon).Part, Is.Null);
            Assert.That(SHasComp<ArcaneSurgeryPlanComponent>(surgeon), Is.False);

            var replacement = body.GetOrgan(patient, "ArmLeft")!.Value;
            tools.SetPlan(surgeon, replacement, "SurgeryInsertItem");
            Assert.That(SComp<SurgeryPlanComponent>(surgeon).Part, Is.EqualTo(replacement));
            SEntMan.DeleteEntity(patient);
            Assert.That(SComp<SurgeryPlanComponent>(surgeon).Part, Is.Null);
        });
    }
}
