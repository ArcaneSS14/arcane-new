// Arcane-Start
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261204000100_ArcaneOptionalPatronTier")]
public sealed class ArcaneOptionalPatronTier : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE rmc_patrons ALTER COLUMN tier_id DROP NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_rmc_patrons_tier_id" ON rmc_patrons(tier_id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Refuse to downgrade if it would otherwise discard retained preferences.
        migrationBuilder.Sql("ALTER TABLE rmc_patrons ALTER COLUMN tier_id SET NOT NULL;");
    }
}
// Arcane-End
