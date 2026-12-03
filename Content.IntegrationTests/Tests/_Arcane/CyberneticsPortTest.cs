using Content.Arcane.Shared.Augments;
using Content.Goobstation.Common.BlockTeleport;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Augments;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Shared.Body;
using Content.Shared.Implants;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Arcane.Shared.Implants;
using Content.Client.Popups;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Standing;
using System.Linq;
// Arcane-End

namespace Content.IntegrationTests.Tests._Arcane;

// Arcane-Start
public sealed class CyberneticsPortTest : InteractionTest
{
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId Grounding = "BluespaceGroundingImplant";
    private static readonly ProtoId<OrganCategoryPrototype> Head = "Head";

    [Test]
    public async Task CnsRebooterKeepsItsFirstDeadlineWhenStunIsExtended()
    {
        EntityUid patient = default;
        EntityUid implant = default;
        TimeSpan deadline = default;
        var duration = TimeSpan.FromSeconds(4);

        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetCoordinates(PlayerCoords);
            patient = SEntMan.SpawnAttachedTo(Human, coordinates);
            implant = SEntMan.SpawnAttachedTo(new EntProtoId("CnsRebooterAugment"), coordinates);
            var head = SEntMan.System<BodySystem>().GetOrgan(patient, Head)!.Value;
            var parts = SEntMan.System<BodyPartSystem>();
            Assert.That(parts.TryAddSlot(head, new ProtoId<OrganCategoryPrototype>("ArcaneCnsRebooter")), Is.True);
            Assert.That(parts.InsertOrgan(head, implant), Is.True);
        });

        await RunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedStunSystem>().TryAddStunDuration(patient, duration), Is.True);
            var component = SEntMan.GetComponent<CnsRebooterComponent>(implant);
            Assert.That(component.RebootAt, Is.Not.Null);
            deadline = component.RebootAt!.Value;
            SEntMan.System<SharedStaminaSystem>().TakeStaminaDamage(patient, 40, visual: false);
            Assert.That(SEntMan.GetComponent<StaminaComponent>(patient).StaminaDamage, Is.GreaterThan(0));
        });

        for (var extension = 0; extension < 2; extension++)
        {
            await RunTicks(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(STiming.CurTime, Is.LessThan(deadline));
                Assert.That(SEntMan.System<SharedStunSystem>().TryAddStunDuration(patient, duration), Is.True);
                Assert.That(SEntMan.GetComponent<CnsRebooterComponent>(implant).RebootAt, Is.EqualTo(deadline));
            });
        }

        await RunSeconds((float)(deadline - STiming.CurTime).TotalSeconds);
        await RunTicks(1);

        TimeSpan? cooldown = null;
        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<CnsRebooterComponent>(implant);
            Assert.That(component.RebootAt, Is.Null);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(patient), Is.False);
            Assert.That(SEntMan.GetComponent<StaminaComponent>(patient).StaminaDamage, Is.Zero);
            Assert.That(component.ProtectedUntil, Is.Not.Null);
            Assert.That(STiming.CurTime, Is.LessThan(component.ProtectedUntil!.Value));
            Assert.That(SEntMan.System<SharedStunSystem>().TryAddStunDuration(patient, duration), Is.False,
                "A second stun must not land during the rebooter's protection window.");
            Assert.That(SEntMan.HasComponent<StunnedComponent>(patient), Is.False);
            Assert.That(component.CooldownUntil, Is.Not.Null);
            Assert.That(component.CooldownUntil!.Value, Is.InRange(deadline + component.Cooldown,
                deadline + STiming.TickPeriod + component.Cooldown));
            cooldown = component.CooldownUntil;
        });

        await RunTicks(12);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CnsRebooterComponent>(implant).CooldownUntil, Is.EqualTo(cooldown)));
    }

    [TestCase("BreathingTubeAugment", "ArcaneBreathingTube", "SurgeryOpenBreathingTubeCavity", "SurgeryInsertBreathingTube", "SurgeryRemoveBreathingTube")]
    [TestCase("AntiDropAugment", "ArcaneAntiDrop", "SurgeryOpenAntiDropCavity", "SurgeryInsertAntiDrop", "SurgeryRemoveAntiDrop")]
    [TestCase("CnsRebooterAugment", "ArcaneCnsRebooter", "SurgeryOpenCnsRebooterCavity", "SurgeryInsertCnsRebooter", "SurgeryRemoveCnsRebooter")]
    public async Task SurgicalPrototypesMatchTheInstalledOrgan(
        string augmentId, string categoryId, string cavityId, string insertionId, string removalId)
    {
        await Server.WaitAssertion(() =>
        {
            var area = SEntMan.GetCoordinates(PlayerCoords);
            var body = SEntMan.SpawnAttachedTo(Human, area);
            var anatomy = SEntMan.System<BodyPartSystem>();
            var bodies = SEntMan.System<BodySystem>();
            var head = bodies.GetOrgan(body, Head);
            Assert.That(head, Is.Not.Null);

            ProtoId<OrganCategoryPrototype> category = categoryId;
            var cavity = SEntMan.SpawnAttachedTo(new EntProtoId(cavityId), area);
            var insertion = SEntMan.SpawnAttachedTo(new EntProtoId(insertionId), area);
            var removal = SEntMan.SpawnAttachedTo(new EntProtoId(removalId), area);
            Assert.That(SEntMan.GetComponent<SurgeryOrganSlotConditionComponent>(cavity).OrganSlot, Is.EqualTo(category));
            Assert.That(SEntMan.GetComponent<SurgeryOrganSlotConditionComponent>(insertion).OrganSlot, Is.EqualTo(category));
            Assert.That(SEntMan.GetComponent<SurgeryOrganConditionComponent>(insertion).Organ, Is.EqualTo(category));
            Assert.That(SEntMan.GetComponent<SurgeryOrganConditionComponent>(removal).Organ, Is.EqualTo(category));

            var implant = SEntMan.SpawnAttachedTo(new EntProtoId(augmentId), area);
            Assert.That(anatomy.TryAddSlot(head!.Value, category), Is.True);
            Assert.That(anatomy.InsertOrgan(head.Value, implant), Is.True);
            Assert.That(bodies.GetBody(implant), Is.EqualTo(body));
            Assert.That(SEntMan.HasComponent<EnabledOrganComponent>(implant), Is.True);
            Assert.That(anatomy.RemoveOrgan(head.Value, implant), Is.True);
            Assert.That(bodies.GetBody(implant), Is.Null);
            Assert.That(SEntMan.HasComponent<EnabledOrganComponent>(implant), Is.False);
        });
    }

    [TestCase("MobHuman", "BreathingTubeAugment", "ArcaneBreathingTube", "SurgeryOpenBreathingTubeCavity", "SurgeryInsertBreathingTube", "SurgeryRemoveBreathingTube")]
    [TestCase("MobSynth", "BreathingTubeAugment", "ArcaneBreathingTube", "SurgeryOpenBreathingTubeCavity", "SurgeryInsertBreathingTube", "SurgeryRemoveBreathingTube")]
    [TestCase("MobHuman", "AntiDropAugment", "ArcaneAntiDrop", "SurgeryOpenAntiDropCavity", "SurgeryInsertAntiDrop", "SurgeryRemoveAntiDrop")]
    [TestCase("MobIPC", "AntiDropAugment", "ArcaneAntiDrop", "SurgeryOpenAntiDropCavity", "SurgeryInsertAntiDrop", "SurgeryRemoveAntiDrop")]
    [TestCase("MobHuman", "CnsRebooterAugment", "ArcaneCnsRebooter", "SurgeryOpenCnsRebooterCavity", "SurgeryInsertCnsRebooter", "SurgeryRemoveCnsRebooter")]
    [TestCase("MobIPC", "CnsRebooterAugment", "ArcaneCnsRebooter", "SurgeryOpenCnsRebooterCavity", "SurgeryInsertCnsRebooter", "SurgeryRemoveCnsRebooter")]
    public async Task HeadImplantSurgeryConditionsFollowThePatientAndSlotState(
        string patientId, string augmentId, string categoryId, string cavityId, string insertionId, string removalId)
    {
        await Server.WaitAssertion(() =>
        {
            var area = SEntMan.GetCoordinates(PlayerCoords);
            var patient = SEntMan.SpawnAttachedTo(new EntProtoId(patientId), area);
            var anatomy = SEntMan.System<BodyPartSystem>();
            var head = SEntMan.System<BodySystem>().GetOrgan(patient, Head);
            Assert.That(head, Is.Not.Null);
            var surgery = SEntMan.System<SurgerySystem>();
            var category = new ProtoId<OrganCategoryPrototype>(categoryId);

            bool Valid(string id)
            {
                var operation = surgery.GetSingleton(new EntProtoId(id));
                Assert.That(operation, Is.Not.Null);
                var attempt = new SurgeryValidEvent(patient, head!.Value, SPlayer);
                SEntMan.EventBus.RaiseLocalEvent(operation!.Value, ref attempt);
                return !attempt.Cancelled;
            }

            Assert.That(Valid(cavityId), Is.True);
            Assert.That(Valid(insertionId), Is.False);
            Assert.That(Valid(removalId), Is.False);
            Assert.That(anatomy.TryAddSlot(head!.Value, category), Is.True);
            Assert.That(Valid(cavityId), Is.False);
            Assert.That(Valid(insertionId), Is.True);
            Assert.That(Valid(removalId), Is.False);

            var implant = SEntMan.SpawnAttachedTo(new EntProtoId(augmentId), area);
            Assert.That(anatomy.InsertOrgan(head.Value, implant), Is.True);
            Assert.That(Valid(insertionId), Is.False);
            Assert.That(Valid(removalId), Is.True);
            Assert.That(anatomy.RemoveOrgan(head.Value, implant), Is.True);
            Assert.That(Valid(insertionId), Is.True);
            Assert.That(Valid(removalId), Is.False);
        });
    }

    [Test]
    public async Task IPCBreathingTubeRequiresAnEligibleBodyEvenWithAnOpenSlot()
    {
        await Server.WaitAssertion(() =>
        {
            var area = SEntMan.GetCoordinates(PlayerCoords);
            var patient = SEntMan.SpawnAttachedTo(new EntProtoId("MobIPC"), area);
            var head = SEntMan.System<BodySystem>().GetOrgan(patient, Head);
            Assert.That(head, Is.Not.Null);
            var surgery = SEntMan.System<SurgerySystem>();

            bool Valid(string id)
            {
                var operation = surgery.GetSingleton(new EntProtoId(id));
                Assert.That(operation, Is.Not.Null);
                var attempt = new SurgeryValidEvent(patient, head!.Value, SPlayer);
                SEntMan.EventBus.RaiseLocalEvent(operation!.Value, ref attempt);
                return !attempt.Cancelled;
            }

            Assert.That(Valid("SurgeryOpenBreathingTubeCavity"), Is.False);
            Assert.That(SEntMan.System<BodyPartSystem>().TryAddSlot(head!.Value,
                new ProtoId<OrganCategoryPrototype>("ArcaneBreathingTube")), Is.True);
            Assert.That(Valid("SurgeryInsertBreathingTube"), Is.False);
        });
    }

    [Test]
    public async Task AntiDropCacheReplicatesInstallationAndExtraction()
    {
        EntityUid patient = default;
        EntityUid implant = default;
        EntityUid head = default;
        NetEntity netPatient = default;
        NetEntity netImplant = default;

        await Server.WaitAssertion(() =>
        {
            var area = SEntMan.GetCoordinates(PlayerCoords);
            patient = SEntMan.SpawnAttachedTo(Human, area);
            var headOrgan = SEntMan.System<BodySystem>().GetOrgan(patient, Head);
            Assert.That(headOrgan, Is.Not.Null);
            head = headOrgan!.Value;
            implant = SEntMan.SpawnAttachedTo(new EntProtoId("AntiDropAugment"), area);
            netPatient = SEntMan.GetNetEntity(patient);
            netImplant = SEntMan.GetNetEntity(implant);
            var anatomy = SEntMan.System<BodyPartSystem>();
            Assert.That(anatomy.TryAddSlot(head, new ProtoId<OrganCategoryPrototype>("ArcaneAntiDrop")), Is.True);
            Assert.That(anatomy.InsertOrgan(head, implant), Is.True);
        });
        await RunTicks(3);
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var installed = CEntMan.System<AugmentSystem>().GetAugments(ToClient(netPatient));
            Assert.That(installed, Does.Contain(ToClient(netImplant)));
        });

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<BodyPartSystem>().RemoveOrgan(head, implant), Is.True));
        await RunTicks(3);
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.System<AugmentSystem>().GetAugments(ToClient(netPatient)), Is.Empty));
    }

    [Test]
    public async Task AntiDropInstalledViaSurgeryPreventsAndThenAllowsDropping()
    {
        EntityUid surgeon = default, patient = default, head = default, implant = default;
        await Server.WaitAssertion(() =>
        {
            var area = SEntMan.GetCoordinates(PlayerCoords);
            surgeon = SEntMan.SpawnAttachedTo(Human, area);
            patient = SEntMan.SpawnAttachedTo(Human, area);
            head = SEntMan.System<BodySystem>().GetOrgan(patient, Head)!.Value;
            SEntMan.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BonesSawedComponent>(head);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            Assert.That(SEntMan.System<BodyPartSystem>().TryAddSlot(head, new ProtoId<OrganCategoryPrototype>("ArcaneAntiDrop")), Is.True);
            implant = SEntMan.SpawnAttachedTo(new EntProtoId("AntiDropAugment"), area);
            Assert.That(HandSys.TryPickup(surgeon, implant, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon,
                "SurgeryInsertAntiDrop", "SurgeryStepInsertOrgan", out var error), Is.True, error.ToString());
        });

        await RunTicks(60);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<BodySystem>().GetBody(implant), Is.EqualTo(patient));
            var cautery = SEntMan.SpawnAttachedTo(new EntProtoId("Cautery"), SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickup(surgeon, cautery, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon,
                "SurgeryInsertAntiDrop", "SurgeryStepSealOrganWound", out var error), Is.True, error.ToString());
        });

        await RunTicks(60);
        EntityUid action = default, held = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EnabledOrganComponent>(implant), Is.True);
            Assert.That(SEntMan.HasComponent<OrganReattachedComponent>(implant), Is.False);
            SEntMan.System<StandingStateSystem>().Stand(patient, force: true);
            var component = SEntMan.GetComponent<AntiDropComponent>(implant);
            Assert.That(component.Action, Is.Not.Null);
            action = component.Action!.Value;
            held = SEntMan.SpawnAttachedTo(new EntProtoId("Cautery"), SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickup(patient, held, checkActionBlocker: false), Is.True);
            var actions = SEntMan.System<SharedActionsSystem>();
            Assert.That(actions.PerformAction(patient, (action, SEntMan.GetComponent<ActionComponent>(action))), Is.True);
            Assert.That(SEntMan.HasComponent<AntiDropHeldItemComponent>(held), Is.True);
            Assert.That(HandSys.TryDrop(patient, held), Is.False);
            Assert.That(HandSys.IsHolding(patient, held), Is.True);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var actions = SEntMan.System<SharedActionsSystem>();
            Assert.That(actions.PerformAction(patient, (action, SEntMan.GetComponent<ActionComponent>(action))), Is.True);
            Assert.That(SEntMan.HasComponent<AntiDropHeldItemComponent>(held), Is.False);
            Assert.That(HandSys.TryDrop(patient, held), Is.True);
        });
    }

    [Test]
    public async Task BreathingTubeConnectsAndDisconnectsInternalsWithoutAMask()
    {
        await Server.WaitAssertion(() =>
        {
            var area = SEntMan.GetCoordinates(PlayerCoords);
            var patient = SEntMan.SpawnAttachedTo(Human, area);
            var tank = SEntMan.SpawnAttachedTo(new EntProtoId("OxygenTank"), area);
            var tube = SEntMan.SpawnAttachedTo(new EntProtoId("BreathingTubeAugment"), area);
            var head = SEntMan.System<BodySystem>().GetOrgan(patient, Head)!.Value;
            var parts = SEntMan.System<BodyPartSystem>();
            var internals = SEntMan.GetComponent<InternalsComponent>(patient);
            var system = SEntMan.System<SharedInternalsSystem>();
            Assert.That(system.TryConnectTank((patient, internals), tank), Is.False);
            Assert.That(parts.TryAddSlot(head, new ProtoId<OrganCategoryPrototype>("ArcaneBreathingTube")), Is.True);
            Assert.That(parts.InsertOrgan(head, tube), Is.True);
            Assert.That(system.TryConnectTank((patient, internals), tank), Is.True);
            Assert.That(system.AreInternalsWorking(patient), Is.True);
            Assert.That(parts.RemoveOrgan(head, tube), Is.True);
            Assert.That(system.AreInternalsWorking(patient), Is.False);
        });
    }

    [Test]
    public async Task GroundingCancelsTeleportAttempt()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo(Human, SEntMan.GetCoordinates(PlayerCoords));
            var implants = SEntMan.System<SharedSubdermalImplantSystem>();
            Assert.That(implants.AddImplant(human, Grounding), Is.Not.Null);
            var attempt = new TeleportAttemptEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(human, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(human), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AlreadyCancelledTeleportDoesNotParalyzeGroundedPatient(bool predicted)
    {
        await Server.WaitAssertion(() =>
        {
            var patient = SEntMan.SpawnAttachedTo(Human, SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(patient, Grounding), Is.Not.Null);
            var attempt = new TeleportAttemptEvent(predicted, "teleport-blocked-message", Cancelled: true);
            SEntMan.EventBus.RaiseLocalEvent(patient, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            Assert.That(attempt.Message, Is.EqualTo("teleport-blocked-message"));
            Assert.That(SEntMan.HasComponent<StunnedComponent>(patient), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GroundingAndOrdinaryBlockSendOnlyTheApplicablePopup(bool block)
    {
        var expected = string.Empty;
        var unexpected = string.Empty;
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<BluespaceGroundingComponent>(SPlayer);
            if (block)
                SEntMan.EnsureComponent<BlockTeleportComponent>(SPlayer);

            var generic = Loc.GetString("teleport-blocked-message");
            var grounding = Loc.GetString("bluespace-grounding-teleport-blocked");
            expected = block ? generic : grounding;
            unexpected = block ? grounding : generic;
            var attempt = new TeleportAttemptEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
        });

        await RunTicks(8);
        await Client.WaitAssertion(() =>
        {
            var labels = CEntMan.System<PopupSystem>().WorldLabels;
            Assert.That(labels.Count(label => label.Text == expected && label.Repeats == 1), Is.EqualTo(1));
            Assert.That(labels.Any(label => label.Text.Contains(unexpected)), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OrdinaryTeleportBlockWinsRegardlessOfComponentInsertionOrder(bool implantFirst)
    {
        await Server.WaitAssertion(() =>
        {
            var patient = SEntMan.SpawnAttachedTo(Human, SEntMan.GetCoordinates(PlayerCoords));
            if (!implantFirst)
                SEntMan.EnsureComponent<BlockTeleportComponent>(patient);
            Assert.That(SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(patient, Grounding), Is.Not.Null);
            if (implantFirst)
                SEntMan.EnsureComponent<BlockTeleportComponent>(patient);

            var attempt = new TeleportAttemptEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(patient, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            Assert.That(attempt.Message, Is.EqualTo("teleport-blocked-message"));
            Assert.That(SEntMan.HasComponent<StunnedComponent>(patient), Is.False);
        });
    }
}
// Arcane-End
