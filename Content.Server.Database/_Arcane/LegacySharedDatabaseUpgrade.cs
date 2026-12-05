// Arcane-Start
using System;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Content.Server.Database;

/// <summary>
/// Preserves the old Arcane schema while applying the new server's migration history.
/// Keep the restored database isolated from both servers until this transition commits.
/// </summary>
public static class LegacySharedDatabaseUpgrade
{
    private const string LegacyMigration = "20261011201409_Achievements";
    private const string PortMigration = "20261116000000_ArcaneJobAlternateTitles";
    private const string TransitionCompleteMigration = "20261204000100_ArcaneOptionalPatronTier";
    private const string MissingLegacyDatabase =
        "The legacy Arcane upgrade requires an existing restored PostgreSQL database with recognized legacy migration history.";

    public static async Task MigrateAsync(PostgresServerDbContext context, bool allowLegacyUpgrade)
    {
        // Distinguish a missing database from a bad connection. Never proceed to ordinary
        // migration after an unsuccessful attempt to read an existing database's history.
        try
        {
            await context.Database.OpenConnectionAsync();
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            if (allowLegacyUpgrade)
                throw new InvalidOperationException(MissingLegacyDatabase, exception);

            await context.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await context.Database.OpenConnectionAsync();
        }

        try
        {
            var migrations = context.Database.GetMigrations().ToArray();
            var applied = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet();
            if (allowLegacyUpgrade && !applied.Contains(LegacyMigration))
                throw new InvalidOperationException(MissingLegacyDatabase);

            if (!applied.Contains(LegacyMigration) || applied.Contains(TransitionCompleteMigration))
            {
                await context.Database.MigrateAsync();
                return;
            }

            if (migrations.All(applied.Contains))
                return;

            if (!allowLegacyUpgrade)
                throw new InvalidOperationException(
                    "Legacy Arcane PostgreSQL detected. Ordinary server startup cannot migrate it. " +
                    "Restore the dump into a separate database and start the new server in isolation with database.arcane_allow_legacy_upgrade enabled.");

            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await context.Database.ExecuteSqlRawAsync("SET LOCAL application_name = 'arcane-shared-db-upgrade'; SET LOCAL lock_timeout = '5s';");
            await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(26727620261125);");

            // A second new startup may have completed the transition while we waited.
            applied = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet();
            if (migrations.All(applied.Contains))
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

            // A deployment interrupted after the old two-phase transition may have
            // this marker without its subsequent compatibility migrations.
            var restoreLegacy = !applied.Contains(PortMigration);
            if (restoreLegacy)
            {
                await ExecuteMigrationSqlAsync(connection, transaction.GetDbTransaction(), ReadSql("LegacySharedDatabasePrepare.sql"));
                await ExecuteMigrationSqlAsync(connection, transaction.GetDbTransaction(),
                    "SET LOCAL arcane.upgrading_native_legacy_voices = 'on'");
            }

            var migrator = context.GetService<IMigrator>();
            var previous = Migration.InitialDatabase;
            foreach (var migration in migrations)
            {
                if (!applied.Contains(migration))
                {
                    var sql = migrator.GenerateScript(previous, migration, MigrationsSqlGenerationOptions.NoTransactions);
                    await ExecuteMigrationSqlAsync(connection, transaction.GetDbTransaction(), sql);
                }

                previous = migration;
                if (restoreLegacy && migration == PortMigration)
                    await ExecuteMigrationSqlAsync(connection, transaction.GetDbTransaction(), ReadSql("LegacySharedDatabaseRestore.sql"));
            }

            var completed = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet();
            if (!completed.Contains(TransitionCompleteMigration) || !migrations.All(completed.Contains))
                throw new InvalidOperationException("The legacy Arcane transition did not apply all required database migrations.");

            await transaction.CommitAsync();
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private static async Task ExecuteMigrationSqlAsync(DbConnection connection, DbTransaction transaction, string sql)
    {
        // Generated SQL can contain JSON literals. Execute it verbatim instead of
        // passing it through EF's composite-format placeholder parser.
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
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
