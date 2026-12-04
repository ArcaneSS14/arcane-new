#nullable enable annotations // Arcane
using System.Linq;
using Content.Arcane.Client.Surgery;
using Content.Arcane.Shared.Surgery;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Targeting;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Targeting;
using Content.Shared.Body;
using Content.Shared.Standing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class SurgeryToolPopupTest : InteractionTest
{
    private static readonly ProtoId<OrganCategoryPrototype> LeftArm = "ArmLeft";
    private static readonly EntProtoId DisconnectLimb = "SurgeryStepDisconnectLimb";

    [Test]
    public async Task OrdinaryToolClickOpensReplacesAndClosesConfirmationPopup()
    {
        var patient = ToServer(await SpawnTarget("MobIPC"));
        var held = ToServer(await PlaceInHands("Crowbar"));
        EntityUid part = default;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            part = body.GetOrgan(patient, LeftArm)!.Value;
            Assert.That(SEntMan.System<StandingStateSystem>().Down(patient, force: true), Is.True);
            SEntMan.EnsureComponent<TargetingComponent>(SPlayer);
            SEntMan.System<SharedTargetingSystem>().SetTarget(SPlayer, TargetBodyPart.LeftArm);

            // Set the prior shell and limb steps so the next ordinary tool click needs confirmation.
            SEntMan.EnsureComponent<IncisionOpenComponent>(part);
            SEntMan.EnsureComponent<SkinRetractedComponent>(part);
            SEntMan.EnsureComponent<BleedersClampedComponent>(part);
            SEntMan.EnsureComponent<BonesSawedComponent>(part);
            SEntMan.EnsureComponent<InternalBleedersClampedComponent>(part);
            SEntMan.EnsureComponent<BodyPartSawedComponent>(part);

            var options = SEntMan.System<SharedSurgeryToolSystem>().GetToolOptions(patient, part, SPlayer, held);
            Assert.That(options.Any(option => option.Step == DisconnectLimb), Is.True);
        });

        await Interact(awaitDoAfters: false);
        await RunTicks(8);

        SurgeryToolOptionsPopup? first = null;
        await Client.WaitAssertion(() =>
        {
            var modal = Client.ResolveDependency<IUserInterfaceManager>().GetRootForMouse().ModalRoot;
            first = modal.Children.OfType<SurgeryToolOptionsPopup>().Single();
            Assert.That(first.Visible, Is.True);
            Assert.That(first.Parent, Is.SameAs(modal));
            Assert.That(first.FindControl<BoxContainer>("Options").Children.OfType<Button>(), Is.Not.Empty);
        });

        // A subsequent server request for the same tool action can replace the still-open popup.
        await Interact(awaitDoAfters: false);
        await RunTicks(8);

        await Client.WaitAssertion(() =>
        {
            var modal = Client.ResolveDependency<IUserInterfaceManager>().GetRootForMouse().ModalRoot;
            var replacement = modal.Children.OfType<SurgeryToolOptionsPopup>().Single();
            Assert.That(replacement, Is.Not.SameAs(first));
            Assert.That(first!.Visible, Is.False);
            Assert.That(first.Parent, Is.Null);
            Assert.That(replacement.Visible, Is.True);

            replacement.Close();
            Assert.That(replacement.Visible, Is.False);
            Assert.That(replacement.Parent, Is.Null);
            Assert.That(modal.Children.OfType<SurgeryToolOptionsPopup>(), Is.Empty);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<BodySystem>().GetOrgan(patient, LeftArm), Is.EqualTo(part));
            Assert.That(ActiveDoAfters, Is.Empty);
        });
    }
}
