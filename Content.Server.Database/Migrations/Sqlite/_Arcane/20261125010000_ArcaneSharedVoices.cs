// Arcane-Start
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Sqlite;

[DbContext(typeof(SqliteServerDbContext))]
[Migration("20261125010000_ArcaneSharedVoices")]
public sealed class ArcaneSharedVoices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "sound_voice", table: "profile", type: "TEXT", nullable: true);
        migrationBuilder.Sql("UPDATE profile SET sound_voice = voice;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The previous SQL-only migration has no target model for an EF table rebuild.
        migrationBuilder.Sql("""
            UPDATE profile SET voice = sound_voice;
            ALTER TABLE profile DROP COLUMN sound_voice;
            """);
    }
}
// Arcane-End
