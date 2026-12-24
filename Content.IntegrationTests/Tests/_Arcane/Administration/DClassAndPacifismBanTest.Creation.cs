#nullable enable
using System.Threading;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Moq;
using Robust.Shared.Timing;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task CreatingOfflinePunishmentRereadsConcurrentPardonOrEdit(bool pardon)
    {
        var manager = (BanManager) Bans;
        var db = Server.Resolve<IServerDbManager>();
        var offlineUser = new NetUserId(Guid.NewGuid());
        var reason = "Creation mutation regression";
        BanDef? result = null;

        async Task Mutate(BanDef ban)
        {
            if (pardon)
            {
                await db.AddUnbanAsync(new UnbanDef(ban.Id!.Value, null, DateTimeOffset.UtcNow));
                await Bans.OnPunishmentBanPardonedAsync(ban.Id.Value);
            }
            else
            {
                await db.EditBan(ban.Id!.Value, reason, NoteSeverity.Minor, DateTime.UtcNow.AddMinutes(-1),
                    ServerSession!.UserId.UserId, DateTimeOffset.UtcNow);
                await Bans.OnBanEditedAsync(ban.Id.Value);
            }
        }

        void Created(BanDef ban)
        {
            // The test DB runs synchronously. Finish the real mutation before creation resumes caching.
            var mutation = Mutate(ban);
            Assert.That(mutation.IsCompleted, Is.True);
            mutation.GetAwaiter().GetResult();
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.CfgMan.GetCVar(CCVars.DatabaseSynchronous), Is.True);
            manager.OnBanCreated += Created;
        });
        try
        {
            await RunServerTask(async () =>
            {
                var info = new CreateServerBanInfo(reason);
                info.AddUser(offlineUser, "OfflineCreationMutationPlayer");
                result = await Bans.CreateDClassBan(info);
            });
            Assert.That(result, Is.Not.Null);
            if (pardon)
                Assert.That(result!.Unban, Is.Not.Null);
            else
                Assert.That(result!.ExpirationTime, Is.LessThan(DateTimeOffset.UtcNow));
            var history = await db.GetPunishmentBansAsync(null, offlineUser, null, null, includeUnbanned: true);
            Assert.That(history, Has.Count.EqualTo(1), "Concurrent mutations must preserve the ban record.");
        }
        finally
        {
            await Server.WaitPost(() => manager.OnBanCreated -= Created);
        }
    }

    [Test]
    public async Task CommittedPunishmentEditRecoversFromFailedReadWithoutReplayingWrite()
    {
        var ban = await CreateBan(BanType.HardPacifism);
        var id = ban.Id!.Value;
        var db = Server.Resolve<IServerDbManager>();
        var manager = (BanManager) Bans;
        await Server.WaitPost(() => Server.Resolve<IAdminManager>().PromoteHost(ServerSession!));

        // A forged note type must not change a real punishment record.
        var notes = Server.Resolve<IAdminNotesManager>();
        await RunServerTask(() => notes.ModifyAdminRemark(id, NoteType.ServerBan,
            ServerSession!, "Wrong note type", NoteSeverity.Minor, false, DateTime.UtcNow.AddMinutes(-1)));
        Assert.That((await db.GetBanAsync(id))!.Reason, Is.EqualTo(ban.Reason));

        var database = new Mock<IServerDbManager>();
        var timers = new Mock<ITimerManager>();
        Timer? retry = null;
        timers.Setup(value => value.AddTimer(It.IsAny<Timer>(), It.IsAny<CancellationToken>()))
            .Callback<Timer, CancellationToken>((timer, _) => retry = timer);

        // Only the live cache's DB read fails; the real edit commits through AdminNotesManager.
        database.SetupSequence(value => value.GetBanAsync(id))
            .ThrowsAsync(new InvalidOperationException("Temporary punishment read failure"))
            .Returns(() => db.GetBanAsync(id));
        try
        {
            await Server.WaitPost(() =>
            {
                var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                dependencies.RegisterInstance<IServerDbManager>(database.Object);
                dependencies.RegisterInstance<ITimerManager>(timers.Object);
                dependencies.BuildGraph();
                dependencies.InjectDependencies(manager, oneOff: true);
            });
            await RunServerTask(() => notes.ModifyAdminRemark(id, NoteType.HardPacifismBan,
                ServerSession!, "Committed edit", NoteSeverity.Minor, false, DateTime.UtcNow.AddMinutes(-1)));
            Assert.That((await db.GetBanAsync(id))!.Reason, Is.EqualTo("Committed edit"));
            await Server.WaitAssertion(() =>
            {
                Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.True, "The failed read has not yet been reconciled.");
                Assert.That(retry, Is.Not.Null);
                retry!.OnFired();
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.False);
                Assert.That(SHasComp<Content.Shared._Arcane.Administration.PunishmentRestrictionComponent>(_body), Is.False);
            });
            database.Verify(value => value.GetBanAsync(id), Times.Exactly(2));
            database.Verify(value => value.EditBan(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<NoteSeverity>(),
                It.IsAny<DateTimeOffset?>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()), Times.Never);
            database.Verify(value => value.AddBanAsync(It.IsAny<BanDef>()), Times.Never);
        }
        finally
        {
            await Server.WaitPost(() => IoCManager.Instance!.InjectDependencies(manager, oneOff: true));
        }
    }

    [Test]
    public async Task OverlappingPunishmentEditsShowStoredNote()
    {
        var id = (await CreateBan(BanType.Pacifism)).Id!.Value;
        var db = Server.Resolve<IServerDbManager>();
        var manager = (BanManager) Bans;
        var notes = Server.Resolve<IAdminNotesManager>();
        var firstRead = new TaskCompletionSource<BanDef?>();
        var cacheDb = new Mock<IServerDbManager>();
        var reads = 0;
        cacheDb.Setup(database => database.GetBanAsync(id))
            .Returns(() => ++reads == 1 ? firstRead.Task : db.GetBanAsync(id));
        AdminNotesEui? view = null;
        try
        {
            await RunServerTask(async () =>
            {
                var admin = ServerSession!;
                Server.Resolve<IAdminManager>().PromoteHost(admin);
                view = new AdminNotesEui();
                Server.Resolve<Content.Server.EUI.EuiManager>().OpenEui(view, admin);
                await view.ChangeNotedPlayer(admin.UserId);

                var deps = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                deps.RegisterInstance<IServerDbManager>(cacheDb.Object);
                deps.BuildGraph();
                deps.InjectDependencies(manager, oneOff: true);

                Task Edit(string reason) => notes.ModifyAdminRemark(id, NoteType.PacifismBan,
                    admin, reason, NoteSeverity.Minor, false, null);
                var first = Edit("First edit");
                var older = await db.GetBanAsync(id);
                Assert.That(older!.Reason, Is.EqualTo("First edit"));
                var second = Edit("Second edit");
                firstRead.SetResult(older);
                await Task.WhenAll(first, second);

                var stored = await db.GetBanAsync(id);
                var state = (Content.Shared.Administration.Notes.AdminNotesEuiState) view.GetNewState();
                Assert.That(stored!.Reason, Is.EqualTo("Second edit"));
                Assert.That(state.Notes[(id, NoteType.PacifismBan)].Message, Is.EqualTo(stored.Reason));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                firstRead.TrySetCanceled();
                view?.Close();
                IoCManager.Instance!.InjectDependencies(manager, oneOff: true);
            });
        }
    }
}
