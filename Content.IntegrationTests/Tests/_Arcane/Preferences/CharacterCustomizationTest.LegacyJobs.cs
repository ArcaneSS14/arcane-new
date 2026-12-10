// Arcane-Start
using System.Linq;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    [Test]
    public async Task LegacyJobDoesNotRejectANewHighPriority()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var db = new ServerDbSqlite(() => options, true, Server.Resolve<IConfigurationManager>(), true,
            Server.Resolve<ILogManager>().GetSawmill("db.ops"),
            Server.Resolve<Robust.Shared.Serialization.Manager.ISerializationManager>(), false);
        try
        {
            var user = new NetUserId(Guid.NewGuid());
            var manager = (ServerPreferencesManager) Server.Resolve<IServerPreferencesManager>();
            HumanoidCharacterProfile seed = null;
            await Server.WaitPost(() => seed = new HumanoidCharacterProfile()
                .WithJobPriority("DClass", JobPriority.Never)
                .WithJobPriority("SalvageSpecialistLegacy", JobPriority.High));
            await db.InitPrefsAsync(user, seed);
            var stored = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
            ProfileEditBaseline baseline = null;
            HumanoidCharacterProfile proposal = null;
            await Server.WaitAssertion(() =>
            {
                var canonical = manager.ConvertProfiles(stored);
                var presented = canonical.Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
                Assert.That(presented.JobPriorities.ContainsKey("SalvageSpecialistLegacy"), Is.False);
                baseline = db.CreateProfileEditBaseline(stored, presented, canonical, 0);
                proposal = presented.WithJobPriority("DClass", JobPriority.High);
            });
            Assert.That(await db.TrySaveCharacterSlotAsync(user, proposal, 0, baseline, manager.ConvertProfiles),
                Is.EqualTo(ProfileSaveOutcome.Saved));

            var reread = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
            Assert.Multiple(() =>
            {
                Assert.That(reread.Jobs.Single(job => job.JobName == "DClass").Priority, Is.EqualTo(DbJobPriority.High));
                Assert.That(reread.Jobs.Single(job => job.JobName == "SalvageSpecialistLegacy").Priority,
                    Is.EqualTo(DbJobPriority.Medium), "The archived role remains, but yields the one high priority to the new choice.");
                Assert.That(reread.Jobs.Count(job => job.Priority == DbJobPriority.High), Is.EqualTo(1));
            });
            await Server.WaitAssertion(() =>
            {
                var presented = manager.ConvertProfiles(reread).Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
                Assert.That(presented.JobPriorities["DClass"], Is.EqualTo(JobPriority.High),
                    "Reloading must not demote the visible priority behind an obsolete role.");
            });
        }
        finally
        {
            db.Shutdown();
        }
    }
}
// Arcane-End
