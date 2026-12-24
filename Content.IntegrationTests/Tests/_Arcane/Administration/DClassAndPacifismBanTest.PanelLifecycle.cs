#nullable enable
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Threading;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Moq;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Timing;
using Ban = Content.Shared.Administration.Ban;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task BanPanelInvalidatesPendingSelectionAndRefreshesExternalChanges()
    {
        var ban = await CreateBan(BanType.HardPacifism, minutes: 1);
        var db = Server.Resolve<IServerDbManager>();
        ImmutableArray<byte> legacy = [41, 42, 43];
        var legacyBan = await db.AddBanAsync(new BanDef(null, BanType.Pacifism, [], [],
            [new ImmutableTypedHwid(legacy, HwidType.Legacy)], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5), [],
            TimeSpan.Zero, "Legacy-only restriction", NoteSeverity.Minor, null, null));
        var timers = new Mock<ITimerManager>();
        Timer? expiryTimer = null;
        CancellationToken expiryCancellation = default;
        timers.Setup(value => value.AddTimer(It.IsAny<Timer>(), It.IsAny<CancellationToken>()))
            .Callback<Timer, CancellationToken>((timer, cancellation) => (expiryTimer, expiryCancellation) = (timer, cancellation));
        var pendingB = new TaskCompletionSource<LocatedPlayerData?>();
        var pendingC = new TaskCompletionSource<LocatedPlayerData?>();
        var locator = new Mock<IPlayerLocator>();
        locator.Setup(value => value.LookupIdByNameOrIdAsync("B", It.IsAny<CancellationToken>())).Returns(pendingB.Task);
        locator.Setup(value => value.LookupIdByNameOrIdAsync("C", It.IsAny<CancellationToken>())).Returns(pendingC.Task);
        BanPanelEui panel = null!;
        await Server.WaitPost(() =>
        {
            panel = OpenPunishmentTestPanel(locator: locator.Object, timers: timers.Object);
            panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null);
        });
        try
        {
            await WaitForPunishmentRows(panel, 1);
            await Server.WaitAssertion(() =>
            {
                var previousExpiration = expiryCancellation;
                panel.ChangePlayer("B");
                Assert.That(previousExpiration.IsCancellationRequested, Is.True);
                Assert.That(((BanPanelEuiState) panel.GetNewState()).ActivePunishments, Is.Empty);
                panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(ban.Id!.Value));
                panel.HandleMessage(new BanPanelEuiStateMsg.CreateBanRequest(new Ban("B", null, false, null, false, 60,
                    "Unresolved player regression", NoteSeverity.Minor, null, null, false) { Type = BanType.Pacifism }));
                locator.Verify(value => value.LookupIdByNameOrIdAsync("B", It.IsAny<CancellationToken>()), Times.Exactly(2));
                panel.ChangePlayer("C");
                pendingC.SetResult(new LocatedPlayerData(new NetUserId(Guid.NewGuid()), null,
                    new ImmutableTypedHwid([51, 52, 53], HwidType.Modern), "C", legacy, [[51, 52, 53]]));
            });
            await WaitForPunishmentRows(panel, 1);
            await Server.WaitAssertion(() =>
            {
                pendingB.SetResult(null);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                var state = (BanPanelEuiState) panel.GetNewState();
                Assert.That(state.PlayerName, Is.EqualTo("C"));
                Assert.That(state.ActivePunishments.Single().Id, Is.EqualTo(legacyBan.Id));
            });
            Assert.That((await db.GetBanAsync(ban.Id!.Value))!.Unban, Is.Null);

            // An offline target has no deadline in the online punishment cache.
            await db.EditBan(legacyBan.Id!.Value, legacyBan.Reason, legacyBan.Severity, DateTime.UtcNow.AddMinutes(-1),
                ServerSession!.UserId.UserId, DateTimeOffset.UtcNow);
            await Server.WaitAssertion(() =>
            {
                Assert.That(expiryTimer, Is.Not.Null);
                expiryTimer!.OnFired();
            });
            await WaitForPunishmentRows(panel, 0);
            Assert.That((await db.GetBanAsync(legacyBan.Id.Value))!.Unban, Is.Null);
            await db.EditBan(legacyBan.Id.Value, legacyBan.Reason, legacyBan.Severity, DateTime.UtcNow.AddMinutes(5),
                ServerSession.UserId.UserId, DateTimeOffset.UtcNow);
            await RunServerTask(() => Bans.OnBanEditedAsync(legacyBan.Id.Value));
            await WaitForPunishmentRows(panel, 1);

            // A pardon from another moderation view must also update an offline HWID-only lookup.
            await Pardon(legacyBan);
            await WaitForPunishmentRows(panel, 0);
            await Server.WaitPost(() => panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null));
            await WaitForPunishmentRows(panel, 1);
            await db.EditBan(ban.Id.Value, ban.Reason, ban.Severity, DateTime.UtcNow.AddMinutes(-1),
                ServerSession!.UserId.UserId, DateTimeOffset.UtcNow);
            await Server.WaitPost(() => Bans.ExpirePunishmentBans(ban.ExpirationTime!.Value));
            await WaitForPunishmentRows(panel, 0);
        }
        finally
        {
            await Server.WaitPost(() => panel.Close());
        }
    }

    [Test]
    public async Task BanPanelContainsAsyncFailuresAndRefreshesAfterConflictingPardon()
    {
        var ban = await CreateBan(BanType.Pacifism);
        var realDb = Server.Resolve<IServerDbManager>();
        var pending = new TaskCompletionSource<List<BanDef>>();
        var pardonRead = new TaskCompletionSource<BanDef?>();
        var database = new Mock<IServerDbManager>();
        var log = new Mock<ISawmill>();
        var timers = new Mock<ITimerManager>();
        Timer? retry = null;
        timers.Setup(value => value.AddTimer(It.IsAny<Timer>(), It.IsAny<CancellationToken>()))
            .Callback<Timer, CancellationToken>((timer, _) => retry = timer);
        var reads = 0;
        var outage = false;
        database.Setup(value => value.GetPunishmentBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), false))
            .Returns(() => outage ? Task.FromException<List<BanDef>>(new InvalidOperationException("Unavailable"))
                : ++reads == 1 ? pending.Task : realDb.GetPunishmentBansAsync(null, ServerSession!.UserId, null, null));
        database.SetupSequence(value => value.GetBanAsync(ban.Id!.Value)).Returns(pardonRead.Task).ReturnsAsync(ban);
        database.Setup(value => value.AddUnbanAsync(It.IsAny<UnbanDef>())).Returns(async (UnbanDef unban) =>
        {
            // Model the other administrator winning the write before this request observes the conflict.
            await realDb.AddUnbanAsync(unban);
            await Bans.OnPunishmentBanPardonedAsync(ban.Id!.Value, ban);
            throw new DbUpdateException("Concurrent pardon regression");
        });
        BanPanelEui panel = null!;
        await Server.WaitPost(() =>
        {
            panel = OpenPunishmentTestPanel(database.Object, log: log.Object, timers: timers.Object);
            panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null);
            pending.SetException(new InvalidOperationException("Refresh failure regression"));
        });
        try
        {
            await Pair.RunTicksSync(3);
            log.Verify(value => value.Error(It.Is<string>(message => message.Contains("refreshing punishment"))), Times.Once);
            await Server.WaitAssertion(() =>
            {
                Assert.That(((BanPanelEuiState) panel.GetNewState()).RestrictionsStatus, Is.EqualTo(PunishmentListStatus.Loading));
                Assert.That(retry, Is.Not.Null, "A failed refresh must not strand the open view.");
                Assert.That(retry!.IsRepeating, Is.False);
                retry.OnFired();
            });
            await WaitForPunishmentRows(panel, 1);
            // The row expires while the authoritative read for this click is pending.
            await Server.WaitPost(() => panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(ban.Id!.Value)));
            await realDb.EditBan(ban.Id!.Value, ban.Reason, ban.Severity, DateTime.UtcNow.AddMinutes(-1),
                ServerSession!.UserId.UserId, DateTimeOffset.UtcNow);
            var expired = await realDb.GetBanAsync(ban.Id.Value);
            await Server.WaitPost(() => pardonRead.SetResult(expired));
            await WaitForPunishmentRows(panel, 0);
            database.Verify(value => value.AddUnbanAsync(It.IsAny<UnbanDef>()), Times.Never);
            await realDb.EditBan(ban.Id.Value, ban.Reason, ban.Severity, DateTime.UtcNow.AddMinutes(5),
                ServerSession.UserId.UserId, DateTimeOffset.UtcNow);
            await RunServerTask(() => Bans.OnBanEditedAsync(ban.Id.Value));
            await WaitForPunishmentRows(panel, 1);
            await Server.WaitPost(() => panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(ban.Id!.Value)));
            await WaitForPunishmentRows(panel, 0);
            await Server.WaitAssertion(() =>
            {
                log.Verify(value => value.Error(It.Is<string>(message => message.Contains("pardoning punishment"))), Times.Once);
                Assert.That(Bans.IsPacifismBanned(ServerSession!), Is.False);
                panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(ban.Id!.Value));
            });
            database.Verify(value => value.AddUnbanAsync(It.IsAny<UnbanDef>()), Times.Once);
            Assert.That((await realDb.GetBanAsync(ban.Id!.Value))!.Unban, Is.Not.Null);
            await Server.WaitAssertion(() =>
            {
                outage = true;
                retry = null;
                panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null);
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    Assert.That(((BanPanelEuiState) panel.GetNewState()).RestrictionsStatus, Is.EqualTo(PunishmentListStatus.Loading));
                    Assert.That(retry, Is.Not.Null);
                    var timer = retry!;
                    retry = null;
                    timer.OnFired();
                }
                Assert.That(retry, Is.Null, "Exhaustion must stop scheduling automatic reads.");
                Assert.That(((BanPanelEuiState) panel.GetNewState()).RestrictionsStatus, Is.EqualTo(PunishmentListStatus.Failed));
                outage = false;
                panel.ChangePlayer(ServerSession.UserId, ServerSession.Name, null, null);
            });
            await WaitForPunishmentRows(panel, 0);
        }
        finally
        {
            await Server.WaitPost(() => panel.Close());
        }
    }

    [Test]
    public async Task BanPanelAllowsOnePunishmentWriteAndReleasesFailedSubmission()
    {
        var db = Server.Resolve<IServerDbManager>();
        var delayed = new TaskCompletionSource();
        var retryWrite = new TaskCompletionSource();
        var failureReported = new TaskCompletionSource();
        var database = new Mock<IServerDbManager>();
        var writes = 0;
        database.Setup(value => value.GetPlayTimes(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        database.Setup(value => value.AddBanAsync(It.IsAny<BanDef>())).Returns(async (BanDef ban) =>
        {
            await (++writes == 1 ? delayed.Task : retryWrite.Task);
            return await db.AddBanAsync(ban);
        });
        var log = new Mock<ISawmill>();
        log.Setup(value => value.Error(It.Is<string>(message => message.Contains("creating a punishment"))))
            .Callback<string>(_ => failureReported.TrySetResult());
        BanPanelEui panel = null!;
        var address = IPAddress.Parse("::ffff:192.0.2.55");
        BanPanelEuiStateMsg.CreateBanRequest Request(uint minutes, NoteSeverity severity, int prefix = 120) =>
            new(new Ban(ServerSession!.Name, (address, prefix), false, null, false, minutes, "Panel submission",
                severity, null, null, false) { Type = BanType.Pacifism });
        var manager = (BanManager) Bans;
        try
        {
            await Server.WaitAssertion(() =>
            {
                panel = OpenPunishmentTestPanel(log: log.Object);
                panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null);
                var deps = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                deps.RegisterInstance<IServerDbManager>(database.Object);
                deps.BuildGraph();
                deps.InjectDependencies(manager, oneOff: true);
                panel.HandleMessage(Request(uint.MaxValue, NoteSeverity.None));
                panel.HandleMessage(Request(60, (NoteSeverity) 99));
                panel.HandleMessage(Request(60, NoteSeverity.Minor, 96));
                Assert.That(writes, Is.Zero);
                panel.HandleMessage(Request(60, NoteSeverity.Minor));
                panel.HandleMessage(Request(60, NoteSeverity.Minor));
                Assert.That(((BanPanelEuiState) panel.GetNewState()).SubmittingBan, Is.True);
                Assert.That(writes, Is.EqualTo(1));
                delayed.SetException(new DbUpdateException("Pre-commit failure"));
            });
            await RunServerTask(() => failureReported.Task);
            await Server.WaitAssertion(() =>
            {
                Assert.That(((BanPanelEuiState) panel.GetNewState()).SubmittingBan, Is.False);
                Assert.That(panel.IsShutDown, Is.False);
                panel.HandleMessage(Request(60, NoteSeverity.Minor));
                // EuiManager uses Closed(), not Shutdown(), when the moderator disconnects.
                panel.Closed();
                retryWrite.SetResult();
            });
            var pendingWrite = true;
            for (var tick = 0; tick < 200 && pendingWrite; tick++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitPost(() => pendingWrite = ((BanPanelEuiState) panel.GetNewState()).SubmittingBan);
            }
            Assert.That(pendingWrite, Is.False);
            Assert.That(panel.IsShutDown, Is.False, "A committed write must not close an already detached view again.");
            Assert.That(writes, Is.EqualTo(2), "Only the administrator's explicit retry should reach storage.");
            var saved = await db.GetPunishmentBansAsync(null, ServerSession!.UserId, null, null);
            Assert.That(saved.Single().Addresses.Single(), Is.EqualTo((address.MapToIPv4(), 24)));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                IoCManager.Instance!.InjectDependencies(manager, oneOff: true);
                delayed.TrySetCanceled();
                retryWrite.TrySetCanceled();
                if (panel is { IsShutDown: false })
                    panel.Close();
            });
        }
    }

    [Test]
    public async Task KnownPardonClearsCacheWithoutAnotherDatabaseRead()
    {
        var ban = await CreateBan(BanType.HardPacifism);
        await Server.Resolve<IServerDbManager>().AddUnbanAsync(new UnbanDef(ban.Id!.Value, null, DateTimeOffset.UtcNow));
        var database = new Mock<IServerDbManager>(MockBehavior.Strict);
        var manager = (BanManager) Bans;
        try
        {
            await RunServerTask(async () =>
            {
                var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                dependencies.RegisterInstance<IServerDbManager>(database.Object);
                dependencies.BuildGraph();
                dependencies.InjectDependencies(manager, oneOff: true);
                await Bans.OnPunishmentBanPardonedAsync(ban.Id.Value, ban);
                await Bans.OnPunishmentBanPardonedAsync(ban.Id.Value, ban);
                Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.False);
                Assert.That(SHasComp<Content.Shared._Arcane.Administration.PunishmentRestrictionComponent>(_body), Is.False);
                database.VerifyNoOtherCalls();
            });
        }
        finally
        {
            await Server.WaitPost(() => IoCManager.Instance!.InjectDependencies(manager, oneOff: true));
        }
    }

    private BanPanelEui OpenPunishmentTestPanel(IServerDbManager? database = null, IPlayerLocator? locator = null, ISawmill? log = null, ITimerManager? timers = null)
    {
        Server.Resolve<IAdminManager>().PromoteHost(ServerSession!);
        var parent = IoCManager.Instance!;
        var dependencies = IDependencyCollection.CreateFrom(parent);
        if (database != null)
            dependencies.RegisterInstance<IServerDbManager>(database);
        if (locator != null)
            dependencies.RegisterInstance<IPlayerLocator>(locator);
        if (timers != null)
            dependencies.RegisterInstance<ITimerManager>(timers);
        if (log != null)
        {
            var logs = new Mock<ILogManager>();
            logs.Setup(value => value.GetSawmill("admin.bans_eui")).Returns(log);
            dependencies.RegisterInstance<ILogManager>(logs.Object);
        }
        dependencies.BuildGraph();
        BanPanelEui panel;
        IoCManager.InitThread(dependencies, replaceExisting: true);
        try
        {
            panel = new BanPanelEui();
        }
        finally
        {
            IoCManager.InitThread(parent, replaceExisting: true);
        }
        Server.Resolve<EuiManager>().OpenEui(panel, ServerSession!);
        return panel;
    }
}
