#nullable enable
using System.Linq;
using Content.Arcane.Client.Surgery;
using Content.Arcane.Shared.Surgery;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Targeting;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Targeting;
using Content.Shared.Body;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Profiling;
using Robust.Shared.Prototypes;
// Arcane-Start
using System.Globalization;
using Content.Client.UserInterface.Screens;
using Content.Medical.Client.UserInterface.Systems.Targeting;
using Content.Medical.Client.UserInterface.Systems.Targeting.Widgets;
// Arcane-End

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class SurgeryChartTest : InteractionTest
{
    private static readonly EntProtoId RemoveBrain = "SurgeryRemoveBrain";
    private static readonly EntProtoId AttachTail = "SurgeryAttachTail";
    private static readonly ProtoId<OrganCategoryPrototype> Head = "Head";
    private static readonly ProtoId<OrganCategoryPrototype> Torso = "Torso";
    private static readonly ProtoId<OrganCategoryPrototype> Tail = "Tail";
    private static readonly ProtoId<OrganCategoryPrototype> Wings = "Wings";
    private static readonly EntProtoId CavityImplant = "SurgeryInsertItem"; // Arcane

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ExpandedProcedureFollowsAnatomyActiveToolAndSurgeonStatus()
    {
        await Server.WaitPost(() => SEntMan.System<SharedTargetingSystem>().SetTarget(SPlayer, TargetBodyPart.Wings));
        var patient = await OpenChart("MobHuman");
        var head = EntityUid.Invalid;
        var headNet = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            head = SEntMan.System<BodySystem>().GetOrgan(patient, Head)!.Value;
            headNet = SEntMan.GetNetEntity(head);
        });
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Chest));
            chart.SelectDollPart(TargetBodyPart.Chest);
        });
        await RunTicks(12);
        await Server.WaitAssertion(() =>
        {
            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Part, Is.EqualTo(SEntMan.System<BodySystem>().GetOrgan(patient, Torso)));
            Assert.That(plan.Surgery, Is.Null);
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Chest));
        });

        SurgeryChartRow? row = null;
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            window.SelectDollPart(TargetBodyPart.Head);
            window.SelectOperation(RemoveBrain);
            row = Row(window, RemoveBrain);
            Assert.That(row.NextLabel.Text, Does.Contain(Loc.GetString("arcane-surgery-chart-tool-scalpel")));
            Assert.That(row.BlockReason.Visible, Is.True, "An empty hand cannot do the first step.");
        });

        await PlaceInHands("Scalpel");
        await RunTicks(12);
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            Assert.That(Row(window, RemoveBrain), Is.SameAs(row), "Tool changes should not rebuild operation rows.");
            Assert.That(row!.BlockReason.Visible, Is.False);
        });

        await Interact();
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(head), Is.True));
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<IncisionOpenComponent>(CEntMan.GetEntity(headNet)), Is.True,
                "The incision must replicate while the chart stays open.");
            var window = GetWindow<SurgeryChartWindow>();
            row = Row(window, RemoveBrain);
            Assert.That(row.NextLabel.Text, Does.Contain(Loc.GetString("arcane-surgery-chart-tool-retractor")));
            Assert.That(row.BlockReason.Visible, Is.True, "The previous tool must not remain valid after an anatomy change.");
        });

        await PlaceInHands("Retractor");
        await RunTicks(12);
        await Client.WaitAssertion(() => Assert.That(row!.BlockReason.Visible, Is.False));

        await Server.WaitAssertion(() =>
        {
            // The fixture forces a stable incapacitated state without taking damage.
            SEntMan.RemoveComponent<MobThresholdsComponent>(SPlayer);
            var mobs = SEntMan.System<MobStateSystem>();
            mobs.ChangeMobState(SPlayer, MobState.Critical);
            Assert.That(mobs.IsIncapacitated(SPlayer), Is.True);
        });
        await RunTicks(12);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<MobStateSystem>().IsIncapacitated(CPlayer), Is.True,
                "The forced clinical state must replicate before testing the chart.");
            var window = GetWindow<SurgeryChartWindow>();
            Assert.That(window.Warning.Visible, Is.True);
            Assert.That(row!.BlockReason.Text, Is.EqualTo(Loc.GetString("arcane-surgery-chart-cannot-operate")));
        });
    }

    [Test]
    public async Task NativeTargetAndChartSyncExtendedAnatomyAndUseTheActualMissingSlot()
    {
        // The anatomy test needs a conscious surgeon during the reattachment and cautery steps.
        await AddAtmosphere();
        var patient = await OpenChart("MobDemon");
        var torso = EntityUid.Invalid;
        var tail = EntityUid.Invalid;
        var tailNet = NetEntity.Invalid; // Arcane
        var wings = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            torso = body.GetOrgan(patient, Torso)!.Value;
            tail = body.GetOrgan(patient, Tail)!.Value;
            tailNet = SEntMan.GetNetEntity(tail); // Arcane
            wings = body.GetOrgan(patient, Wings)!.Value;
            SEntMan.System<SharedTargetingSystem>().SetTarget(SPlayer, TargetBodyPart.Wings);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            Assert.That(window.Doll.Selected, Is.EqualTo(TargetBodyPart.Wings));
            Assert.That(window.FindControl<Label>("PartSeverity").Text,
                Does.Not.Contain(Loc.GetString("arcane-surgery-chart-severity-severed")));
            window.SelectDollPart(TargetBodyPart.Tail);
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Tail));
            Assert.That(SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer).Part, Is.EqualTo(tail));
            var parts = SEntMan.System<BodyPartSystem>();
            Assert.That(parts.RemoveOrgan(torso, tail), Is.True);
            Assert.That(parts.RemoveOrgan(torso, wings), Is.True);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            Assert.That(window.Doll.Selected, Is.EqualTo(TargetBodyPart.Tail));
            Assert.That(window.FindControl<Label>("PartSeverity").Text,
                Does.Contain(Loc.GetString("arcane-surgery-chart-severity-severed")));
            Assert.That(window.Operations.Children.OfType<SurgeryChartRow>().Count(), Is.EqualTo(1));
            window.SelectOperation(AttachTail);
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Part, Is.EqualTo(torso));
            Assert.That(plan.Surgery, Is.EqualTo(AttachTail));
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Tail));
            // Arcane-Start
            Assert.That(SEntMan.System<BodySystem>().GetBody(tail), Is.Null);
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, tail), Is.True);
            // Arcane-End
        });
        // Arcane-Start
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<BodySystem>().GetBody(tail), Is.EqualTo(patient));
            Assert.That(SEntMan.HasComponent<OrganReattachedComponent>(tail), Is.True);
        });
        await PlaceInHands("Cautery");
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            Assert.That(window.Doll.Selected, Is.EqualTo(TargetBodyPart.Tail));
            var row = Row(window, AttachTail);
            Assert.That(row.NextLabel.Text, Does.Contain(Loc.GetString("arcane-surgery-chart-tool-cautery")));
            Assert.That(row.BlockReason.Visible, Is.False);
        });
        await Server.WaitAssertion(() =>
        {
            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Part, Is.EqualTo(torso));
            Assert.That(plan.Surgery, Is.EqualTo(AttachTail));
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<BodySystem>().GetBody(tail), Is.EqualTo(patient));
            Assert.That(SEntMan.HasComponent<OrganReattachedComponent>(tail), Is.False);
        });
        await RunUntilSynced();
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            var clientTail = CEntMan.GetEntity(tailNet);
            Assert.That(CEntMan.HasComponent<OrganReattachedComponent>(clientTail), Is.False);
            Assert.That(window.Doll.Selected, Is.EqualTo(TargetBodyPart.Tail));
            var attachName = Client.ResolveDependency<IPrototypeManager>().Index(AttachTail).Name;
            Assert.That(window.Operations.Children.OfType<SurgeryChartRow>().Any(row => row.OperationName.Text == attachName),
                Is.False, "A sealed tail must no longer offer reattachment.");
            window.SelectDollPart(TargetBodyPart.Tail);
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer).Part, Is.EqualTo(tail),
                "Selecting the sealed tail should send the attached entity, not its parent slot."));
        // Arcane-End

        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            window.SelectDollPart(TargetBodyPart.Wings);
            Assert.That(window.Doll.Selected, Is.EqualTo(TargetBodyPart.Wings));
            Assert.That(window.FindControl<Label>("PartSeverity").Text,
                Does.Contain(Loc.GetString("arcane-surgery-chart-severity-severed")));
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.False));
    }

    [Test]
    public async Task UnsupportedHudTargetClearsThePlanUntilAValidPartIsSelected()
    {
        var patient = await OpenChart("MobHuman");
        var head = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            head = SEntMan.System<BodySystem>().GetOrgan(patient, Head)!.Value;
            Assert.That(SEntMan.System<BodySystem>().GetOrgan(patient, Wings), Is.Null);
        });

        await PlaceInHands("Scalpel");
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            chart.SelectDollPart(TargetBodyPart.Head);
            chart.SelectOperation(RemoveBrain);
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Patient, Is.EqualTo(patient));
            Assert.That(plan.Part, Is.EqualTo(head));
            Assert.That(plan.Surgery, Is.EqualTo(RemoveBrain));
        });

        await SelectHudTarget(TargetBodyPart.Wings);
        await Client.WaitAssertion(AssertTargetUnavailable);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Wings),
                "The chart must not send a native fallback target.");
            Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.False);
        });
        await Interact();
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(head), Is.False));

        await SelectHudTarget(TargetBodyPart.Head);
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Head));
            Assert.That(chart.Operations.Visible, Is.True);
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.False,
            "Native selection must not resurrect the previous operation."));

        await SelectHudTarget(TargetBodyPart.Wings);
        await Client.WaitAssertion(AssertTargetUnavailable);
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            chart.SelectDollPart(TargetBodyPart.Head);
            chart.SelectOperation(RemoveBrain);
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Part, Is.EqualTo(head));
            Assert.That(plan.Surgery, Is.EqualTo(RemoveBrain));
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Head));
        });
        await Interact();
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(head), Is.True));

        async Task SelectHudTarget(TargetBodyPart target)
        {
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new ChangeTargetMessage(target)));
            await RunTicks(20);
        }

        void AssertTargetUnavailable()
        {
            var chart = GetWindow<SurgeryChartWindow>();
            var empty = chart.FindControl<Label>("Empty");
            Assert.That(chart.Doll.Selected, Is.Null);
            Assert.That(chart.Operations.Visible, Is.False);
            Assert.That(empty.Visible, Is.True);
            Assert.That(empty.Text, Is.EqualTo(Loc.GetString("arcane-surgery-chart-target-unavailable")));
        }
    }

    [Test]
    public async Task EngineeringStepShowsItsToolAndActivationRequirement()
    {
        var closeShell = new EntProtoId("SurgeryRoboticCloseShell");
        var patient = await OpenChart("MobIPC");
        await Server.WaitAssertion(() =>
        {
            var torso = SEntMan.System<BodySystem>().GetOrgan(patient, Torso)!.Value;
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
        });
        await RunTicks(20);
        await PlaceInHands("Welder", enableToggleable: false);
        await RunTicks(12);
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            chart.SelectDollPart(TargetBodyPart.Chest);
            chart.SelectOperation(closeShell);
            var row = Row(chart, closeShell);
            Assert.That(row.NextLabel.Text, Does.Contain(Loc.GetString("surgery-tool-welder")));
            Assert.That(row.BlockReason.Text, Is.EqualTo(Loc.GetString("surgery-tool-turn-on")));
        });
    }

    [Test]
    public async Task PassiveChartRefreshDoesNotRepeatOnEachFrame()
    {
        await OpenChart("MobHuman");
        var profiler = Client.ResolveDependency<ProfManager>();
        var original = false;
        long start = 0;
        var cfg = Client.CfgMan;
        await Client.WaitPost(() =>
        {
            original = cfg.GetCVar(Robust.Shared.CVars.ProfEnabled);
            cfg.SetCVar(Robust.Shared.CVars.ProfEnabled, true);
            start = profiler.Buffer.LogWriteOffset;
        });
        try
        {
            await Pair.RunSeconds(1);
            var refreshes = 0;
            var eligibilityCalls = 0;
            await Client.WaitAssertion(() =>
            {
                var callsId = profiler.GetStringIdx("Surgery chart eligibility predicates");
                var groupId = profiler.GetStringIdx("Surgery chart refresh");
                Assert.That(callsId, Is.Not.Null);
                Assert.That(groupId, Is.Not.Null);
                var buffer = profiler.Buffer;
                for (var i = Math.Max(start, buffer.LogWriteOffset - buffer.LogBuffer.LongLength);
                     i < buffer.LogWriteOffset; i++)
                {
                    var entry = buffer.Log(i);
                    if (entry.Type == ProfLogType.Value && entry.Value.StringId == callsId)
                        eligibilityCalls += entry.Value.Value.Int32;
                    if (entry.Type == ProfLogType.GroupEnd && entry.GroupEnd.StringId == groupId)
                        refreshes++;
                }

                Assert.That(refreshes, Is.InRange(5, 9));
                Assert.That(eligibilityCalls, Is.Positive);
            });
            TestContext.Out.WriteLine($"Surgery chart: {refreshes} passive refreshes and {eligibilityCalls} eligibility checks per simulated second.");
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(Robust.Shared.CVars.ProfEnabled, original));
        }
    }

    // Arcane-Start
    [TestCase(false)]
    [TestCase(true)]
    public async Task ChartTargetTimeoutFollowsOnlyUnconfirmedSelection(bool accepted)
    {
        await OpenChart("MobHuman");
        if (!accepted)
        {
            await Server.WaitPost(() =>
            {
                SEntMan.RemoveComponent<MobThresholdsComponent>(SPlayer);
                SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Critical);
            });
        }

        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Chest));
            chart.SelectDollPart(TargetBodyPart.Head);
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Head));
        });

        await Pair.RunSeconds(1.25f);
        var target = accepted ? TargetBodyPart.Head : TargetBodyPart.Chest;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(target));
            Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.EqualTo(accepted));
        });
        await Client.WaitAssertion(() =>
            Assert.That(GetWindow<SurgeryChartWindow>().Doll.Selected, Is.EqualTo(target)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task HeadDetachmentFollowsServerTarget(bool confirmBeforeDetachment)
    {
        var patient = await OpenChart("MobHuman");
        var planChanges = 0;
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Chest));
            chart.SelectDollPart(TargetBodyPart.Head);
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Head));
            chart.OnPlanChanged += (_, _, _) => planChanges++;
        });

        if (confirmBeforeDetachment)
            await RunTicks(20);

        var expectedTarget = confirmBeforeDetachment ? TargetBodyPart.Head : TargetBodyPart.Chest;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            var torso = body.GetOrgan(patient, Torso)!.Value;
            var head = body.GetOrgan(patient, Head)!.Value;
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(expectedTarget));
            if (confirmBeforeDetachment)
                Assert.That(SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer).Part, Is.EqualTo(head));

            Assert.That(SEntMan.System<BodyPartSystem>().RemoveOrgan(torso, head), Is.True);
        });
        await Pair.RunSeconds(0.25f);
        await Client.WaitAssertion(() =>
            Assert.That(GetWindow<SurgeryChartWindow>().Doll.Selected, Is.EqualTo(expectedTarget)));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(expectedTarget));
            if (!confirmBeforeDetachment)
                SEntMan.System<SharedTargetingSystem>().SetTarget(SPlayer, TargetBodyPart.Head);
        });
        await Pair.RunSeconds(0.25f);
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Head));
            Assert.That(chart.FindControl<Label>("PartSeverity").Text,
                Is.EqualTo(Loc.GetString("arcane-surgery-chart-severity-severed")));
            Assert.That(planChanges, Is.Zero);
        });
    }


    [Test]
    public async Task NativeGroinTargetRemainsUntilExplicitTorsoSelection()
    {
        var patient = await OpenChart("MobHuman");
        var changes = 0;
        var clears = 0;
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            chart.SelectDollPart(TargetBodyPart.Head);
            chart.SelectOperation(RemoveBrain);
            chart.OnPlanChanged += (_, _, _) => changes++;
            chart.OnPlanClearRequested += _ => clears++;
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer).Surgery, Is.EqualTo(RemoveBrain)));

        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new ChangeTargetMessage(TargetBodyPart.Groin)));
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Groin));
            Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            var chart = GetWindow<SurgeryChartWindow>();
            Assert.That(chart.Doll.Selected, Is.EqualTo(TargetBodyPart.Chest));
            Assert.That(changes, Is.Zero, "A passive refresh cannot submit a new plan.");
            Assert.That(clears, Is.EqualTo(1), "Only the obsolete plan requires a clear request.");
            chart.SelectDollPart(TargetBodyPart.Chest);
            Assert.That(changes, Is.EqualTo(1));
        });
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Chest));
            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Part, Is.EqualTo(SEntMan.System<BodySystem>().GetOrgan(patient, Torso)));
            Assert.That(plan.Surgery, Is.Null);
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task DisappearingOperationClearsOnlyMatchingPlan(bool replacePlan, bool otherPatient)
    {
        EntProtoId closeHead = "SurgeryCloseIncisionHead";
        var patient = await OpenChart("MobHuman");
        var patientNet = Target;
        var head = EntityUid.Invalid;
        var headNet = NetEntity.Invalid;
        await Server.WaitPost(() =>
        {
            head = SEntMan.System<BodySystem>().GetOrgan(patient, Head)!.Value;
            headNet = SEntMan.GetNetEntity(head);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
        });
        await RunTicks(20);
        SurgeryChartWindow chart = null!;
        var changes = 0;
        var clears = 0;
        await Client.WaitAssertion(() =>
        {
            chart = GetWindow<SurgeryChartWindow>();
            chart.SelectDollPart(TargetBodyPart.Head);
            chart.SelectOperation(closeHead);
            Assert.That(Row(chart, closeHead).Header.Pressed, Is.True);
            chart.OnPlanChanged += (_, _, _) => changes++;
            chart.OnPlanClearRequested += _ => clears++;
        });
        await RunTicks(20);

        await SendBui(SurgeryUIKey.Key, new ArcaneSurgeryClearPlanBuiMsg(headNet, closeHead, null), patientNet);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer).Surgery, Is.EqualTo(closeHead),
                "The server must retain an operation that is still available."));
        var newerPatient = otherPatient ? await OpenChart("MobHuman") : patient;
        if (replacePlan)
        {
            var newerPatientNet = otherPatient ? Target : patientNet;
            var newerHead = NetEntity.Invalid;
            await Server.WaitPost(() =>
                newerHead = SEntMan.GetNetEntity(SEntMan.System<BodySystem>().GetOrgan(newerPatient, Head)!.Value));
            await SendBui(SurgeryUIKey.Key, new ArcaneSurgeryPlanBuiMsg(newerHead, RemoveBrain), newerPatientNet);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer).Surgery, Is.EqualTo(RemoveBrain)));
        }

        await Server.WaitPost(() => SEntMan.RemoveComponent<IncisionOpenComponent>(head));
        await RunTicks(35);
        if (replacePlan)
            await SendBui(SurgeryUIKey.Key, new ArcaneSurgeryClearPlanBuiMsg(headNet, closeHead, null), patientNet);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ActiveDoAfters, Is.Empty);
            if (!replacePlan)
            {
                Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.False);
                return;
            }

            var plan = SEntMan.GetComponent<ArcaneSurgeryPlanComponent>(SPlayer);
            Assert.That(plan.Patient, Is.EqualTo(newerPatient));
            Assert.That(plan.Surgery, Is.EqualTo(RemoveBrain));
        });
        await Client.WaitAssertion(() =>
        {
            var closeName = Client.ResolveDependency<IPrototypeManager>().Index(closeHead).Name;
            Assert.That(chart.Operations.Children.OfType<SurgeryChartRow>()
                .Any(row => row.OperationName.Text == closeName), Is.False);
            Assert.That(changes, Is.Zero, "Removing a row must not submit a replacement plan.");
            Assert.That(clears, Is.EqualTo(replacePlan ? 0 : 1));
        });
    }

    [Test]
    public async Task ToolHintChangesCultureWhileChartIsOpen()
    {
        await OpenChart("MobHuman");
        var loc = Client.ResolveDependency<ILocalizationManager>();
        var original = loc.DefaultCulture!;
        try
        {
            await Client.WaitPost(() => loc.SetCulture(CultureInfo.GetCultureInfo("en-US")));
            await Client.WaitAssertion(() =>
            {
                var chart = GetWindow<SurgeryChartWindow>();
                chart.SelectDollPart(TargetBodyPart.Head);
                chart.SelectOperation(RemoveBrain);
                Assert.That(Row(chart, RemoveBrain).NextLabel.Text, Does.Contain("scalpel").IgnoreCase);
                loc.SetCulture(CultureInfo.GetCultureInfo("ru-RU"));
            });
            await RunTicks(20);
            await Client.WaitAssertion(() =>
            {
                var tool = Loc.GetString("arcane-surgery-chart-tool-scalpel");
                Assert.That(tool, Is.Not.EqualTo("scalpel").IgnoreCase);
                var row = Row(GetWindow<SurgeryChartWindow>(), RemoveBrain);
                Assert.That(row.NextLabel.Text, Does.Contain(tool));
                Assert.That(row.NextLabel.ToolTip, Does.Contain(tool));
                Assert.That(row.Chain.Children.OfType<BaseButton>().First().ToolTip, Does.Contain(tool));
            });
        }
        finally
        {
            await Client.WaitPost(() => loc.SetCulture(original));
        }
    }

    [Test]
    public async Task SectionLabelChangesCultureWithoutRebuildingOperationRows()
    {
        var loc = Client.ResolveDependency<ILocalizationManager>();
        var original = loc.DefaultCulture!;
        try
        {
            await Client.WaitPost(() => loc.SetCulture(CultureInfo.GetCultureInfo("en-US")));
            var patient = await OpenChart("MobDemon");
            await Server.WaitAssertion(() =>
            {
                var body = SEntMan.System<BodySystem>();
                Assert.That(SEntMan.System<BodyPartSystem>().RemoveOrgan(
                    body.GetOrgan(patient, Torso)!.Value, body.GetOrgan(patient, Tail)!.Value), Is.True);
                SEntMan.System<SharedTargetingSystem>().SetTarget(SPlayer, TargetBodyPart.Tail);
            });
            await RunTicks(20);

            Label section = default!;
            SurgeryChartRow row = default!;
            string labelKey = default!;
            string english = default!;
            await Client.WaitAssertion(() =>
            {
                var chart = GetWindow<SurgeryChartWindow>();
                chart.SelectDollPart(TargetBodyPart.Tail);
                row = Row(chart, AttachTail);
                Assert.That(chart.Operations.Children.OfType<SurgeryChartRow>().Single(), Is.SameAs(row));
                section = chart.Operations.Children.OfType<Label>().Single();
                english = section.Text!;
                labelKey = new[] { "started", "incision", "cavity", "closing" }
                    .Select(name => $"arcane-surgery-chart-section-{name}")
                    .Single(key => Loc.GetString(key) == english);
                loc.SetCulture(CultureInfo.GetCultureInfo("ru-RU"));
            });

            await RunTicks(20);
            await Client.WaitAssertion(() =>
            {
                var chart = GetWindow<SurgeryChartWindow>();
                Assert.That(Row(chart, AttachTail), Is.SameAs(row));
                Assert.That(chart.Operations.Children.OfType<Label>().Single(), Is.SameAs(section));
                Assert.That(section.Text, Is.EqualTo(Loc.GetString(labelKey)).And.Not.EqualTo(english));
            });
        }
        finally
        {
            await Client.WaitPost(() => loc.SetCulture(original));
        }
    }

    [Test]
    public async Task PartStatusChangesCultureWhileChartIsOpen()
    {
        var loc = Client.ResolveDependency<ILocalizationManager>();
        var original = loc.DefaultCulture!;
        try
        {
            await Client.WaitPost(() => loc.SetCulture(CultureInfo.GetCultureInfo("en-US")));
            var patient = await OpenChart("MobHuman");
            const string partName = "Test torso";
            await Server.WaitPost(() =>
            {
                var torso = SEntMan.System<BodySystem>().GetOrgan(patient, Torso)!.Value;
                SEntMan.System<MetaDataSystem>().SetEntityName(torso, partName);
            });
            await RunTicks(20);

            var severity = string.Empty;
            var bleeding = string.Empty;
            var state = string.Empty;
            await Client.WaitAssertion(() =>
            {
                var chart = GetWindow<SurgeryChartWindow>();
                Assert.That(chart.FindControl<Label>("PartName").Text, Is.EqualTo(partName));
                severity = Loc.GetString("arcane-surgery-chart-severity-healthy");
                bleeding = Loc.GetString("arcane-surgery-chart-not-bleeding");
                state = Loc.GetString("arcane-surgery-chart-state-none");
                Assert.That(chart.FindControl<Label>("PartSeverity").Text, Is.EqualTo(severity));
                Assert.That(chart.FindControl<Label>("PartBleeding").Text, Is.EqualTo(bleeding));
                Assert.That(chart.FindControl<BoxContainer>("PartStates").Children.OfType<Label>().Single().Text,
                    Does.EndWith(state));
                loc.SetCulture(CultureInfo.GetCultureInfo("ru-RU"));
            });
            await RunTicks(20);
            await Client.WaitAssertion(() =>
            {
                var chart = GetWindow<SurgeryChartWindow>();
                Assert.That(chart.FindControl<Label>("PartName").Text, Is.EqualTo(partName));
                Assert.Multiple(() =>
                {
                    Assert.That(chart.FindControl<Label>("PartSeverity").Text,
                        Is.EqualTo(Loc.GetString("arcane-surgery-chart-severity-healthy")).And.Not.EqualTo(severity));
                    Assert.That(chart.FindControl<Label>("PartBleeding").Text,
                        Is.EqualTo(Loc.GetString("arcane-surgery-chart-not-bleeding")).And.Not.EqualTo(bleeding));
                    Assert.That(chart.FindControl<BoxContainer>("PartStates").Children.OfType<Label>().Single().Text,
                        Does.EndWith(Loc.GetString("arcane-surgery-chart-state-none")).And.Not.EndWith(state));
                });
            });
        }
        finally
        {
            await Client.WaitPost(() => loc.SetCulture(original));
        }
    }

    [Test]
    public async Task HudDoesNotKeepAnUnobservedTarget()
    {
        await OpenChart("MobHuman");
        TargetingControl hud = null!;
        var loadedScreen = false;
        try
        {
            await Client.WaitAssertion(() =>
            {
                if (UiMan.ActiveScreen == null)
                {
                    UiMan.LoadScreen<DefaultGameScreen>();
                    loadedScreen = true;
                }

                var parent = UiMan.ActiveScreen!.FindControl<LayoutContainer>("ViewportContainer");
                hud = parent.Children.OfType<TargetingControl>().Single();
                Assert.That(hud.FindControl<TextureButton>("ChestButton").Children.First().Visible, Is.True);
                UiMan.GetUIController<TargetingUIController>().CycleTarget(TargetBodyPart.Head);
                GetWindow<SurgeryChartWindow>().SelectDollPart(TargetBodyPart.Chest);
            });
            await RunTicks(20);

            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<ArcaneSurgeryPlanComponent>(SPlayer), Is.True);
                Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(TargetBodyPart.Chest));
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.GetComponent<TargetingComponent>(CPlayer).Target, Is.EqualTo(TargetBodyPart.Chest));
                Assert.That(hud.FindControl<TextureButton>("ChestButton").Children.First().Visible, Is.True);
                Assert.That(hud.FindControl<TextureButton>("HeadButton").Children.First().Visible, Is.False);
            });
        }
        finally
        {
            if (loadedScreen)
                await Client.WaitPost(UiMan.UnloadScreen);
        }
    }

    [Test]
    public async Task ToollessStepDoesNotAdvertiseAnEmptyHand()
    {
        var patient = await OpenChart("MobHuman");
        await Server.WaitPost(() =>
        {
            var torso = SEntMan.System<BodySystem>().GetOrgan(patient, Torso)!.Value;
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BonesSawedComponent>(torso);
            SEntMan.EnsureComponent<BonesOpenComponent>(torso);
            SEntMan.EnsureComponent<OrgansIncisedComponent>(torso);
            SEntMan.EnsureComponent<CavityWidenedComponent>(torso);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<SurgeryChartWindow>();
            window.SelectOperation(CavityImplant);
            Assert.That(Row(window, CavityImplant).NextLabel.Text, Does.Contain(Loc.GetString("arcane-surgery-chart-no-tool")));
        });

        await PlaceInHands("Crowbar");
        await RunTicks(12);
        await Client.WaitAssertion(() =>
        {
            var row = Row(GetWindow<SurgeryChartWindow>(), CavityImplant);
            Assert.That(row.NextLabel.Text, Does.Contain(Loc.GetString("arcane-surgery-chart-no-tool")));
            Assert.That(row.BlockReason.Visible, Is.False);
        });
    }
    // Arcane-End

    private async Task<EntityUid> OpenChart(string prototype)
    {
        var target = await SpawnTarget(prototype);
        var patient = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            patient = SEntMan.GetEntity(target);
            Assert.That(SEntMan.System<StandingStateSystem>().Down(patient, force: true), Is.True);
            SEntMan.System<SharedUserInterfaceSystem>().OpenUi(patient, SurgeryUIKey.Key, SPlayer);
        });
        await RunTicks(15);
        await Client.WaitAssertion(() => Assert.That(GetWindow<SurgeryChartWindow>().Doll.Visible, Is.True));
        return patient;
    }

    private SurgeryChartRow Row(SurgeryChartWindow window, EntProtoId id)
        => window.Operations.Children.OfType<SurgeryChartRow>()
            .Single(row => row.OperationName.Text == Client.ResolveDependency<IPrototypeManager>().Index(id).Name);
}
