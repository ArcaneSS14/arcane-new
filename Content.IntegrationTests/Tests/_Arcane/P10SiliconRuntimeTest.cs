#nullable enable
using System.Linq;
using Content.Arcane.Shared.Harpy;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Silicons.StationAi;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Body;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Ghost.Components;
using Content.Shared.Instruments;
using Content.Shared.Mind;
using Content.Shared.PAI;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.StationAi;
using Content.Trauma.Shared.Silicon.Charge;
using Content.Trauma.Shared.Silicon.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using ClientInstrumentSystem = Content.Client.Instruments.InstrumentSystem;
using ServerInstrumentComponent = Content.Server.Instruments.InstrumentComponent;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class P10SiliconRuntimeTest : InteractionTest
{
    private static readonly ProtoId<OrganCategoryPrototype> IpcBrainCategory = "IPCBrain";

    private EntityCoordinates Center => MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));

    [Test]
    public async Task PersonalAiCameraStartsOffAndResetsWhenItsMindLeaves()
    {
        await Server.WaitAssertion(() =>
        {
            var device = SEntMan.SpawnAttachedTo("PersonalAI", Center);
            var syndicate = SEntMan.SpawnAttachedTo("SyndicatePersonalAI", Center);
            var vision = SEntMan.GetComponent<StationAiVisionComponent>(device);
            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "Personal AI test");
            var actions = SEntMan.System<SharedActionsSystem>();

            Assert.That(vision.Enabled, Is.False);
            minds.TransferTo(mind, device);
            var action = SEntMan.GetComponent<PAIComponent>(device).CameraActionEntity;
            Assert.That(action, Is.Not.Null);
            Assert.That(actions.PerformAction(device, actions.GetAction(action!.Value)!.Value, predicted: false), Is.True);
            Assert.That(vision.Enabled, Is.True);
            minds.TransferTo(mind, syndicate);
            Assert.That(vision.Enabled, Is.False);
            Assert.That(SEntMan.GetComponent<PAIComponent>(syndicate).CameraActionEntity, Is.Null);
            minds.TransferTo(mind, device);
            Assert.That(vision.Enabled, Is.False);
        });
    }

    [Test]
    public async Task StationAiReleaseRestoresOnlyItsOwnAssignmentOnce()
    {
        await Server.WaitAssertion(() =>
        {
            var jobs = SEntMan.System<ServerStationJobsSystem>();
            var first = SEntMan.SpawnAttachedTo("TestStation", Center);
            var second = SEntMan.SpawnAttachedTo("TestStation", Center);
            var user = new NetUserId(Guid.NewGuid());
            foreach (var station in new[] { first, second })
            {
                Assert.That(jobs.TrySetJobSlot(station, "StationAi", 1, createSlot: true), Is.True);
                Assert.That(jobs.TryAssignJob(station, "StationAi", user), Is.True);
            }
            Assert.That(jobs.TrySetJobSlot(first, "Passenger", 1, createSlot: true), Is.True);
            Assert.That(jobs.TryAssignJob(first, "Passenger", user), Is.True);

            Assert.That(jobs.TryReleasePlayerJob(first, user, "StationAi"), Is.True);
            Assert.That(jobs.TryReleasePlayerJob(first, user, "StationAi"), Is.False);
            Assert.That(SEntMan.GetComponent<StationJobsComponent>(first).JobList["StationAi"], Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<StationJobsComponent>(second).JobList["StationAi"], Is.Zero);
            Assert.That(jobs.TryGetPlayerJobs(first, user, out var assignments), Is.True);
            Assert.That(assignments!.Select(job => job.Id), Is.EqualTo(new[] { "Passenger" }));
        });
    }

    // Arcane-Edit-Start
    [Test]
    public async Task StationAiRetirementChecksTheCoreAgainBeforeReleasingItsSlot()
    // Arcane-Edit-End
    {
        EntityUid ai = default;
        EntityUid core = default;
        EntityUid station = default;
        EntityUid mindId = default;
        await Server.WaitAssertion(() =>
        {
            var stations = SEntMan.System<ServerStationSystem>();
            var jobs = SEntMan.System<ServerStationJobsSystem>();
            var minds = SEntMan.System<SharedMindSystem>();
            var player = ServerSession!;
            station = SEntMan.SpawnAttachedTo("TestStation", Center);
            stations.AddGridToStation(station, MapData.Grid);
            Assert.That(jobs.TrySetJobSlot(station, "StationAi", 1, createSlot: true), Is.True);
            Assert.That(jobs.TryAssignJob(station, "StationAi", player.UserId), Is.True);

            core = SEntMan.SpawnAttachedTo("PlayerStationAiEmpty", Center);
            ai = SEntMan.SpawnAttachedTo("StationAiBrain", Center);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(core, StationAiCoreComponent.Container, ai, user: null), Is.True);
            mindId = minds.CreateMind(player.UserId, "Retiring station AI");
            minds.TransferTo(mindId, ai);
            Assert.That(player.AttachedEntity, Is.EqualTo(ai));

            // Arcane-Edit-Start
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(ai, out var holder), Is.True);
            Assert.That(containers.Remove(ai, holder!), Is.True);
            Assert.That(SEntMan.GetComponent<Content.Shared.Movement.Components.InputMoverComponent>(ai).CanMove, Is.False);
            var retirement = SEntMan.System<StationAiSystem>();
            retirement.RetireStationAi(player, ai, core, station, mindId);
            Assert.That(SEntMan.GetComponent<StationJobsComponent>(station).JobList["StationAi"], Is.Zero);
            Assert.That(player.AttachedEntity, Is.EqualTo(ai));

            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(core, StationAiCoreComponent.Container, ai, user: null), Is.True);
            retirement.RetireStationAi(player, ai, core, station, mindId);
            retirement.RetireStationAi(player, ai, core, station, mindId);
            Assert.That(SEntMan.GetComponent<StationJobsComponent>(station).JobList["StationAi"], Is.EqualTo(1));
            // Arcane-Edit-End
            Assert.That(player.AttachedEntity, Is.Not.EqualTo(ai));
            Assert.That(SEntMan.TryGetComponent<GhostComponent>(player.AttachedEntity, out var ghost), Is.True);
            Assert.That(ghost!.CanReturnToBody, Is.False);
        });

        await RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ai), Is.False); // Arcane-Edit
            Assert.That(SEntMan.EntityExists(core), Is.True);
            SEntMan.System<SharedMindSystem>().WipeMind(mindId);
        });
    }

    [Test]
    public async Task IpcBrainMindFollowsBothInsertionOrders()
    {
        EntityUid body = default;
        EntityUid brain = default;
        EntityUid mindId = default;
        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<BodySystem>();
            var minds = SEntMan.System<SharedMindSystem>();
            body = SEntMan.SpawnAttachedTo("MobIPC", Center);
            brain = bodies.GetOrgan(body, IpcBrainCategory)!.Value;
            Assert.That(minds.GetMind(body), Is.Null);
            Assert.That(minds.GetMind(brain), Is.Null);

            mindId = minds.CreateMind(null, "IPC test").Owner;
            minds.TransferTo(mindId, brain);
        });

        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<BodySystem>();
            var minds = SEntMan.System<SharedMindSystem>();
            Assert.That(minds.GetMind(body), Is.EqualTo(mindId));
            Assert.That(minds.GetMind(brain), Is.Null);

            Assert.That(bodies.RemoveOrgan(body, brain), Is.True);
            Assert.That(minds.GetMind(brain), Is.EqualTo(mindId));
            Assert.That(minds.GetMind(body), Is.Null);

            Assert.That(bodies.InsertOrgan(body, brain), Is.True);
            Assert.That(minds.GetMind(body), Is.EqualTo(mindId));
            Assert.That(minds.GetMind(brain), Is.Null);
            minds.WipeMind(mindId);
        });
    }

    [Test]
    public async Task IpcMidiRequiresCurrentPower()
    {
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        EntityUid ipc = default;
        NetEntity actionNet = default;

        void SetCharge(float fraction)
        {
            var cells = SEntMan.System<PowerCellSystem>();
            Assert.That(cells.TryGetBatteryFromEntityOrSlot(ipc, out var cell), Is.True);
            var battery = cell!.Value;
            SEntMan.System<SharedBatterySystem>().SetCharge(battery.AsNullable(), battery.Comp.MaxCharge * fraction);
            SEntMan.System<SiliconChargeSystem>().UpdateChargeState(
                (ipc, SComp<SiliconComponent>(ipc)), (short) MathF.Round(10 * fraction), fraction == 0);
        }

        bool IsOpen() => SUiSys.IsUiOpen(ipc, InstrumentUiKey.Key, ipc);

        bool OpenInstrument() => SEntMan.System<SharedActionsSystem>()
            .TryPerformAction(ipc, new RequestPerformActionEvent(actionNet));

        try
        {
            await Server.WaitAssertion(() =>
            {
                ipc = SSpawnAtPosition("MobIPC", Center);
                Server.PlayerMan.SetAttachedEntity(session, ipc);
                var action = SComp<HarpySingerComponent>(ipc).MidiAction;
                Assert.That(action, Is.Not.Null);
                actionNet = SEntMan.GetNetEntity(action!.Value);
                Assert.That(OpenInstrument(), Is.True);
                Assert.That(IsOpen(), Is.True);
                Assert.That(SEntMan.HasComponent<ActiveInstrumentComponent>(ipc), Is.True);
            });

            await Pair.RunUntilSynced();
            var clientIpc = ToClientUid(ipc);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CUiSys.IsUiOpen(clientIpc, InstrumentUiKey.Key, clientIpc), Is.True);
                CEntMan.System<ClientInstrumentSystem>().SetupRenderer(clientIpc, fromStateChange: false);
            });

            await Pair.ReallyBeIdle(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<ServerInstrumentComponent>(ipc).Playing, Is.True);

                SetCharge(0);
                Assert.That(IsOpen(), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveInstrumentComponent>(ipc), Is.False);
                Assert.That(SComp<ServerInstrumentComponent>(ipc).Playing, Is.False);
                OpenInstrument();
                Assert.That(IsOpen(), Is.False);
            });

            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                SetCharge(0.5f);
                Assert.That(OpenInstrument(), Is.True);
                Assert.That(IsOpen(), Is.True);
            });
            await Pair.RunUntilSynced();

            await Server.WaitAssertion(() =>
            {
                SetCharge(0);
                Assert.That(IsOpen(), Is.False);
            });
            await Client.WaitAssertion(() =>
            {
                // A normal start request from the client that has not yet received the closure.
                Assert.That(CUiSys.IsUiOpen(clientIpc, InstrumentUiKey.Key, clientIpc), Is.True);
                CEntMan.System<ClientInstrumentSystem>().SetupRenderer(clientIpc, fromStateChange: false);
            });
            await Pair.ReallyBeIdle(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<ActiveInstrumentComponent>(ipc), Is.False);
                Assert.That(SComp<ServerInstrumentComponent>(ipc).Playing, Is.False);
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
        }
    }

}
