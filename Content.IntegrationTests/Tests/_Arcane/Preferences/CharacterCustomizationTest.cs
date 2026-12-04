#nullable enable annotations

using System.Linq;
using System.Text.Json;
using Content.Arcane.Common.Preferences;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

/// <summary>
/// The custom species name and the hair gradient survive the database and get validated.
/// </summary>
[TestFixture]
public sealed partial class CharacterCustomizationTest : GameTest
{
    private static readonly ProtoId<SpeciesPrototype> Reptilian = "Reptilian";

    private static int PostgresFixturePort =>
        int.TryParse(Environment.GetEnvironmentVariable("ARCANE_DB_TEST_PORT"), out var port) ? port : 15432;
    private static string PostgresFixtureUser =>
        Environment.GetEnvironmentVariable("ARCANE_DB_TEST_USERNAME") ?? "postgres";

    [Test]
    [Explicit("Uses the local temporary PostgreSQL compatibility stand.")]
    public async Task SharedPostgresProfileRoundTrip()
    {
        var database = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_DATABASE");
        var password = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_PASSWORD");
        Assert.That(database, Does.StartWith("arcane_"), "Use a temporary arcane_ database from the compatibility stand.");
        Assert.That(password, Is.Not.Null.And.Not.Empty, "Set the local stand password.");

        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = PostgresFixturePort,
            Database = database,
            Username = PostgresFixtureUser,
            Password = password,
        };
        var server = Pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var serialization = server.ResolveDependency<ISerializationManager>();
        var log = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var options = new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(connection.ConnectionString).Options;
        var db = new ServerDbPostgres(options, connection.ConnectionString, cfg, log, log, serialization);
        try
        {
            var manager = (ServerPreferencesManager)server.ResolveDependency<IServerPreferencesManager>();
            var fixtureUser = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_USER_ID")
                ?? "11111111-1111-4111-8111-111111111111";
            var user = new NetUserId(new Guid(fixtureUser));
            var preferences = await db.GetPlayerPreferencesAsync(user);
            Assert.That(preferences, Is.Not.Null);
            var stored = preferences!.Profiles.Single(profile => profile.Slot == 0);
            var legacyVoice = await ReadLegacyVoice(connection.ConnectionString, stored.Id);

            HumanoidCharacterProfile loaded = null!;
            await server.WaitAssertion(() => loaded = manager.ConvertProfiles(stored));
            AssertSharedProfile(loaded);

            var ooc = Environment.GetEnvironmentVariable("ARCANE_DB_PROBE_WRITE_OOC");
            var tts = Environment.GetEnvironmentVariable("ARCANE_DB_PROBE_WRITE_TTS");
            var sound = Environment.GetEnvironmentVariable("ARCANE_DB_PROBE_WRITE_SOUND");
            var title = Environment.GetEnvironmentVariable("ARCANE_DB_PROBE_WRITE_TITLE");
            var deleteTitle = Environment.GetEnvironmentVariable("ARCANE_DB_PROBE_DELETE_TITLE") == "1";
            if (ooc == null && tts == null && sound == null && title == null && !deleteTitle)
                return;

            var initialOoc = loaded.ExtendedFlavor.Ooc;
            var expectedTitles = loaded.JobAlternateTitles.ToDictionary(pair => pair.Key, pair => pair.Value);
            var changed = loaded;
            if (ooc != null)
            {
                var flavor = loaded.ExtendedFlavor.Clone();
                flavor.Ooc = ooc;
                changed = changed.WithExtendedFlavor(flavor);
            }
            if (tts != null)
                changed = changed.WithTtsVoice(tts);
            if (sound != null)
                changed = changed.WithVoice(sound);
            var passenger = new ProtoId<JobPrototype>("Passenger");
            if (title != null)
            {
                var selectedTitle = new ProtoId<JobAlternateTitlePrototype>(title);
                changed = changed.WithJobAltTitle(passenger, selectedTitle);
                expectedTitles[passenger] = selectedTitle;
            }
            if (deleteTitle)
            {
                changed = changed.WithJobAltTitle(passenger, null);
                expectedTitles.Remove(passenger);
            }
            await db.SaveCharacterSlotAsync(user, changed, 0);
            var savedPreferences = await db.GetPlayerPreferencesAsync(user);
            var saved = savedPreferences!.Profiles.Single(profile => profile.Slot == 0);
            await server.WaitAssertion(() => loaded = manager.ConvertProfiles(saved));
            var defaultTts = HumanoidCharacterProfile.DefaultSexTtsVoice
                .GetValueOrDefault(loaded.Sex, HumanoidCharacterProfile.DefaultTtsVoice).Id;
            var expectedTts = tts ?? (string.IsNullOrEmpty(stored.TtsVoice) ? defaultTts : stored.TtsVoice);
            var expectedLegacyVoice = tts ?? (string.IsNullOrEmpty(legacyVoice) ? expectedTts : legacyVoice);
            var savedLegacyVoice = await ReadLegacyVoice(connection.ConnectionString, saved.Id);
            Assert.That(loaded.ExtendedFlavor.Ooc, Is.EqualTo(ooc ?? initialOoc));
            Assert.Multiple(() =>
            {
                Assert.That(savedLegacyVoice, Is.EqualTo(expectedLegacyVoice), "Retain the TTS ID read by the old build.");
                if (sound != null || !string.IsNullOrEmpty(stored.Voice))
                    Assert.That(saved.Voice, Is.EqualTo(sound ?? stored.Voice), "Retain an independent selected sound ID.");
                Assert.That(saved.TtsVoice, Is.EqualTo(expectedTts), "Retain an explicitly selected TTS ID.");
                Assert.That(loaded.JobAlternateTitles, Is.EquivalentTo(expectedTitles), "Retain the logical shared title selections.");
            });
        }
        finally
        {
            db.Shutdown();
        }
    }

    private static async Task<string?> ReadLegacyVoice(string connectionString, int profileId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT voice FROM profile WHERE profile_id = @id", connection);
        command.Parameters.AddWithValue("id", profileId);
        var result = await command.ExecuteScalarAsync();
        return result == DBNull.Value ? null : (string?)result;
    }

    private static void AssertSharedProfile(HumanoidCharacterProfile profile)
    {
        var expectedOoc = Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_OOC");
        if (expectedOoc != null)
            Assert.That(profile.ExtendedFlavor.Ooc, Is.EqualTo(expectedOoc));
        var expectedHair = Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_HAIR");
        if (expectedHair != null)
        {
            var markings = profile.Appearance.Markings.Values.SelectMany(organ => organ.Values).SelectMany(layer => layer);
            Assert.That(markings.Select(marking => marking.MarkingId.Id), Does.Contain(expectedHair));
        }
        var expectedTitle = Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_TITLE");
        if (expectedTitle != null)
            Assert.That(profile.JobAlternateTitles.Single(title => title.Key.Id == "Passenger").Value.Id,
                Is.EqualTo(expectedTitle));
        if (Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_TITLE_ABSENT") == "1")
            Assert.That(profile.JobAlternateTitles.Keys.Any(role => role.Id == "Passenger"), Is.False);
        var expectedOtherTitle = Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_OTHER_TITLE");
        if (expectedOtherTitle != null)
            Assert.That(profile.JobAlternateTitles.Single(title => title.Key.Id == "Captain").Value.Id,
                Is.EqualTo(expectedOtherTitle));
        var expectedTts = Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_TTS");
        if (expectedTts != null)
            Assert.That(profile.TtsVoice.Id, Is.EqualTo(expectedTts));
        var expectedSound = Environment.GetEnvironmentVariable("ARCANE_DB_EXPECT_SOUND");
        if (expectedSound != null)
            Assert.That(profile.Voice.Id, Is.EqualTo(expectedSound));
    }

    [TestCase("\"Ombre\"", HairGradientStyle.Ombre)]
    [TestCase("\"Split\"", HairGradientStyle.Split)]
    [TestCase("\"Underdye\"", HairGradientStyle.Underdye)]
    [TestCase("\"Streaks\"", HairGradientStyle.Streaks)]
    [TestCase("1", HairGradientStyle.Split)]
    public void LegacyGradientStyleKeepsColorsAndOffset(string styleJson, HairGradientStyle expectedStyle)
    {
        var stored = new Content.Server.Database.Profile
        {
            CustomSpeciesName = "Fixture Demon",
            HairGradientEnabled = true,
            HairGradientData = $$"""{"Colors":["#112233","#AABBCC"],"Style":{{styleJson}},"Offset":0.35}""",
        };
        var loaded = CharacterCustomizationDb.Read(stored);
        Assert.Multiple(() =>
        {
            Assert.That(loaded.CustomSpeciesName, Is.EqualTo("Fixture Demon"));
            Assert.That(loaded.HairGradientEnabled, Is.True);
            Assert.That(loaded.HairGradientColors, Is.EqualTo(new[] { Color.FromHex("#112233"), Color.FromHex("#AABBCC") }));
            Assert.That(loaded.HairGradientStyle, Is.EqualTo(expectedStyle));
            Assert.That(loaded.HairGradientOffset, Is.EqualTo(0.35f));
        });

        CharacterCustomizationDb.Write(stored, loaded);
        using var savedJson = JsonDocument.Parse(stored.HairGradientData!);
        Assert.That(savedJson.RootElement.GetProperty("Style").GetString(), Is.EqualTo(expectedStyle.ToString()));
        Assert.That(CharacterCustomizationDb.Read(stored), Is.EqualTo(loaded));
    }

    [Test]
    [Explicit("Uses the local temporary PostgreSQL appearance fixture.")]
    public async Task SharedPostgresAppearanceRoundTrip()
    {
        var database = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_DATABASE");
        Assert.That(database, Does.StartWith("arcane_appearance_"));
        var mode = Environment.GetEnvironmentVariable("ARCANE_APPEARANCE_MODE") ?? "write";
        Assert.That(mode, Is.EqualTo("write").Or.EqualTo("read"));
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = PostgresFixturePort, Database = database, Username = PostgresFixtureUser,
            Password = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_PASSWORD"),
        };
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var serialization = Server.ResolveDependency<ISerializationManager>();
        var log = Server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var options = new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(connection.ConnectionString).Options;
        var db = new ServerDbPostgres(options, connection.ConnectionString, cfg, log, log, serialization);
        try
        {
            var manager = (ServerPreferencesManager) Server.ResolveDependency<IServerPreferencesManager>();
            var user = new NetUserId(new Guid("11111111-1111-4111-8111-111111111111"));
            var preferences = await db.GetPlayerPreferencesAsync(user);
            Assert.That(preferences, Is.Not.Null);
            var stored = preferences!.Profiles.Single(profile => profile.Slot == 0);
            HumanoidCharacterProfile loaded = null!;
            await Server.WaitAssertion(() =>
            {
                loaded = manager.ConvertProfiles(stored).Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
                AssertAppearanceProfile(loaded, mode == "read");
            });
            if (mode == "read")
                return;

            var customization = new CharacterCustomization
            {
                CustomSpeciesName = "New Fixture Demon", HairGradientEnabled = true,
                HairGradientColors = [Color.FromHex("#335577"), Color.FromHex("#CCAA88")],
                HairGradientStyle = HairGradientStyle.Underdye, HairGradientOffset = 0.65f,
            };
            var changed = loaded.WithCustomization(customization)
                .WithCharacterAppearance(loaded.Appearance.WithEarsAboveHair(false))
                .WithErpPreference(ErpPreference.No);
            await db.SaveCharacterSlotAsync(user, changed, 0);
            var reloaded = await db.GetPlayerPreferencesAsync(user);
            await Server.WaitAssertion(() =>
            {
                var profile = manager.ConvertProfiles(reloaded!.Profiles.Single(profile => profile.Slot == 0));
                AssertAppearanceProfile(profile.Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection), true);
            });
        }
        finally
        {
            db.Shutdown();
        }
    }

    private static void AssertAppearanceProfile(HumanoidCharacterProfile profile, bool newValues)
    {
        var customization = profile.Customization;
        Assert.Multiple(() =>
        {
            Assert.That(profile.Species.Id, Is.EqualTo("Demon"));
            Assert.That(customization.CustomSpeciesName, Is.EqualTo(newValues ? "New Fixture Demon" : "Fixture Demon"));
            Assert.That(customization.HairGradientEnabled, Is.True);
            Assert.That(customization.HairGradientColors, Is.EqualTo(newValues
                ? new[] { Color.FromHex("#335577"), Color.FromHex("#CCAA88") }
                : new[] { Color.FromHex("#112233"), Color.FromHex("#AABBCC") }));
            Assert.That(customization.HairGradientStyle, Is.EqualTo(newValues ? HairGradientStyle.Underdye : HairGradientStyle.Split));
            Assert.That(customization.HairGradientOffset, Is.EqualTo(newValues ? 0.65f : 0.35f));
            Assert.That(profile.Appearance.EarsAboveHair, Is.EqualTo(!newValues));
            Assert.That(profile.ErpPreference, Is.EqualTo(newValues ? ErpPreference.No : ErpPreference.Yes));
        });
    }

    private static CharacterCustomization Sample(string speciesName) => new()
    {
        CustomSpeciesName = speciesName,
        HairGradientEnabled = true,
        HairGradientColors = [Color.Red, Color.Blue],
        HairGradientStyle = HairGradientStyle.Split,
        HairGradientOffset = 0.75f,
    };

    private static HumanoidCharacterProfile Profile(string species, CharacterCustomization customization)
    {
        return new HumanoidCharacterProfile
        {
            Name = "Customized Person",
            Species = species,
            Age = 30,
            Appearance = new(Color.Azure, Color.Beige, new()),
        }.WithCustomization(customization);
    }

    [Test]
    public async Task CustomizationRoundTrip()
    {
        var server = Pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var serialization = server.ResolveDependency<ISerializationManager>();
        var log = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        var db = new ServerDbSqlite(() => builder.Options, true, cfg, true, log, serialization, false);

        var user = new NetUserId(new Guid("5d0c8c1e-1f6e-4f7c-9d9e-0c6b2f3a4b5c"));
        var profile = Profile("Human", Sample("Cyborg"));
        await db.InitPrefsAsync(user, profile);

        var preferences = (ServerPreferencesManager) server.ResolveDependency<IServerPreferencesManager>();
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = preferences.ConvertProfiles(prefs!.Profiles.Find(p => p.Slot == 0));
        Assert.That(loaded.Customization, Is.EqualTo(profile.Customization));
    }

    [Test]
    public async Task LegacyFlatMarkingsPreserveIndependentHairAndBeard()
    {
        using var flatMarkings = JsonDocument.Parse("[]");
        var stored = new Content.Server.Database.Profile
        {
            CharacterName = "Legacy markings test",
            FlavorText = string.Empty,
            Species = "Human",
            Age = 30,
            Sex = "Male",
            Gender = "Male",
            EyeColor = Color.Azure.ToHex(),
            SkinColor = Color.Beige.ToHex(),
            Markings = flatMarkings,
            HairName = "HumanHairAfro",
            HairColor = Color.Red.ToHex(),
            FacialHairName = "HumanFacialHairFullbeard",
            FacialHairColor = Color.Blue.ToHex(),
        };

        await Server.WaitAssertion(() =>
        {
            var manager = (ServerPreferencesManager) Server.ResolveDependency<IServerPreferencesManager>();
            var loaded = manager.ConvertProfiles(stored);
            var markings = loaded.Appearance.Markings.Values
                .SelectMany(layers => layers.Values).SelectMany(layer => layer).ToList();
            Assert.That(markings.Select(marking => marking.MarkingId.Id),
                Is.EquivalentTo(new[] { stored.HairName, stored.FacialHairName }));
            Assert.Multiple(() =>
            {
                Assert.That(markings.Single(marking => marking.MarkingId.Id == stored.HairName).MarkingColors,
                    Is.EqualTo(new[] { Color.Red }));
                Assert.That(markings.Single(marking => marking.MarkingId.Id == stored.FacialHairName).MarkingColors,
                    Is.EqualTo(new[] { Color.Blue }));
            });
        });
    }

    [Test]
    public async Task CustomSpeciesNameNeedsTheSpecies()
    {
        var server = Pair.Server;
        await server.WaitAssertion(() =>
        {
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var cfg = server.ResolveDependency<IConfigurationManager>();
            foreach (var species in prototypes.EnumeratePrototypes<SpeciesPrototype>())
            {
                if (!species.RoundStart)
                    continue;

                var validated = Profile(species.ID, Sample("Cyborg")).Customization
                    .Validated(species.CustomName, 32, null);
                Assert.That(validated.CustomSpeciesName, Is.EqualTo(species.CustomName ? "Cyborg" : string.Empty), species.ID);
            }

            // A custom name cannot be another species' name while that is restricted.
            var reptilianName = Loc.GetString(prototypes.Index(Reptilian).Name);
            var human = Sample(reptilianName);
            var restricted = human.Validated(true, 32, [reptilianName]);
            Assert.That(restricted.CustomSpeciesName, Is.Empty);
            Assert.That(cfg, Is.Not.Null);
        });
    }
}
