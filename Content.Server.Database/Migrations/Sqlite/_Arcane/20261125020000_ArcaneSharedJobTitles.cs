// Arcane-Start
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Sqlite;

[DbContext(typeof(SqliteServerDbContext))]
[Migration("20261125020000_ArcaneSharedJobTitles")]
public sealed class ArcaneSharedJobTitles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS dbjob_alternate_title (
                dbjob_alternate_title_id INTEGER NOT NULL CONSTRAINT "PK_dbjob_alternate_title" PRIMARY KEY AUTOINCREMENT,
                profile_id INTEGER NOT NULL,
                role_name TEXT NOT NULL,
                alternate_title TEXT NOT NULL,
                CONSTRAINT "FK_dbjob_alternate_title_profile_profile_id"
                    FOREIGN KEY (profile_id) REFERENCES profile(profile_id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_dbjob_alternate_title_profile_id_role_name"
                ON dbjob_alternate_title(profile_id, role_name);
            INSERT INTO dbjob_alternate_title (profile_id, role_name, alternate_title)
            SELECT profile.profile_id, title.key, title.value FROM profile,
                json_each(COALESCE(NULLIF(profile.job_alternate_titles, ''), '{}')) AS title
            WHERE NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                WHERE "MigrationId" = '20261011201409_Achievements')
                AND NOT EXISTS (SELECT 1 FROM dbjob_alternate_title AS stored
                    WHERE stored.profile_id = profile.profile_id AND stored.role_name = title.key);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE profile SET job_alternate_titles = (
                SELECT json_group_object(role_name, alternate_title) FROM dbjob_alternate_title AS title
                WHERE title.profile_id = profile.profile_id AND NOT EXISTS (
                    SELECT 1 FROM dbjob_alternate_title AS newer
                    WHERE newer.profile_id = title.profile_id AND newer.role_name = title.role_name
                        AND newer.dbjob_alternate_title_id > title.dbjob_alternate_title_id));
            DROP TABLE dbjob_alternate_title;
            """);
    }
}
// Arcane-End
