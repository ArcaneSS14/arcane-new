// Arcane-Start
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261204000000_ArcaneLegacyVoiceNotNull")]
public sealed class ArcaneLegacyVoiceNotNull : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($$"""
            DO $migration$
            BEGIN
                -- On a fresh new-only database, voice is not a legacy projection.
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    RETURN;
                END IF;

                LOCK TABLE profile IN SHARE ROW EXCLUSIVE MODE;
                IF NOT EXISTS (SELECT 1 FROM pg_trigger
                    WHERE tgrelid = 'profile'::regclass
                        AND tgname = 'arcane_sync_legacy_tts'
                        AND tgfoid = 'arcane_sync_legacy_tts()'::regprocedure
                        AND tgenabled IN ('O', 'A')) THEN
                    RAISE EXCEPTION 'Missing or disabled shared voice trigger';
                END IF;

                EXECUTE $function$
                    {{ArcaneSharedVoices.BuildLegacyTtsFunctionSql(normalizeLegacyVoice: true)}}
                $function$;
                UPDATE profile SET voice = COALESCE(tts_voice, '') WHERE voice IS NULL;
                ALTER TABLE profile ALTER COLUMN voice SET NOT NULL;
            END $migration$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($$"""
            DO $migration$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    RETURN;
                END IF;

                LOCK TABLE profile IN SHARE ROW EXCLUSIVE MODE;
                IF NOT EXISTS (SELECT 1 FROM pg_trigger
                    WHERE tgrelid = 'profile'::regclass
                        AND tgname = 'arcane_sync_legacy_tts'
                        AND tgfoid = 'arcane_sync_legacy_tts()'::regprocedure
                        AND tgenabled IN ('O', 'A')) THEN
                    RAISE EXCEPTION 'Missing or disabled shared voice trigger';
                END IF;

                EXECUTE $function$
                    {{ArcaneSharedVoices.BuildLegacyTtsFunctionSql(normalizeLegacyVoice: false)}}
                $function$;
                ALTER TABLE profile ALTER COLUMN voice DROP NOT NULL;
            END $migration$;
            """);
    }
}
// Arcane-End
