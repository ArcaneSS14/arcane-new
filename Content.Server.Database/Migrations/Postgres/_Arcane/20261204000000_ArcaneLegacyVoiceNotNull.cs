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
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE
                body text;
            BEGIN
                -- On a fresh new-only database, voice is not a legacy projection.
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    RETURN;
                END IF;

                LOCK TABLE profile IN SHARE ROW EXCLUSIVE MODE;
                SELECT pg_get_functiondef('public.arcane_sync_legacy_tts()'::regprocedure) INTO body;
                IF length(body) - length(replace(body, 'RETURN NEW;', '')) <> length('RETURN NEW;') THEN
                    RAISE EXCEPTION 'Unexpected shared voice function definition';
                END IF;

                EXECUTE replace(body, 'RETURN NEW;',
                    'NEW.voice := COALESCE(NEW.voice, ''''); RETURN NEW;');
                UPDATE profile SET voice = COALESCE(tts_voice, '') WHERE voice IS NULL;
                ALTER TABLE profile ALTER COLUMN voice SET NOT NULL;
            END $migration$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE
                body text;
                normalization constant text := 'NEW.voice := COALESCE(NEW.voice, ''''); RETURN NEW;';
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    RETURN;
                END IF;

                LOCK TABLE profile IN SHARE ROW EXCLUSIVE MODE;
                SELECT pg_get_functiondef('public.arcane_sync_legacy_tts()'::regprocedure) INTO body;
                IF length(body) - length(replace(body, normalization, '')) <> length(normalization) THEN
                    RAISE EXCEPTION 'Unexpected shared voice function definition';
                END IF;

                EXECUTE replace(body, normalization, 'RETURN NEW;');
                ALTER TABLE profile ALTER COLUMN voice DROP NOT NULL;
            END $migration$;
            """);
    }
}
// Arcane-End
