#nullable enable
using System.Collections.Immutable;
using System.Data.Common;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Serialization.Manager;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed class PunishmentBanDatabaseTest : RobustUnitTest
{
    protected override Assembly[] GetContentAssemblies() => [typeof(CCVars).Assembly];

    [Test]
    public async Task LoginLookupSplitsRoleAndPunishmentRelationsWithoutExemptionsAndPreservesHistory()
    {
        var dependencies = IoCManager.Instance!;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var capture = new QueryCapture();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).AddInterceptors(capture).Options;
        var db = new ServerDbSqlite(() => options, true, dependencies.Resolve<IConfigurationManager>(), true,
            dependencies.Resolve<ILogManager>().GetSawmill("db.ops"), dependencies.Resolve<ISerializationManager>(), true);
        try
        {
            var user = new NetUserId(Guid.NewGuid());
            var modern = new ImmutableTypedHwid([21, 22, 23], HwidType.Modern);
            var legacy = new ImmutableTypedHwid([31, 32, 33], HwidType.Legacy);
            BanDef Ban(BanType type, bool expired = false) => new(null, type, [user],
                [(IPAddress.Parse("192.0.2.0"), 24), (IPAddress.Parse("2001:db8:14::"), 64),
                    (IPAddress.Parse("2001:db8:40:1a80::"), 57), (IPAddress.Parse("2001:db8:41::"), 63)],
                [modern, legacy],
                DateTimeOffset.UtcNow.AddMinutes(-2), expired ? DateTimeOffset.UtcNow.AddMinutes(-1) : null,
                [], TimeSpan.Zero, "Lookup regression", NoteSeverity.Minor, null, null,
                roles: type == BanType.Role ? ImmutableArray.Create(new BanRoleDef("Job", "Captain"), new BanRoleDef("Antag", "Traitor")) : null);
            var active = new List<BanDef>();
            foreach (var type in new[] { BanType.Role, BanType.DClass, BanType.Pacifism, BanType.HardPacifism })
                active.Add(await db.AddBanAsync(Ban(type)));
            var expired = await db.AddBanAsync(Ban(BanType.Pacifism, expired: true));
            var pardoned = await db.AddBanAsync(Ban(BanType.HardPacifism));
            await db.AddUnbanAsync(new UnbanDef(pardoned.Id!.Value, null, DateTimeOffset.UtcNow));
            await db.AddBanAsync(Ban(BanType.Server));

            async Task Check(IPAddress? address, NetUserId? id, ImmutableArray<byte>? hwid,
                ImmutableArray<ImmutableArray<byte>>? modernIds, bool matches = true)
            {
                capture.Commands.Clear();
                capture.SawTrackedEntities = false;
                var bans = await db.GetActiveRoleAndPunishmentBansAsync(address, id, hwid, modernIds);
                var expected = matches ? active.Select(ban => ban.Id) : Enumerable.Empty<int?>();
                Assert.That(bans.Select(ban => ban.Id), Is.EquivalentTo(expected));
                Assert.That(capture.Commands, Has.Count.EqualTo(matches ? 6 : 1), "One lookup must split its collections instead of joining their Cartesian product.");
                Assert.That(capture.SawTrackedEntities, Is.False);
                var sql = string.Join('\n', capture.Commands);
                Assert.That(sql, Does.Not.Contain("server_ban_exemption").And.Not.Contain("FROM \"player\""));
                if (matches)
                    Assert.That(bans.Single(ban => ban.Type == BanType.Role).Roles, Is.EquivalentTo(active[0].Roles!.Value));
            }
            await Check(null, user, null, null);
            await Check(null, user, null, default(ImmutableArray<ImmutableArray<byte>>));
            await Check(null, null, legacy.Hwid, null);
            await Check(null, null, null, [modern.Hwid]);
            // Multiple identifiers for the same ban must still return one record per ban.
            await Check(IPAddress.Parse("192.0.2.42"), user, legacy.Hwid, [modern.Hwid]);

            foreach (var (value, matches) in new (string, bool)[]
            {
                ("192.0.2.42", true), ("192.0.3.42", false), ("::ffff:192.0.2.42", true),
                ("::ffff:192.0.3.42", false), ("2001:db8:14::42", true),
                ("2001:db8:40:1aff::42", true), ("2001:db8:40:1a02::42", false),
                ("2001:db8:41:1::42", true), ("2001:db8:41:2::42", false),
            })
            {
                var address = IPAddress.Parse(value);
                await Check(address, null, null, null, matches);
                foreach (var ban in active)
                    Assert.That(BanMatcher.BanMatches(ban, new BanMatcher.PlayerInfo { Address = address }),
                        Is.EqualTo(matches), $"Live matcher disagrees with SQLite for {value}.");
            }
            var history = await db.GetPunishmentBansAsync(null, user, null, null, includeUnbanned: true);
            Assert.That(history, Has.Count.EqualTo(5));
            Assert.That(history.Single(ban => ban.Id == pardoned.Id).Unban, Is.Not.Null);
            Assert.That(history.Any(ban => ban.Id == expired.Id), Is.True);
            await using var context = new SqliteServerDbContext(options);
            Assert.That(await context.Ban.CountAsync(), Is.EqualTo(7), "Expiry and pardon must never delete stored bans.");
            Assert.That(context.Database.HasPendingModelChanges(), Is.False, "Punishments must not change the database schema.");
            capture.Commands.Clear();
            var punishments = await db.GetPunishmentBansAsync(null, user, null, null);
            Assert.That(punishments.Select(ban => ban.Type), Is.EquivalentTo(new[] { BanType.DClass, BanType.Pacifism, BanType.HardPacifism }));
            Assert.That(capture.Commands, Has.Count.EqualTo(5));
            Assert.That(string.Join('\n', capture.Commands), Does.Not.Contain("ban_role"));
            capture.Commands.Clear();
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.CatchAsync<OperationCanceledException>(async () =>
                await db.GetActiveRoleAndPunishmentBansAsync(null, user, null, null, cancel.Token));
            Assert.That(capture.Commands, Is.Empty);
        }
        finally
        {
            db.Shutdown();
        }
    }

    private sealed class QueryCapture : DbCommandInterceptor
    {
        public readonly List<string> Commands = [];
        public bool SawTrackedEntities;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            SawTrackedEntities |= eventData.Context?.ChangeTracker.Entries().Any() == true;
            return ValueTask.FromResult(result);
        }
    }
}
