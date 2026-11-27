// Arcane-Start
using System.Linq;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Shared.Actions;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class DentalImplantPortTest : GameTest
{
    [Test]
    public async Task ImplantTransfersPillAndFollowsReattachedHead()
    {
        var map = await Pair.CreateTestMap();
        EntityUid surgeon = default, patient = default, head = default, pill = default;
        await Server.WaitAssertion(() =>
        {
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            head = Server.System<BodySystem>().GetOrgan(patient, "Head")!.Value;
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BleedersClampedComponent>(head);
            SEntMan.EnsureComponent<BonesDrilledComponent>(head);

            var hands = Server.System<SharedHandsSystem>();
            var pen = SSpawnAtPosition("Pen", map.GridCoords);
            Assert.That(hands.TryPickup(surgeon, pen, checkActionBlocker: false), Is.True);
            var surgery = Server.System<SurgerySystem>();
            Assert.That(surgery.TryDoSurgeryStep(patient, head, surgeon, "SurgeryDentalImplant", "SurgeryStepInsertDentalPill", out _), Is.False);
            Assert.That(hands.TryDrop(surgeon, pen), Is.True);
            pill = SSpawnAtPosition("PillDexalin", map.GridCoords);
            Assert.That(hands.TryPickup(surgeon, pill, checkActionBlocker: false), Is.True);
            Assert.That(surgery.TryDoSurgeryStep(patient, head, surgeon, "SurgeryDentalImplant", "SurgeryStepInsertDentalPill", out var reason), Is.True, reason.ToString());
        });
        await Pair.RunTicksSync(100);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<DentalImplantComponent>(pill), Is.False));
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(pill, out var container), Is.True);
            Assert.That(container!.Owner, Is.EqualTo(head));
            Assert.That(container.ID, Is.EqualTo(DentalImplantSystem.ContainerId));
            var implant = SComp<DentalImplantComponent>(pill);
            Assert.That(implant.Action, Is.Not.Null);
            var actions = Server.System<SharedActionsSystem>();
            var action = implant.Action!.Value;
            Assert.That(actions.GetActions(patient).Any(a => a.Owner == action), Is.True);

            var body = Server.System<BodySystem>();
            Assert.That(body.RemoveOrgan(patient, head), Is.True);
            Assert.That(actions.GetActions(patient).Any(a => a.Owner == action), Is.False);
            Assert.That(body.InsertOrgan(patient, head), Is.True);
            Assert.That(actions.GetActions(patient).Any(a => a.Owner == action), Is.True);

            Assert.That(actions.PerformAction(patient, actions.GetAction(action)!.Value, predicted: false), Is.True);
            Assert.That(body.TryGetOrgansWithComponent<StomachComponent>(patient, out var stomachs), Is.True);
            var stomach = stomachs.Single();
            Assert.That(Server.System<SharedSolutionContainerSystem>().TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out _, out var solution), Is.True);
            Assert.That(solution!.GetTotalPrototypeQuantity("Dexalin"), Is.EqualTo(FixedPoint2.New(20)));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(pill), Is.True));
    }
}
// Arcane-End
