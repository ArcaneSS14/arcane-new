using System.Linq;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    [TestCase("JobPassenger", "PassengerShoes", "FixtureRemovedFootwear", "WinterBoots", "BlackShoes")]
    [TestCase("JobPassenger", "PassengerShoes", "CommonSatchel", "WinterBoots", "BlackShoes")]
    [TestCase("JobCaptain", "CaptainNeck", "CloakSolemnCapPatron", "CaptainMantle", "CaptainCloak")]
    public async Task LegacyLoadoutKeepsValidChoiceAndPreservesHiddenRow(
        string role, string group, string unavailable, string initialChoice, string replacement)
    {
        var server = Pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var serialization = server.ResolveDependency<ISerializationManager>();
        var log = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var db = new ServerDbSqlite(() => options, true, cfg, true, log, serialization, false);
        try
        {
            var user = new NetUserId(Guid.NewGuid());
            var manager = (ServerPreferencesManager) server.ResolveDependency<IServerPreferencesManager>();
            HumanoidCharacterProfile seed = null;
            await server.WaitAssertion(() =>
            {
                var oldLoadout = new RoleLoadout(role);
                oldLoadout.SelectedLoadouts[group] = [new() { Prototype = unavailable }, new() { Prototype = initialChoice }];
                seed = new HumanoidCharacterProfile().WithLoadout(oldLoadout);
            });
            await db.InitPrefsAsync(user, seed);
            var stored = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
            ProfileEditBaseline baseline = null;
            HumanoidCharacterProfile proposal = null;
            await server.WaitAssertion(() =>
            {
                var canonical = manager.ConvertProfiles(stored);
                var presented = canonical.Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
                Assert.That(presented.Loadouts[role].SelectedLoadouts[group].Select(item => item.Prototype.Id),
                    Is.EqualTo(new[] { initialChoice }));
                baseline = db.CreateProfileEditBaseline(stored, presented, canonical, 0);
                var edited = new RoleLoadout(role);
                edited.SelectedLoadouts[group] = [new() { Prototype = replacement }];
                proposal = presented.WithLoadout(edited);
            });
            Assert.That(await db.TrySaveCharacterSlotAsync(user, proposal, 0, baseline, manager.ConvertProfiles),
                Is.EqualTo(ProfileSaveOutcome.Saved));

            var reread = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
            Assert.That(reread.Loadouts.Single(row => row.RoleName == role).Groups.Single(row => row.GroupName == group)
                .Loadouts.Select(item => item.LoadoutName), Is.EquivalentTo(new[] { unavailable, replacement }));
            await server.WaitAssertion(() =>
            {
                var presented = manager.ConvertProfiles(reread).Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
                Assert.That(presented.Loadouts[role].SelectedLoadouts[group].Select(item => item.Prototype.Id),
                    Is.EqualTo(new[] { replacement }));
            });
        }
        finally
        {
            db.Shutdown();
        }
    }
}
