using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Station.Systems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
// Arcane-Start
// Arcane-End
// Arcane-Start
using Content.Arcane.Common.DiscordRoles;
using Content.Arcane.Common.Sponsors;
using Content.Arcane.Shared.DiscordRoles;
using Content.Arcane.Shared.Ghost;
using Content.Arcane.Shared.Sponsor;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.IntegrationTests.Fixtures.Attributes;
using System.Linq;
using System.Diagnostics;
using Npgsql;
using Robust.Shared.Configuration;
using Content.Shared.CCVar;
using ServerDiscordRoleManager = Content.Arcane.Server.DiscordRoles.DiscordRoleManager;
using ClientDiscordRoleManager = Content.Arcane.Client.DiscordRoles.DiscordRoleManager;
// Arcane-End

namespace Content.IntegrationTests.Tests.Preferences;

[TestFixture]
public sealed class LoadoutTests : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: playTimeTracker
  id: PlayTimeLoadoutTester

- type: loadout
  id: TestJumpsuit
  equipment:
    jumpsuit: ClothingUniformJumpsuitColorGrey

- type: loadoutGroup
  id: LoadoutTesterJumpsuit
  name: generic-unknown
  loadouts:
  - TestJumpsuit

- type: roleLoadout
  id: JobLoadoutTester
  groups:
  - LoadoutTesterJumpsuit

- type: job
  id: LoadoutTester
  name: job-name-passenger # Trauma - its required now
  playTimeTracker: PlayTimeLoadoutTester
";

    private readonly Dictionary<string, EntProtoId> _expectedEquipment = new()
    {
        ["jumpsuit"] = "ClothingUniformJumpsuitColorGrey"
    };

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

    /// <summary>
    /// Checks that an empty loadout still spawns with default gear and not naked.
    /// </summary>
    [Test]
    public async Task TestEmptyLoadout()
    {
        var pair = Pair;
        var server = pair.Server;

        var entManager = server.ResolveDependency<IEntityManager>();

        // Check that an empty role loadout spawns gear
        var stationSystem = entManager.System<StationSpawningSystem>();
        var inventorySystem = entManager.System<InventorySystem>();
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var profile = new HumanoidCharacterProfile();

            profile.SetLoadout(new RoleLoadout("LoadoutTester"));

            var tester = stationSystem.SpawnPlayerMob(testMap.GridCoords, job: "LoadoutTester", profile, station: null);

            var slotQuery = inventorySystem.GetSlotEnumerator(tester);
            var checkedCount = 0;
            while (slotQuery.NextItem(out var item, out var slot))
            {
                // Make sure the slot is valid
                Assert.That(_expectedEquipment.TryGetValue(slot.Name, out var expectedItem), $"Spawned item in unexpected slot: {slot.Name}");

                // Make sure that the item is the right one
                var meta = entManager.GetComponent<MetaDataComponent>(item);
                Assert.That(meta.EntityPrototype.ID, Is.EqualTo(expectedItem.Id), $"Spawned wrong item in slot {slot.Name}!");

                checkedCount++;
            }
            // Make sure the number of items is the same
            Assert.That(checkedCount, Is.EqualTo(_expectedEquipment.Count), "Number of items does not match expected!");

            entManager.DeleteEntity(tester);
        });
    }
    // Arcane-Start
    private static PoolSettings SponsorPair => new()
    {
        Connected = true,
        Fresh = true,
        Dirty = true,
        Destructive = true,
    };

    [Test]
    [PairConfig(nameof(SponsorPair))]
    public async Task SponsorRoleRevocationRejectsCachedAndReplayedLoadouts()
    {
        var roles = Server.ResolveDependency<ServerDiscordRoleManager>();
        var clientRoles = Client.ResolveDependency<ClientDiscordRoleManager>();
        var sponsors = Server.ResolveDependency<ISharedSponsorsManager>();
        var preferences = Server.ResolveDependency<IServerPreferencesManager>();
        var db = Server.ResolveDependency<IServerDbManager>();
        var session = ServerSession!;
        var testMap = await Pair.CreateTestMap();
        var serverUpdates = 0;
        var clientUpdates = 0;
        void ServerUpdated() => serverUpdates++;
        void ClientUpdated() => clientUpdates++;
        await Server.WaitPost(() => roles.RolesUpdated += ServerUpdated);
        await Client.WaitPost(() => clientRoles.RolesUpdated += ClientUpdated);
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(roles.HasRole(session, DiscordRole.SponsorTier2), Is.False);
                roles.SetRoleOverride(session.UserId, DiscordRole.SponsorTier2, true);
                Assert.That(sponsors.HaveServerPriorityJoin(session.UserId), Is.True);
                Assert.That(SponsorRoleBenefits.GetTokenMultiplier(roles, session), Is.EqualTo(3));
                Assert.That(new SponsorGhostRestriction().CanUse(session, out _), Is.True);
            });
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(clientRoles.HasRole(Client.Session!, DiscordRole.SponsorTier2), Is.True);
                Assert.That(clientUpdates, Is.GreaterThanOrEqualTo(1));
            });

            var selected = new RoleLoadout("JobBartender");
            selected.SelectedLoadouts["BartenderJumpsuit"] = [new Loadout { Prototype = "BartenderPatron" }];
            HumanoidCharacterProfile staleProfile = null!;
            Task saved = Task.CompletedTask;
            await Server.WaitPost(() =>
            {
                var current = preferences.GetValidatedSelectedCharacter(session);
                var edited = current.WithLoadout(selected);
                staleProfile = current.WithLoadout(selected);
                saved = preferences.SetProfile(session.UserId, 0, edited);
            });
            await saved;

            void CheckSpawn(bool sponsorExpected)
            {
                var current = preferences.GetValidatedSelectedCharacter(session);
                var mob = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(testMap.GridCoords,
                    job: "Bartender", current, station: null);
                try
                {
                    Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(mob, "jumpsuit", out var item), Is.True);
                    var prototype = SEntMan.GetComponent<MetaDataComponent>(item!.Value).EntityPrototype!.ID;
                    Assert.That(prototype == "ClothingUniformBartender", Is.EqualTo(sponsorExpected));
                }
                finally
                {
                    SEntMan.DeleteEntity(mob);
                }
            }
            await Server.WaitAssertion(() => CheckSpawn(true));

            await Server.WaitAssertion(() =>
            {
                roles.SetRoleOverride(session.UserId, DiscordRole.SponsorTier2, false);
                db.InjectTestNotification(new DatabaseNotification
                {
                    Channel = DiscordRoleConstants.UpdatedNotificationChannel,
                    Payload = session.UserId.ToString(),
                });
                Assert.That(sponsors.HaveServerPriorityJoin(session.UserId), Is.False);
                Assert.That(SponsorRoleBenefits.GetTokenMultiplier(roles, session), Is.EqualTo(1));
                Assert.That(new SponsorGhostRestriction().CanUse(session, out _), Is.False);
                Assert.That(serverUpdates, Is.GreaterThanOrEqualTo(2));
            });
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(clientRoles.HasRole(Client.Session!, DiscordRole.SponsorTier2), Is.False);
                Assert.That(clientUpdates, Is.GreaterThanOrEqualTo(2));
            });
            await Server.WaitAssertion(() => CheckSpawn(false));

            Assert.That(staleProfile.Loadouts["JobBartender"].SelectedLoadouts["BartenderJumpsuit"]
                .Any(item => item.Prototype == "BartenderPatron"), Is.True, "Replay must retain the original sponsor selection.");
            await Server.WaitPost(() => saved = preferences.SetProfile(session.UserId, 0, staleProfile));
            await saved;
            await Server.WaitAssertion(() =>
            {
                Assert.That(roles.HasRole(session, DiscordRole.SponsorTier2), Is.False);
                Assert.That(preferences.GetPreferences(session.UserId).SelectedCharacter.Loadouts["JobBartender"]
                    .SelectedLoadouts["BartenderJumpsuit"].Any(item => item.Prototype == "BartenderPatron"), Is.False);
                CheckSpawn(false);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                roles.RolesUpdated -= ServerUpdated;
                roles.SetRoleOverride(session.UserId, DiscordRole.SponsorTier2, false);
            });
            await Client.WaitPost(() => clientRoles.RolesUpdated -= ClientUpdated);
        }
    }
    [Test]
    [Explicit]
    [PairConfig(nameof(SponsorPair))]
    public async Task PostgresRoleNotificationRevokesLiveRightsAfterStaleProfileSave()
    {
        var connectionString = Environment.GetEnvironmentVariable("ARCANE_TEST_SPONSOR_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Ignore("Set ARCANE_TEST_SPONSOR_POSTGRES to the local temporary sponsor fixture.");
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.That(target.Host, Is.EqualTo("127.0.0.1"));
        Assert.That(target.Database, Does.StartWith("arcane_sponsor_"));
        var db = Server.ResolveDependency<IServerDbManager>();
        var roles = Server.ResolveDependency<ServerDiscordRoleManager>();
        var clientRoles = Client.ResolveDependency<ClientDiscordRoleManager>();
        var sponsors = Server.ResolveDependency<ISharedSponsorsManager>();
        var session = ServerSession!;
        await Server.WaitPost(() =>
        {
            db.Shutdown();
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.DatabaseEngine, "postgres");
            cfg.SetCVar(CCVars.DatabaseSynchronous, false);
            cfg.SetCVar(CCVars.DatabasePgHost, target.Host);
            cfg.SetCVar(CCVars.DatabasePgPort, target.Port);
            cfg.SetCVar(CCVars.DatabasePgDatabase, target.Database!);
            cfg.SetCVar(CCVars.DatabasePgUsername, target.Username!);
            cfg.SetCVar(CCVars.DatabasePgPassword, target.Password!);
            db.Init();
        });
        await db.UpdatePlayerRecordAsync(session.UserId, session.Name, System.Net.IPAddress.Loopback, null);
        var profile = new HumanoidCharacterProfile();
        if (await db.GetPlayerPreferencesAsync(session.UserId, default) == null)
            await db.InitPrefsAsync(session.UserId, profile, default);
        await using var sql = new NpgsqlConnection(connectionString);
        await sql.OpenAsync();
        var discord = (decimal) DateTime.UtcNow.Ticks;
        var roleId = (decimal) Content.Arcane.Server.DiscordRoles.DiscordRoleIds.All[DiscordRole.SponsorTier2];
        await using (var command = new NpgsqlCommand("""
            INSERT INTO rmc_discord_accounts(rmc_discord_accounts_id) VALUES (@discord);
            INSERT INTO rmc_linked_accounts(player_id, discord_id) VALUES (@player, @discord)
                ON CONFLICT (player_id) DO UPDATE SET discord_id = EXCLUDED.discord_id;
            INSERT INTO rmc_discord_account_roles(discord_id, role_id) VALUES (@discord, @role);
            UPDATE rmc_discord_accounts SET roles_updated_at = now() WHERE rmc_discord_accounts_id = @discord;
            """, sql))
        {
            command.Parameters.AddWithValue("discord", discord);
            command.Parameters.AddWithValue("player", session.UserId.UserId);
            command.Parameters.AddWithValue("role", roleId);
            await command.ExecuteNonQueryAsync();
        }

        async Task NotifyAndWait(bool expected)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.Elapsed < TimeSpan.FromSeconds(10))
            {
                await db.SendNotification(new DatabaseNotification
                {
                    Channel = DiscordRoleConstants.UpdatedNotificationChannel,
                    Payload = session.UserId.ToString(),
                });
                await Pair.RunTicksSync(5);
                var matching = false;
                await Server.WaitPost(() => matching = roles.HasRole(session, DiscordRole.SponsorTier2) == expected);
                if (matching)
                    return;
                await Task.Delay(20);
            }
            Assert.Fail($"Discord role notification did not reach the live role manager (expected {expected}).");
        }
        await NotifyAndWait(true);
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(sponsors.HaveServerPriorityJoin(session.UserId), Is.True));
        await Client.WaitAssertion(() => Assert.That(clientRoles.HasRole(Client.Session!, DiscordRole.SponsorTier2), Is.True));

        await using (var command = new NpgsqlCommand("""
            DELETE FROM rmc_discord_account_roles WHERE discord_id = @discord AND role_id = @role;
            UPDATE rmc_discord_accounts SET roles_updated_at = now() WHERE rmc_discord_accounts_id = @discord;
            """, sql))
        {
            command.Parameters.AddWithValue("discord", discord);
            command.Parameters.AddWithValue("role", roleId);
            await command.ExecuteNonQueryAsync();
        }
        await NotifyAndWait(false);
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(sponsors.HaveServerPriorityJoin(session.UserId), Is.False));
        await Client.WaitAssertion(() => Assert.That(clientRoles.HasRole(Client.Session!, DiscordRole.SponsorTier2), Is.False));

        await db.SaveCharacterSlotAsync(session.UserId, profile, 0);
        Task reload = Task.CompletedTask;
        await Server.WaitPost(() => reload = roles.ReloadRoles(session));
        var reloadTimeout = Stopwatch.StartNew();
        while (!reload.IsCompleted && reloadTimeout.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Pair.RunTicksSync(5);
            await Task.Delay(20);
        }
        Assert.That(reload.IsCompleted, Is.True, "The role reload must finish on the server thread.");
        await reload;
        await Server.WaitAssertion(() =>
        {
            Assert.That(roles.HasRole(session, DiscordRole.SponsorTier2), Is.False);
            Assert.That(sponsors.HaveServerPriorityJoin(session.UserId), Is.False);
        });
        Assert.That(await db.GetDiscordRoleIds(session.UserId, default), Is.Empty);
    }
    // Arcane-End
}
