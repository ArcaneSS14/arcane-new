#nullable enable
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.Ghost;
using Content.Arcane.Shared.Ghost;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Server.Console;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Round;

public sealed partial class JobTest
{
    private const string PunishmentAutospawnMap = "PunishmentAutospawnTestMap";
    private static readonly ProtoId<JobPrototype> PunishmentDClassJob = "DClass";
    private static readonly EntProtoId DeathmatchRule = "DeathMatch31";
    private static PoolSettings PunishmentAutospawnSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    [TestPrototypes]
    private const string PunishmentAutospawnPrototypes = """
- type: gameMap
  id: PunishmentAutospawnTestMap
  mapName: Punishment autospawn test
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
      - type: StationNameSetup
        mapNameTemplate: Empty
      - type: StationJobs
        availableJobs:
          Passenger: [ -1, -1 ]
          DClass: [ 1, 1 ]
""";

    [Test]
    [PairConfig(nameof(PunishmentAutospawnSettings))]
    public async Task DClassBanAutospawnWithoutLobbySelectsDClass()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        var bans = Server.Resolve<IBanManager>();
        var manager = (BanManager)bans;
        var previousLobby = Server.CfgMan.GetCVar(CCVars.GameLobbyEnabled);
        var previousGhostLimit = Server.CfgMan.GetCVar(ArcaneCVars.GhostRespawnMaxPlayers);
        BanDef? created = null;
        void Created(BanDef ban) => created = ban;

        try
        {
            Server.CfgMan.SetCVar(CCVars.GameMap, PunishmentAutospawnMap);
            await Pair.SetJobPriorities((PunishmentDClassJob, JobPriority.High), (Passenger, JobPriority.Medium),
                (Engineer, JobPriority.Never), (Captain, JobPriority.Never));
            await Server.WaitPost(() =>
            {
                ticker.ToggleReadyAll(false);
                ticker.StartRound(force: true);
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, false);
                Assert.That(ticker.GetPlayerProfile(ServerSession!).JobPriorities[PunishmentDClassJob], Is.EqualTo(JobPriority.High));
                ticker.Respawn(ServerSession!);
                AssertJob(Pair, Passenger);

                Assert.That(ticker.StartGameRule(DeathmatchRule), Is.True);
                var candidates = SEntMan.EntityQueryEnumerator<StationJobsComponent, StationSpawningComponent>();
                Assert.That(candidates.MoveNext(out var candidate, out _, out _), Is.True);
                ticker.JoinAsObserver(ServerSession!);
                var observer = ServerSession!.AttachedEntity;
                var request = new PlayerBeforeSpawnEvent(ServerSession, ticker.GetPlayerProfile(ServerSession),
                    PunishmentDClassJob.Id, true, candidate);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, request);
                Assert.That(request.Handled, Is.False, "An already-expired D-class request is not a deathmatch entry.");
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(observer));
            });

            Task creation = Task.CompletedTask;
            await Server.WaitPost(() =>
            {
                manager.OnBanCreated += Created;
                var info = new CreateServerBanInfo("No-lobby punishment spawn regression");
                info.AddUser(ServerSession!.UserId, ServerSession.Name);
                info.WithSeverity(NoteSeverity.Minor);
                creation = bans.CreateDClassBan(info);
            });
            for (var tick = 0; tick < 200 && !creation.IsCompleted; tick++)
                await Pair.RunTicksSync(1);
            Assert.That(creation.IsCompleted, Is.True);
            await creation;
            Assert.That(created, Is.Not.Null);

            await Server.WaitPost(() => ticker.Respawn(ServerSession!));
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => AssertJob(Pair, PunishmentDClassJob));

            var station = EntityUid.Invalid;
            var waitingMind = EntityUid.Invalid;
            var stationJobs = SEntMan.System<ServerStationJobsSystem>();
            await Server.WaitAssertion(() =>
            {
                var stationWithoutJobs = SEntMan.Spawn(null, MapCoordinates.Nullspace);
                Assert.DoesNotThrow(() => ticker.MakeJoinGame(ServerSession!, stationWithoutJobs),
                    "Stations such as CentCom may not have StationJobsComponent.");
                var query = SEntMan.EntityQueryEnumerator<StationJobsComponent, StationSpawningComponent>();
                while (query.MoveNext(out var candidate, out var jobs, out _))
                {
                    if (stationJobs.TrySetJobSlot(candidate, PunishmentDClassJob, 0, stationJobs: jobs))
                        station = candidate;
                }
                Assert.That(station, Is.Not.EqualTo(EntityUid.Invalid));
                ticker.Respawn(ServerSession!);
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.Not.Null, "A no-lobby respawn with no D-class slot must still attach an observer body.");
                var ghost = ServerSession.AttachedEntity!.Value;
                Assert.That(SEntMan.HasComponent<GhostComponent>(ghost), Is.True);
                Assert.That(SEntMan.System<SharedMindSystem>().TryGetMind(ServerSession, out waitingMind, out _), Is.True);
                Assert.That(SComp<GhostRespawnComponent>(ghost).RespawnAt, Is.LessThanOrEqualTo(Server.Resolve<IGameTiming>().CurTime));

                var returns = SEntMan.System<GhostReturnToRoundSystem>();
                Server.CfgMan.SetCVar(ArcaneCVars.GhostRespawnMaxPlayers, 0);
                Assert.That(returns.TryReturnToRound(ghost, ServerSession), Is.False);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(ghost), "A failed retry must not replace the observer.");
                Assert.That(stationJobs.TrySetJobSlot(station, PunishmentDClassJob, 1), Is.True);
                Assert.That(returns.TryReturnToRound(ghost, ServerSession), Is.True);
                AssertJob(Pair, PunishmentDClassJob);

                ticker.JoinAsObserver(ServerSession);
                Assert.That(returns.TryReturnToRound(ServerSession.AttachedEntity!.Value, ServerSession), Is.False,
                    "A ghost from an actual D-class life is subject to the ordinary population limit.");
            });
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.GetComponentOrNull<MindComponent>(waitingMind)?.OwnedEntity, Is.Null,
                    "Deleting the retired observer must not spawn another ghost for its discarded mind."));
        }
        finally
        {
            await Server.WaitPost(() => manager.OnBanCreated -= Created);
            if (created != null)
            {
                await Server.WaitPost(() => Server.Resolve<IServerConsoleHost>().ExecuteCommand($"pardon {created.Id}"));
                var active = true;
                for (var tick = 0; tick < 200 && active; tick++)
                {
                    await Pair.RunTicksSync(1);
                    await Server.WaitPost(() => active = bans.IsDClassBanned(ServerSession!));
                }
                await Server.WaitAssertion(() => Assert.That(bans.IsDClassBanned(ServerSession!), Is.False));
            }
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, previousLobby);
                Server.CfgMan.SetCVar(ArcaneCVars.GhostRespawnMaxPlayers, previousGhostLimit);
                ticker.RestartRound();
            });
        }
    }
}
