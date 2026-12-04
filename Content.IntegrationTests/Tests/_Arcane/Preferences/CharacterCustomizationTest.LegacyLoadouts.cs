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
    [TestCase("FixtureRemovedFootwear")]
    [TestCase("CommonSatchel")]
    public async Task LegacyLoadoutKeepsValidChoiceAndPreservesHiddenRow(string unavailable)
    {
        const string role = "JobPassenger";
        const string group = "PassengerShoes";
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
                oldLoadout.SelectedLoadouts[group] = [new() { Prototype = unavailable }, new() { Prototype = "WinterBoots" }];
                seed = new HumanoidCharacterProfile().WithLoadout(oldLoadout);
            });
            await db.InitPrefsAsync(user, seed);
            var stored = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
            ProfileEditBaseline baseline = null;
            HumanoidCharacterProfile proposal = null;
            await server.WaitAssertion(() =>
            {
                var presented = manager.ConvertProfiles(stored);
                Assert.That(presented.Loadouts[role].SelectedLoadouts[group].Select(item => item.Prototype.Id),
                    Is.EqualTo(new[] { "WinterBoots" }));
                baseline = db.CreateProfileEditBaseline(stored, presented, presented, 0);
                var edited = new RoleLoadout(role);
                edited.SelectedLoadouts[group] = [new() { Prototype = "BlackShoes" }];
                proposal = presented.WithLoadout(edited);
            });
            Assert.That(await db.TrySaveCharacterSlotAsync(user, proposal, 0, baseline, manager.ConvertProfiles),
                Is.EqualTo(ProfileSaveOutcome.Saved));

            var reread = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
            Assert.That(reread.Loadouts.Single().Groups.Single().Loadouts.Select(item => item.LoadoutName),
                Is.EquivalentTo(new[] { unavailable, "BlackShoes" }));
            await server.WaitAssertion(() =>
                Assert.That(manager.ConvertProfiles(reread).Loadouts[role].SelectedLoadouts[group].Select(item => item.Prototype.Id),
                    Is.EqualTo(new[] { "BlackShoes" })));
        }
        finally
        {
            db.Shutdown();
        }
    }
}
