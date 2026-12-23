#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Server.Console;

namespace Content.IntegrationTests.Tests.Round;

public sealed partial class JobTest
{
    private const string PunishmentAutospawnMap = "PunishmentAutospawnTestMap";
    private static readonly ProtoId<JobPrototype> PunishmentDClassJob = "DClass";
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
                ticker.Respawn(ServerSession!);
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => AssertJob(Pair, PunishmentDClassJob));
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
