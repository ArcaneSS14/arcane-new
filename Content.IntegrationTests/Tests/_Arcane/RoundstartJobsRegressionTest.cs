using System.Linq;
using Content.Arcane.Server.ReadyManifest;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class RoundstartJobsRegressionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task ReofferingAnExistingReservationRemovesItUntilAccepted()
    {
        await Server.WaitAssertion(() =>
        {
            var player = ServerSession!;
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            var ticker = SEntMan.System<ServerGameTicker>();
            ticker.RestartRound();
            ticker.PauseStart();
            Server.ResolveDependency<IAdminManager>().PromoteHost(player);
            ticker.ToggleReady(player, true);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.ReadyToPlay));

            var jobs = SEntMan.System<RoundstartJobsSystem>();
            var passenger = new ProtoId<JobPrototype>("Passenger");
            jobs.SetJob(player, player.UserId, passenger);
            Assert.That(jobs.OwnJob(player.UserId), Is.EqualTo(passenger));

            ticker.ToggleReady(player, false);
            jobs.SetJob(player, player.UserId, passenger);
            Assert.That(jobs.OwnJob(player.UserId), Is.Null);
            Assert.That(jobs.BuildState(player).Players.Single(row => row.User == player.UserId).Pending, Is.True);

            ticker.ToggleReady(player, true);
            Assert.That(jobs.OwnJob(player.UserId), Is.Null, "Ordinary readiness must not revive the previous reservation.");
        });
    }

    [Test]
    public async Task RoleTimeRequirementsAreCheckedBeforeCreatingAnOffer()
    {
        await Server.WaitAssertion(() =>
        {
            var player = ServerSession!;
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            cfg.SetCVar(CCVars.GameRoleTimers, true);
            cfg.SetCVar(CCVars.GameRoleWhitelist, false);
            var ticker = SEntMan.System<ServerGameTicker>();
            ticker.RestartRound();
            ticker.PauseStart();
            Server.ResolveDependency<IAdminManager>().PromoteHost(player);
            ticker.ToggleReady(player, false);

            var jobs = SEntMan.System<RoundstartJobsSystem>();
            jobs.SetJob(player, player.UserId, new ProtoId<JobPrototype>("Captain"));
            var row = jobs.BuildState(player).Players.Single(row => row.User == player.UserId);
            Assert.That(row.Pending, Is.False);
            Assert.That(row.Job, Is.Null);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
        });
    }
}
