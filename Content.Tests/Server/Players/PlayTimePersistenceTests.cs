using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.CCVar;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Serialization.Manager;

namespace Content.Tests.Server.Players;

// Arcane-Start
[TestFixture, NonParallelizable]
public sealed class PlayTimePersistenceTests
{
    private readonly List<string> _files = new();
    private static readonly NetUserId User = new(new Guid("11111111-1111-4111-8111-111111111111"));
    private const string Tracker = "FixtureUnknownTracker";

    [OneTimeSetUp]
    public void SetUpProvider()
    {
#if USE_SYSTEM_SQLITE
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3());
#else
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
#endif
    }

    [TearDown]
    public void CleanUp()
    {
        foreach (var file in _files)
            File.Delete(file);
        _files.Clear();
    }

    private string NewFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"arcane-playtime-{Guid.NewGuid()}.db");
        _files.Add(path);
        return path;
    }

    private static DbContextOptions<SqliteServerDbContext> Options(string path)
    {
        return new DbContextOptionsBuilder<SqliteServerDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False").Options;
    }

    private static ServerDbSqlite CreateDb(string path)
    {
        var cfg = new Mock<IConfigurationManager>();
        cfg.Setup(config => config.GetCVar(CCVars.DatabaseSqliteConcurrency)).Returns(1);
        var options = Options(path);
        return new ServerDbSqlite(() => options, false, cfg.Object, true,
            new Mock<ISawmill>().Object, new Mock<ISerializationManager>().Object, false);
    }

    private static PlayTimeWrite Contribution(Guid id, long sequence, double seconds, string tracker = Tracker)
    {
        return new PlayTimeWrite(User, tracker, id, PlayTimeWriteKind.Contribution, sequence, TimeSpan.FromSeconds(seconds));
    }

    private static PlayTimeWrite Administration(PlayTimeWriteKind kind, double seconds)
    {
        return new PlayTimeWrite(User, Tracker, Guid.NewGuid(), kind, 0, TimeSpan.FromSeconds(seconds));
    }

    private static async Task AssertTotal(ServerDbBase db, double seconds)
    {
        var times = await db.GetPlayTimes(User.UserId, CancellationToken.None);
        Assert.That(times.Single(time => time.Tracker == Tracker).TimeSpent, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [Test]
    public async Task TwoWritersAddIndependentContributionsAndDeduplicateRetries()
    {
        var path = NewFile();
        var first = CreateDb(path);
        var second = CreateDb(path);
        await first.ApplyPlayTimeWrites([Administration(PlayTimeWriteKind.Set, 100)]);
        var oldContribution = Contribution(Guid.NewGuid(), 1, 10);
        var newContribution = Contribution(Guid.NewGuid(), 1, 20);
        await Task.WhenAll(
            Task.Run(() => first.ApplyPlayTimeWrites([oldContribution])),
            Task.Run(() => second.ApplyPlayTimeWrites([newContribution])));
        await AssertTotal(first, 130);
        await first.ApplyPlayTimeWrites([oldContribution]);
        await second.ApplyPlayTimeWrites([newContribution]);
        await AssertTotal(CreateDb(path), 130);
    }

    [Test]
    public async Task OutOfOrderSnapshotsIgnoreOlderSequencesAndRejectConflictsAtomically()
    {
        var path = NewFile();
        var db = CreateDb(path);
        var stream = Guid.NewGuid();
        var newest = Contribution(stream, 2, 20);
        await db.ApplyPlayTimeWrites([newest]);
        await db.ApplyPlayTimeWrites([Contribution(stream, 1, 10), newest]);
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.ApplyPlayTimeWrites([Contribution(stream, 2, 21)]));
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.ApplyPlayTimeWrites([Contribution(stream, 3, 19)]));
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.ApplyPlayTimeWrites([newest with { User = new NetUserId(Guid.NewGuid()) }]));
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.ApplyPlayTimeWrites([newest with { Kind = PlayTimeWriteKind.Add, Sequence = 0 }]));
        Assert.ThrowsAsync<ArgumentException>(async () =>
            await db.ApplyPlayTimeWrites([Contribution(stream, 3, -1)]));

        var rolledBack = Contribution(Guid.NewGuid(), 1, 30, "FixtureBeforeConflict");
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await db.ApplyPlayTimeWrites([rolledBack, Contribution(stream, 2, 21)]));
        await AssertTotal(db, 20);
        var times = await db.GetPlayTimes(User.UserId, CancellationToken.None);
        Assert.That(times.Select(time => time.Tracker), Does.Not.Contain(rolledBack.Tracker));
        await using var context = new SqliteServerDbContext(Options(path));
        Assert.That(await context.PlayTimeReceipts.AnyAsync(receipt => receipt.OperationId == rolledBack.OperationId), Is.False);
    }

    [Test]
    public async Task SignedAddAndSetFollowCommitOrderWhileLaterGameTimeStillAccrues()
    {
        var db = CreateDb(NewFile());
        var stream = Guid.NewGuid();
        var signedAdd = Administration(PlayTimeWriteKind.Add, -15);
        var set = Administration(PlayTimeWriteKind.Set, 50);
        await db.ApplyPlayTimeWrites([Administration(PlayTimeWriteKind.Set, 100)]);
        await db.ApplyPlayTimeWrites([Contribution(stream, 1, 10)]);
        await db.ApplyPlayTimeWrites([signedAdd]);
        await AssertTotal(db, 95);
        await db.ApplyPlayTimeWrites([set]);
        await db.ApplyPlayTimeWrites([Contribution(stream, 2, 15)]);
        await AssertTotal(db, 55);
        await db.ApplyPlayTimeWrites([signedAdd, set, Contribution(stream, 1, 10)]);
        await AssertTotal(db, 55);

        var fractional = new PlayTimeWrite(User, "FractionalFixture", Guid.NewGuid(), PlayTimeWriteKind.Contribution, 1, TimeSpan.FromTicks(9));
        await db.ApplyPlayTimeWrites([fractional, fractional with { Sequence = 2, Value = TimeSpan.FromTicks(19) }]);
        var times = await db.GetPlayTimes(User.UserId, CancellationToken.None);
        Assert.That(times.Single(time => time.Tracker == fractional.Tracker).TimeSpent, Is.EqualTo(TimeSpan.FromTicks(19)));
    }

    [Test]
    public async Task UpgradeAndRestoreKeepExistingTotalsAndReceiptHistoryTogether()
    {
        var path = NewFile();
        await using (var legacy = new SqliteServerDbContext(Options(path)))
        {
            await legacy.GetService<IMigrator>().MigrateAsync("20261125020000_ArcaneSharedJobTitles");
            legacy.PlayTime.Add(new PlayTime { PlayerId = User.UserId, Tracker = Tracker, TimeSpent = TimeSpan.FromSeconds(100) });
            await legacy.SaveChangesAsync();
        }
        var db = CreateDb(path);
        await AssertTotal(db, 100);
        var contribution = Contribution(Guid.NewGuid(), 1, 10);
        await db.ApplyPlayTimeWrites([contribution]);
        await AssertTotal(CreateDb(path), 110);
        var restoredPath = NewFile();
        File.Copy(path, restoredPath);
        var restored = CreateDb(restoredPath);
        await restored.ApplyPlayTimeWrites([contribution]);
        await AssertTotal(restored, 110);
        await restored.ApplyPlayTimeWrites([contribution with { Sequence = 2, Value = TimeSpan.FromSeconds(20) }]);
        await AssertTotal(restored, 120);
    }
}
// Arcane-End
