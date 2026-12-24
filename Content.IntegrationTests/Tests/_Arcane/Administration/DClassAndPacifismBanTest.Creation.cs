#nullable enable
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Database;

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

}
