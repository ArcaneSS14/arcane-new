using System.Linq;
using Content.Arcane.Common.DiscordRoles;
using Content.Arcane.Common.Sponsors;
using Content.Arcane.Shared.DiscordRoles;
using Content.Arcane.Shared.Ghost;
using Content.Arcane.Shared.Sponsor;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using ServerDiscordRoleManager = Content.Arcane.Server.DiscordRoles.DiscordRoleManager;
using ClientDiscordRoleManager = Content.Arcane.Client.DiscordRoles.DiscordRoleManager;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class SponsorLoadoutRevocationTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Fresh = true,
        Dirty = true,
        Destructive = true,
    };

    [Test]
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
                // Use a human so the bartender uniform is not replaced by species-specific gear.
                var current = HumanoidCharacterProfile.DefaultWithSpecies();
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
}
