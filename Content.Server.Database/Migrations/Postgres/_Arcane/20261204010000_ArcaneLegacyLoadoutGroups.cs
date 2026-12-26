using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261204010000_ArcaneLegacyLoadoutGroups")]
public sealed class ArcaneLegacyLoadoutGroups : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE profile_role_loadout, profile_loadout_group, profile_loadout IN SHARE ROW EXCLUSIVE MODE;

            -- Restore confirmed same-item choices that moved to another group for the same role.
            -- Leave the old selection in place, and never replace a saved destination group.
            WITH moves (roles, old_group, new_group, items) AS (VALUES
                (ARRAY[
                    'JobAtmosphericTechnician', 'JobBartender', 'JobBotanist', 'JobBrigmedic', 'JobCaptain',
                    'JobCargoTechnician', 'JobChaplain', 'JobChef', 'JobChemist', 'JobChiefEngineer',
                    'JobChiefMedicalOfficer', 'JobClown', 'JobDetective', 'JobHeadOfPersonnel', 'JobHeadOfSecurity',
                    'JobJanitor', 'JobLawyer', 'JobLibrarian', 'JobMedicalDoctor', 'JobMedicalIntern', 'JobMime',
                    'JobMusician', 'JobNanotrasenRepresentative', 'JobParamedic', 'JobPassenger', 'JobPsychologist',
                    'JobQuartermaster', 'JobRadioHost', 'JobReporter', 'JobResearchAssistant', 'JobResearchDirector',
                    'JobRoboticist', 'JobSalvageSpecialist', 'JobScientist', 'JobSecurityCadet', 'JobSecurityOfficer',
                    'JobServiceWorker', 'JobStationEngineer', 'JobTechnicalAssistant', 'JobVirologist', 'JobWarden'
                ], 'Trinkets', 'AssistiveItems',
                ARRAY['Cane', 'OffsetCane', 'OffsetCaneClown', 'OffsetCaneMime', 'OffsetCaneNT', 'OffsetCaneWood', 'WhiteCane']),
                (ARRAY['JobMedicalDoctor', 'JobMedicalIntern', 'JobParamedic'], 'MedicalEyewear', 'Glasses',
                ARRAY['Glasses', 'GlassesJamjar', 'GlassesJensen']),
                (ARRAY['JobRoboticist'], 'ScientistEnvirogloves', 'RoboticistEnvirogloves', ARRAY['RoboticistEnvirogloves']),
                (ARRAY['JobRoboticist'], 'ScientistEnvirohelm', 'RoboticistEnvirohelm', ARRAY['RoboticistEnvirohelm']),
                (ARRAY['JobRoboticist'], 'ScientistEnvirosuit', 'RoboticistEnvirosuit', ARRAY['RoboticistEnvirosuit'])
            ), choices AS MATERIALIZED (
                SELECT role.profile_role_loadout_id, moves.new_group, min(item.loadout_name) AS item
                FROM profile_role_loadout AS role
                JOIN profile_loadout_group AS source USING (profile_role_loadout_id)
                JOIN profile_loadout AS item USING (profile_loadout_group_id)
                JOIN moves ON role.role_name = ANY(moves.roles) AND source.group_name = moves.old_group
                    AND item.loadout_name = ANY(moves.items)
                WHERE NOT EXISTS (
                    SELECT 1 FROM profile_loadout_group AS target
                    WHERE target.profile_role_loadout_id = role.profile_role_loadout_id
                        AND target.group_name = moves.new_group
                )
                GROUP BY role.profile_role_loadout_id, moves.new_group
                HAVING count(DISTINCT item.loadout_name) = 1
            ), added_groups AS (
                INSERT INTO profile_loadout_group (profile_role_loadout_id, group_name)
                SELECT profile_role_loadout_id, new_group FROM choices
                RETURNING profile_loadout_group_id, profile_role_loadout_id, group_name
            )
            INSERT INTO profile_loadout (profile_loadout_group_id, loadout_name)
            SELECT added_groups.profile_loadout_group_id, choices.item
            FROM added_groups JOIN choices ON added_groups.profile_role_loadout_id = choices.profile_role_loadout_id
                AND added_groups.group_name = choices.new_group;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep copied choices: a destination group may have been edited after the upgrade.
        // Old clients continue to read the untouched source groups.
    }
}
