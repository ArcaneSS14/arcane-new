#nullable enable
using System.Threading;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Moq;
using Robust.Shared.IoC;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task CreatingOfflinePunishmentObservesExternalPardonOrEdit(bool pardon)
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
            }
            else
            {
                await db.EditBan(ban.Id!.Value, reason, NoteSeverity.Minor, DateTime.UtcNow.AddMinutes(-1),
                    ServerSession!.UserId.UserId, DateTimeOffset.UtcNow);
            }
        }

        void Created(BanDef ban)
        {
            // Simulate another process writing the row without notifying this BanManager.
            // The test DB runs synchronously; commit before the creation refresh.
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

    [TestCase(false)]
    [TestCase(true)]
    public async Task PardonCommittedDuringCreationDoesNotReapplyRestriction(bool duringRead)
    {
        var manager = (BanManager) Bans;
        var db = Server.Resolve<IServerDbManager>();
        var database = new Mock<IServerDbManager>();
        database.Setup(value => value.GetPlayTimes(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid player, CancellationToken cancel) => db.GetPlayTimes(player, cancel));
        async Task CommitPardon(BanDef ban)
        {
            var unban = new UnbanDef(ban.Id!.Value, null, DateTimeOffset.UtcNow);
            await db.AddUnbanAsync(unban);
            Bans.OnPunishmentBanPardoned(ban, unban);
        }

        database.Setup(value => value.GetBanAsync(It.IsAny<int>()))
            .Returns(async (int id) =>
            {
                if (!duringRead)
                    throw new InvalidOperationException("No post-commit read is available.");

                var snapshot = await db.GetBanAsync(id);
                await CommitPardon(snapshot!);
                // The read began before the pardon and returns its stale snapshot.
                return snapshot;
            });
        database.Setup(value => value.AddBanAsync(It.IsAny<BanDef>()))
            .Returns(async (BanDef draft) =>
            {
                var committed = await db.AddBanAsync(draft);
                if (!duringRead)
                    await CommitPardon(committed);
                return committed;
            });
        try
        {
            await RunServerTask(async () =>
            {
                var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                dependencies.RegisterInstance<IServerDbManager>(database.Object);
                dependencies.BuildGraph();
                dependencies.InjectDependencies(manager, oneOff: true);

                var info = new CreateServerBanInfo("Concurrent pardon during creation");
                var session = ServerSession!;
                info.AddUser(session.UserId, session.Name);
                var result = await Bans.CreateHardPacifismBan(info);
                Assert.That(result.Unban, Is.Not.Null);
                Assert.That(Bans.IsHardPacifismBanned(session), Is.False);
                Assert.That(Bans.NextPunishmentExpiration, Is.Null);
                database.Verify(value => value.GetBanAsync(It.IsAny<int>()),
                    duringRead ? Times.Once() : Times.Never());
                Assert.That((await db.GetBanAsync(result.Id!.Value))!.Unban, Is.Not.Null);
            });
        }
        finally
        {
            await Server.WaitPost(() => IoCManager.Instance!.InjectDependencies(manager, oneOff: true));
        }
    }
}
