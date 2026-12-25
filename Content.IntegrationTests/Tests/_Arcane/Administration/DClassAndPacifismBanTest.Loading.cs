#nullable enable
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Threading;
using Content.Client.Players.PlayTimeTracking;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;
using Content.Shared.Players;
using Content.Shared.Roles;
using Moq;
using Robust.Shared.Enums;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task CombinedLoginKeepsWireListsSmallAndRestartSkipsUnchangedSessions()
    {
        var database = new Mock<IServerDbManager>();
        var network = new Mock<INetManager>();
        var messages = new List<MsgRoleBans>();
        var log = new Mock<ISawmill>();
        var logs = new Mock<ILogManager>();
        logs.Setup(value => value.GetSawmill(It.IsAny<string>())).Returns(log.Object);
        List<BanDef> snapshot = [];
        database.Setup(value => value.GetBanExemption(It.IsAny<NetUserId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerBanExemptFlags.All);
        database.Setup(value => value.GetActiveRoleAndPunishmentBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => snapshot);
        network.Setup(value => value.ServerSendMessage(It.IsAny<NetMessage>(), It.IsAny<INetChannel>()))
            .Callback<NetMessage, INetChannel>((message, _) => messages.Add((MsgRoleBans) message));

        var manager = new BanManager();
        var users = new UserDbDataManager();
        var loaded = false;
        await Server.WaitPost(() =>
        {
            var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
            dependencies.RegisterInstance<IServerDbManager>(database.Object);
            dependencies.RegisterInstance<INetManager>(network.Object);
            dependencies.RegisterInstance<ILogManager>(logs.Object);
            dependencies.RegisterInstance<UserDbDataManager>(users);
            dependencies.BuildGraph();
            dependencies.InjectDependencies(manager, oneOff: true);
            dependencies.InjectDependencies(users, oneOff: true);
            manager.PostInject();
            ((IPostInjectInit) users).PostInject();
            manager.Initialize();
        });
        var globalChanges = 0;
        manager.PunishmentBansChanged += _ => globalChanges++;
        try
        {
            foreach (var type in new BanType?[] { BanType.DClass, BanType.HardPacifism, null })
            {
                MsgRoleBans message = null!;
                await RunServerTask(async () =>
                {
                    var session = ServerSession!;
                    BanDef Row(int id, BanType kind, ImmutableArray<BanRoleDef>? roles = null) => new(id, kind,
                        [session.UserId], [], [], DateTimeOffset.UtcNow, null, [], TimeSpan.Zero,
                        "Combined login regression", NoteSeverity.Minor, null, null, roles: roles);
                    snapshot = [Row(901, BanType.Role,
                        [new(BanManager.DbTypeJob, "Captain"), new(BanManager.DbTypeJob, "DClass"), new(BanManager.DbTypeAntag, "Traitor")])];
                    if (type is { } kind)
                        snapshot.Add(Row(902, kind));
                    var probe = SEntMan.System<PunishmentDisarmProbeSystem>();
                    probe.ObservePunishmentsFor = session;
                    probe.PunishmentChanges = 0;
                    messages.Clear();
                    users.ClientConnected(session);
                    loaded = true;
                    await users.WaitLoadComplete(session);
                    Assert.That(probe.PunishmentChanges, Is.EqualTo(type == null ? 0 : 1));
                    message = messages.Single();
                    Assert.That(message.AntagBans.Select(id => id.Id), Is.EquivalentTo(new[] { "Traitor" }));
                    var jobs = new HashSet<string> { "Captain", "DClass" };
                    if (type == BanType.HardPacifism)
                        jobs.UnionWith(manager.HardPacifismBannedJobs.Select(id => id.Id));
                    Assert.That(message.JobBans.Select(id => id.Id), Is.EquivalentTo(jobs));
                    Assert.That(message.DClassRestricted, Is.EqualTo(type == BanType.DClass));
                    Assert.That(message.HardPacifismRestricted, Is.EqualTo(type == BanType.HardPacifism));
                    if (type != null)
                    {
                        Assert.That(manager.GetAntagBans(session.UserId), Has.Count.EqualTo(SProtoMan.EnumeratePrototypes<AntagPrototype>().Count()));
                        Assert.That(manager.IsRoleBanned(session, new ProtoId<AntagPrototype>("Traitor")), Is.True);
                    }
                    if (type == BanType.DClass)
                    {
                        Assert.That(manager.GetJobBans(session.UserId), Has.Count.EqualTo(SProtoMan.EnumeratePrototypes<JobPrototype>().Count() - 1));
                        Assert.That(manager.GetRoleBans(session.UserId), Does.Not.Contain(new BanRoleDef(BanManager.DbTypeJob, "DClass")));
                        Assert.That(manager.IsRoleBanned(session, DClassJob), Is.False);
                        database.Setup(value => value.GetBanAsync(902)).ThrowsAsync(new InvalidOperationException("Read failure"));
                        Assert.ThrowsAsync<InvalidOperationException>(async () =>
                            await manager.TryEditPunishmentBanAsync(902, "Failed edit", NoteSeverity.Minor,
                                DateTimeOffset.UtcNow.AddMinutes(-1), session.UserId.UserId, DateTimeOffset.UtcNow,
                                () => true));
                        Assert.That(manager.IsDClassBanned(session), Is.True);
                        database.Verify(value => value.GetBanAsync(902), Times.Once);
                        database.Verify(value => value.EditBan(902, It.IsAny<string>(), It.IsAny<NoteSeverity>(),
                            It.IsAny<DateTimeOffset?>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()), Times.Never);

                        var pendingRead = new TaskCompletionSource<BanDef?>();
                        database.SetupSequence(value => value.GetBanAsync(902))
                            .Returns(pendingRead.Task)
                            .ReturnsAsync(snapshot[1])
                            .ThrowsAsync(new InvalidOperationException("Post-commit read unavailable"));
                        database.Setup(value => value.EditBan(902, "Second edit", NoteSeverity.Minor, null,
                                session.UserId.UserId, It.IsAny<DateTimeOffset>()))
                            .Returns(Task.CompletedTask);
                        var denied = manager.TryEditPunishmentBanAsync(902, "Denied edit", NoteSeverity.Minor,
                            null, session.UserId.UserId, DateTimeOffset.UtcNow, () => false);
                        var accepted = manager.TryEditPunishmentBanAsync(902, "Second edit", NoteSeverity.Minor,
                            null, session.UserId.UserId, DateTimeOffset.UtcNow, () => true);
                        Assert.That(denied.IsCompleted, Is.False);
                        Assert.That(accepted.IsCompleted, Is.False);
                        pendingRead.SetResult(snapshot[1]);
                        Assert.That(await denied, Is.False);
                        Assert.That(await accepted, Is.True);
                        Assert.That(manager.GetHighestActivePunishmentBan(session)!.Reason, Is.EqualTo("Second edit"));
                        database.Verify(value => value.EditBan(902, It.IsAny<string>(), It.IsAny<NoteSeverity>(),
                            It.IsAny<DateTimeOffset?>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()), Times.Once);
                        Assert.That(globalChanges, Is.EqualTo(1));
                        globalChanges = 0;
                    }
                    messages.Clear();
                    var changes = probe.PunishmentChanges;
                    manager.Restart();
                    Assert.That(messages, Is.Empty);
                    Assert.That(probe.PunishmentChanges, Is.EqualTo(changes));
                    Assert.That(globalChanges, Is.Zero);
                    Server.Resolve<INetManager>().ServerSendMessage(message, session.Channel);
                });
                await Pair.RunUntilSynced();
                await Client.WaitAssertion(() =>
                {
                    var requirements = Client.Resolve<JobRequirementsManager>();
                    ProtoId<AntagPrototype> traitor = "Traitor";
                    Assert.That(requirements.IsDClassRestricted, Is.EqualTo(type == BanType.DClass));
                    Assert.That(requirements.IsHardPacifismRestricted, Is.EqualTo(type == BanType.HardPacifism));
                    Assert.That(requirements.IsAllowed(CProtoMan.Index(traitor), null, out _), Is.False);
                    if (type != null)
                        Assert.That(CProtoMan.EnumeratePrototypes<AntagPrototype>().All(antag => !requirements.IsAllowed(antag, null, out _)), Is.True);
                    if (type == BanType.DClass)
                    {
                        Assert.That(requirements.IsAllowed(CProtoMan.Index(DClassJob), null, out _), Is.True);
                        Assert.That(requirements.IsAllowed(CProtoMan.Index(PassengerJob), null, out _), Is.False);
                    }
                });
                await Server.WaitPost(() =>
                {
                    users.ClientDisconnected(ServerSession!);
                    loaded = false;
                });
            }
            database.Verify(value => value.GetActiveRoleAndPunishmentBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
            database.Verify(value => value.GetBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), It.IsAny<bool>(), It.IsAny<BanType>()), Times.Never);
            database.Verify(value => value.GetPunishmentBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), It.IsAny<bool>()), Times.Never);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (loaded)
                    users.ClientDisconnected(ServerSession!);
                SEntMan.System<PunishmentDisarmProbeSystem>().ObservePunishmentsFor = null;
                Bans.SendRoleBans(ServerSession!);
            });
        }
    }

    [Test]
    public async Task DatabaseNotificationsIgnoreRoleAndPunishmentBans()
    {
        var db = Server.Resolve<IServerDbManager>();
        var database = new Mock<IServerDbManager>();
        var rows = new Dictionary<int, BanDef>();
        var reads = new List<int>();
        database.Setup(value => value.GetBanAsync(It.IsAny<int>())).ReturnsAsync((int id) =>
        {
            reads.Add(id);
            return rows[id];
        });
        try
        {
            await Server.WaitPost(() =>
            {
                var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                dependencies.RegisterInstance<IServerDbManager>(database.Object);
                dependencies.BuildGraph();
                dependencies.InjectDependencies((BanManager) Bans, oneOff: true);
                foreach (var type in new[] { BanType.Role, BanType.DClass, BanType.Pacifism, BanType.HardPacifism })
                {
                    var id = 1000 + (int) type;
                    rows[id] = new BanDef(id, type, [ServerSession!.UserId], [], [], DateTimeOffset.UtcNow,
                        null, [], TimeSpan.Zero, "Non-server notification", NoteSeverity.Minor, null, null,
                        roles: type == BanType.Role ? [new(BanManager.DbTypeJob, "Captain")] : null);
                    db.InjectTestNotification(new DatabaseNotification
                    {
                        Channel = BanManager.BanNotificationChannel,
                        Payload = $"{{\"ban_id\":{id}}}",
                    });
                }
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(reads, Is.EquivalentTo(rows.Keys));
                Assert.That(ServerSession!.Status, Is.Not.EqualTo(SessionStatus.Disconnected));
            });
        }
        finally
        {
            await Server.WaitPost(() => IoCManager.Instance!.InjectDependencies((BanManager) Bans, oneOff: true));
        }
    }
}
