// Arcane-Start
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261125000000_ArcaneLegacyFlavorAliases")]
public sealed class ArcaneLegacyFlavorAliases : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE
                conflicts text;
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261011201409_Achievements') THEN
                    RETURN;
                END IF;

                LOCK TABLE profile IN SHARE ROW EXCLUSIVE MODE;

                SELECT string_agg(format('%s:%s', profile_id, field), ', ') INTO conflicts
                FROM (
                    SELECT profile_id, field FROM profile
                    CROSS JOIN LATERAL (VALUES
                        ('ooc_flavor_text', oocflavor_text, ooc_flavor_text),
                        ('nsfw_flavor_text', nsfwflavor_text, nsfw_flavor_text),
                        ('nsfw_ooc_flavor_text', nsfwoocflavor_text, nsfw_ooc_flavor_text),
                        ('nsfw_links_flavor_text', nsfwlinks_flavor_text, nsfw_links_flavor_text),
                        ('nsfw_tags_flavor_text', nsfwtags_flavor_text, nsfw_tags_flavor_text)
                    ) AS aliases(field, legacy_value, current_value)
                    WHERE legacy_value IS DISTINCT FROM current_value
                    ORDER BY profile_id, field LIMIT 8
                ) AS divergent;
                IF conflicts IS NOT NULL THEN
                    RAISE EXCEPTION 'Resolve divergent legacy flavor fields before enabling shared writes (profile_id:field, up to 8): %', conflicts;
                END IF;

                EXECUTE $function$
                    CREATE FUNCTION arcane_sync_legacy_flavor() RETURNS trigger
                    LANGUAGE plpgsql AS $body$
                    DECLARE
                        pair text[];
                        new_row jsonb;
                        old_row jsonb;
                        legacy_value text;
                        current_value text;
                        selected_value text;
                        legacy_changed boolean;
                        current_changed boolean;
                    BEGIN
                        new_row := to_jsonb(NEW);
                        IF TG_OP = 'UPDATE' THEN
                            old_row := to_jsonb(OLD);
                        END IF;

                        FOREACH pair SLICE 1 IN ARRAY ARRAY[
                            ARRAY['oocflavor_text', 'ooc_flavor_text'],
                            ARRAY['nsfwflavor_text', 'nsfw_flavor_text'],
                            ARRAY['nsfwoocflavor_text', 'nsfw_ooc_flavor_text'],
                            ARRAY['nsfwlinks_flavor_text', 'nsfw_links_flavor_text'],
                            ARRAY['nsfwtags_flavor_text', 'nsfw_tags_flavor_text']]
                        LOOP
                            legacy_value := new_row ->> pair[1];
                            current_value := new_row ->> pair[2];
                            IF TG_OP = 'INSERT' THEN
                                IF legacy_value = current_value THEN
                                    CONTINUE;
                                ELSIF legacy_value = '' THEN
                                    selected_value := current_value;
                                ELSIF current_value = '' THEN
                                    selected_value := legacy_value;
                                ELSE
                                    RAISE EXCEPTION 'Conflicting values for flavor fields % and %', pair[1], pair[2]
                                        USING ERRCODE = '40001';
                                END IF;
                            ELSE
                                legacy_changed := legacy_value IS DISTINCT FROM (old_row ->> pair[1]);
                                current_changed := current_value IS DISTINCT FROM (old_row ->> pair[2]);
                                IF legacy_changed AND current_changed AND legacy_value IS DISTINCT FROM current_value THEN
                                    RAISE EXCEPTION 'Conflicting updates for flavor fields % and %', pair[1], pair[2]
                                        USING ERRCODE = '40001';
                                ELSIF legacy_changed THEN
                                    selected_value := legacy_value;
                                ELSIF current_changed THEN
                                    selected_value := current_value;
                                ELSE
                                    CONTINUE;
                                END IF;
                            END IF;
                            new_row := new_row || jsonb_build_object(pair[1], selected_value, pair[2], selected_value);
                        END LOOP;
                        NEW := jsonb_populate_record(NEW, new_row);
                        RETURN NEW;
                    END $body$;
                $function$;

                CREATE TRIGGER arcane_sync_legacy_flavor
                    BEFORE INSERT OR UPDATE ON profile
                    FOR EACH ROW EXECUTE FUNCTION arcane_sync_legacy_flavor();
            END $migration$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER IF EXISTS arcane_sync_legacy_flavor ON profile;
            DROP FUNCTION IF EXISTS arcane_sync_legacy_flavor();
            """);
    }
}
// Arcane-End
