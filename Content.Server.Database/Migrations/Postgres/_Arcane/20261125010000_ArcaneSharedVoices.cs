// Arcane-Start
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261125010000_ArcaneSharedVoices")]
public sealed class ArcaneSharedVoices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($$"""
            ALTER TABLE profile ADD COLUMN IF NOT EXISTS sound_voice text;
            DO $migration$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_attribute
                    WHERE attrelid = 'profile'::regclass AND attname = 'sound_voice'
                        AND atttypid = 'text'::regtype AND NOT attnotnull AND NOT attisdropped) THEN
                    RAISE EXCEPTION 'Expected a nullable text sound_voice column';
                END IF;

                LOCK TABLE profile IN SHARE ROW EXCLUSIVE MODE;
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    UPDATE profile SET sound_voice = voice;
                    RETURN;
                END IF;

                IF current_setting('arcane.upgrading_native_legacy_voices', true) = 'on' THEN
                    -- The snapshot came from the verified legacy schema, where voice was TTS.
                    IF EXISTS (SELECT 1 FROM profile
                        WHERE tts_voice <> '' AND tts_voice IS DISTINCT FROM COALESCE(voice, '')) THEN
                        RAISE EXCEPTION 'Conflicting legacy and current TTS selections in the restored profile data';
                    END IF;
                    UPDATE profile SET tts_voice = COALESCE(voice, '');
                ELSIF EXISTS (SELECT 1 FROM profile
                    WHERE COALESCE(voice, '') IS DISTINCT FROM tts_voice) THEN
                    -- A partial transition does not establish what the voice column meant.
                    RAISE EXCEPTION 'Ambiguous voice history on a partially transitioned database. Restore a clean old Arcane backup and retry the upgrade.';
                END IF;

                EXECUTE $function$
                    {{BuildLegacyTtsFunctionSql(normalizeLegacyVoice: false)}}
                $function$;
                DROP TRIGGER IF EXISTS arcane_sync_legacy_tts ON profile;
                CREATE TRIGGER arcane_sync_legacy_tts
                    BEFORE INSERT OR UPDATE ON profile
                    FOR EACH ROW EXECUTE FUNCTION arcane_sync_legacy_tts();
            END $migration$;
            """);
    }

    internal static string BuildLegacyTtsFunctionSql(bool normalizeLegacyVoice) => $$"""
        CREATE OR REPLACE FUNCTION arcane_sync_legacy_tts() RETURNS trigger
        LANGUAGE plpgsql AS $body$
        DECLARE
            legacy_value text;
            current_value text;
            legacy_changed boolean;
            current_changed boolean;
        BEGIN
            legacy_value := COALESCE(NEW.voice, '');
            current_value := NEW.tts_voice;
            IF TG_OP = 'INSERT' THEN
                IF legacy_value = current_value THEN
                    NEW.voice := legacy_value;
                ELSIF legacy_value = '' THEN
                    NEW.voice := current_value;
                ELSIF current_value = '' THEN
                    NEW.tts_voice := legacy_value;
                ELSE
                    RAISE EXCEPTION 'Conflicting legacy and new TTS selections'
                        USING ERRCODE = '40001';
                END IF;
            ELSE
                legacy_changed := NEW.voice IS DISTINCT FROM OLD.voice;
                current_changed := NEW.tts_voice IS DISTINCT FROM OLD.tts_voice;
                IF legacy_changed AND current_changed AND legacy_value IS DISTINCT FROM current_value THEN
                    RAISE EXCEPTION 'Conflicting legacy and new TTS updates'
                        USING ERRCODE = '40001';
                ELSIF legacy_changed THEN
                    NEW.tts_voice := legacy_value;
                ELSIF current_changed THEN
                    NEW.voice := current_value;
                END IF;
            END IF;
            {{(normalizeLegacyVoice ? "NEW.voice := COALESCE(NEW.voice, '');" : "")}}
            RETURN NEW;
        END $body$;
        """;

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER IF EXISTS arcane_sync_legacy_tts ON profile;
            DROP FUNCTION IF EXISTS arcane_sync_legacy_tts();
            DO $migration$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    UPDATE profile SET voice = sound_voice;
                    ALTER TABLE profile DROP COLUMN sound_voice;
                END IF;
                -- A legacy rollback retains the independent sound choices for a later reapply.
            END $migration$;
            """);
    }
}
// Arcane-End
