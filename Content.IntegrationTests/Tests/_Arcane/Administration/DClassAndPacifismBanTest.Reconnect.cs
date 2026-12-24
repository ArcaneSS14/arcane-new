#nullable enable
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Threading;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;
using Moq;
using Robust.Client;
using Robust.Shared.Enums;
using Robust.Shared.IoC;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    private static PoolSettings ReconnectSettings => new() { Connected = true, InLobby = true, Dirty = true };

    [Test]
    [PairConfig(nameof(ReconnectSettings))]
    public async Task ReconnectWaitsForPunishmentsBeforeReturningControlOfExistingBody()
    {
        await OverrideCVar(Side.Server, GoobCVars.QueueEnabled, false);
        var ban = await CreateBan(BanType.HardPacifism);
        var previous = ServerSession!;
        var name = previous.Name;
        var realDb = Server.Resolve<IServerDbManager>();
        var database = new Mock<IServerDbManager>();
        var load = new TaskCompletionSource<List<BanDef>>();
        database.Setup(value => value.GetBanExemption(It.IsAny<NetUserId>(), It.IsAny<CancellationToken>()))
            .Returns((NetUserId user, CancellationToken cancel) => realDb.GetBanExemption(user, cancel));
        database.Setup(value => value.GetBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), false, BanType.Role))
            .Returns((IPAddress? address, NetUserId? user, ImmutableArray<byte>? legacy,
                ImmutableArray<ImmutableArray<byte>>? modern, bool includeUnbanned, BanType type) =>
                realDb.GetBansAsync(address, user, legacy, modern, includeUnbanned, type));
        database.Setup(value => value.GetPunishmentBansAsync(It.IsAny<IPAddress?>(), It.IsAny<NetUserId?>(),
                It.IsAny<ImmutableArray<byte>?>(), It.IsAny<ImmutableArray<ImmutableArray<byte>>?>(), false))
            .Returns(load.Task);
        var manager = (BanManager) Bans;
        ICommonSession? current = null;
        try
        {
            await Server.WaitPost(() =>
            {
                var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                dependencies.RegisterInstance<IServerDbManager>(database.Object);
                dependencies.BuildGraph();
                dependencies.InjectDependencies(manager, oneOff: true);
            });
            await Client.WaitPost(() => Client.Resolve<IClientNetManager>().ClientDisconnect("Punishment reconnect regression"));
            for (var tick = 0; tick < 200 && previous.Status != SessionStatus.Disconnected; tick++)
                await Pair.ReallyBeIdle(2);
            Assert.That(previous.Status, Is.EqualTo(SessionStatus.Disconnected));
            await Client.WaitPost(() =>
            {
                var client = Client.Resolve<IBaseClient>();
                var previousName = client.PlayerNameOverride;
                client.PlayerNameOverride = name;
                try
                {
                    client.ConnectToServer("localhost", 0);
                }
                finally
                {
                    client.PlayerNameOverride = previousName;
                }
            });
            for (var tick = 0; tick < 200; tick++)
            {
                await Pair.ReallyBeIdle(2);
                await Server.WaitPost(() => current = Server.PlayerMan.Sessions.FirstOrDefault(session =>
                    session.UserId == previous.UserId && session != previous && session.Status == SessionStatus.InGame));
                if (current != null)
                    break;
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(current, Is.Not.Null);
                Assert.That(Server.Resolve<UserDbDataManager>().IsLoadComplete(current!), Is.False);
                Assert.That(current!.AttachedEntity, Is.Null, "A retained mind must not bypass the pending punishment lookup.");
                load.SetResult([ban]);
            });
            for (var tick = 0; tick < 200 && current!.AttachedEntity == null; tick++)
                await Pair.ReallyBeIdle(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(current!.AttachedEntity, Is.EqualTo(_body));
                Assert.That(Server.Resolve<UserDbDataManager>().IsLoadComplete(current), Is.True);
                AssertHardRestrictions(_body);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                IoCManager.Instance!.InjectDependencies(manager, oneOff: true);
                load.TrySetResult([ban]);
            });
            await Pair.ReallyBeIdle(5);
        }
    }
}
