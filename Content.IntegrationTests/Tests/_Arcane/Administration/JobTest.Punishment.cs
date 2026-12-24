#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Ghost.Components;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Server.Console;
using Robust.Shared.Map;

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
        BanDef? created = null;
        void Created(BanDef ban) => created = ban;

        try
        {
            Server.CfgMan.SetCVar(CCVars.GameMap, PunishmentAutospawnMap);
            await Pair.SetJobPriorities((Passenger, JobPriority.High), (Engineer, JobPriority.Never), (Captain, JobPriority.Never));
            await Server.WaitPost(() =>
            {
                ticker.ToggleReadyAll(true);
                ticker.StartRound();
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() => AssertJob(Pair, Passenger));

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

            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, false);
                Assert.That(ticker.StartGameRule(DeathmatchRule), Is.True);
                ticker.Respawn(ServerSession!);
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => AssertJob(Pair, PunishmentDClassJob));

            await Server.WaitAssertion(() =>
            {
                var stationWithoutJobs = SEntMan.Spawn(null, MapCoordinates.Nullspace);
                Assert.DoesNotThrow(() => ticker.MakeJoinGame(ServerSession!, stationWithoutJobs),
                    "Stations such as CentCom may not have StationJobsComponent.");
                var query = SEntMan.EntityQueryEnumerator<Content.Shared.Station.Components.StationJobsComponent>();
                while (query.MoveNext(out var jobs))
                    jobs.JobList[PunishmentDClassJob] = 0;
                ticker.Respawn(ServerSession!);
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.Not.Null, "A no-lobby respawn with no D-class slot must still attach an observer body.");
                Assert.That(SEntMan.HasComponent<GhostComponent>(ServerSession.AttachedEntity), Is.True);
            });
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
                ticker.RestartRound();
            });
        }
    }
}
