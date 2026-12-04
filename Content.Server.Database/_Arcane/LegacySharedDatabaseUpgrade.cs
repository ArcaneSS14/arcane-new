// Arcane-Start
using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Content.Server.Database;

/// <summary>
/// Preserves the old Arcane schema while applying the new server's migration history.
/// The old server must be stopped for this one-time transition.
/// </summary>
public static class LegacySharedDatabaseUpgrade
{
    private const string LegacyMigration = "20261011201409_Achievements";
    private const string PortMigration = "20261116000000_ArcaneJobAlternateTitles";

    public static async Task UpgradeAsync(PostgresServerDbContext context, bool allowLegacyUpgrade)
    {
        if (!await context.Database.CanConnectAsync())
            return;

        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet();
        if (!applied.Contains(LegacyMigration) || applied.Contains(PortMigration))
            return;

        if (!allowLegacyUpgrade)
            throw new InvalidOperationException(
                "Legacy Arcane PostgreSQL detected. Ordinary server startup cannot migrate it. " +
                "Restore the dump into a separate database and start the new server in isolation with database.arcane_allow_legacy_upgrade enabled.");

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await context.Database.ExecuteSqlRawAsync("SET LOCAL application_name = 'arcane-shared-db-upgrade';");
        await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(26727620261125);");

        // Recheck after obtaining the migration lock so a concurrent new startup can safely return.
        applied = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet();
        if (applied.Contains(PortMigration))
            return;

        var connection = context.Database.GetDbConnection();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = """
                SELECT count(*) FROM pg_stat_activity
                WHERE datname = current_database() AND pid <> pg_backend_pid()
                    AND backend_type = 'client backend'
                    AND application_name <> 'arcane-shared-db-upgrade';
                """;
            if (Convert.ToInt64(await command.ExecuteScalarAsync()) != 0)
                throw new InvalidOperationException("Stop the other database clients before the old Arcane schema transition.");
        }

        await context.Database.ExecuteSqlRawAsync(ReadSql("LegacySharedDatabasePrepare.sql"));

        var migrator = context.GetService<IMigrator>();
        var previous = Migration.InitialDatabase;
        foreach (var migration in context.Database.GetMigrations())
        {
            if (!applied.Contains(migration))
            {
                var sql = migrator.GenerateScript(previous, migration, MigrationsSqlGenerationOptions.NoTransactions);
                await context.Database.ExecuteSqlRawAsync(sql);
            }

            previous = migration;
            if (migration == PortMigration)
                break;
        }

        await context.Database.ExecuteSqlRawAsync(ReadSql("LegacySharedDatabaseRestore.sql"));
        await transaction.CommitAsync();
    }

    private static string ReadSql(string name)
    {
        using var stream = typeof(LegacySharedDatabaseUpgrade).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing database transition resource {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
// Arcane-End
