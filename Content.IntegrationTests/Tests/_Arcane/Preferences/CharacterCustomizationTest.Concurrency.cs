#nullable enable annotations

using System.Linq;
using System.Threading;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Maths;
using Content.Trauma.Common.Knowledge;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    private static PoolSettings ConcurrencyLobby => new() { InLobby = true };

    private static HumanoidCharacterProfile ConcurrentOoc(HumanoidCharacterProfile profile, string text)
    {
        var flavor = profile.ExtendedFlavor.Clone();
        flavor.Ooc = text;
        return profile.WithExtendedFlavor(flavor);
    }

    private static HumanoidCharacterProfile ConcurrentHairColor(HumanoidCharacterProfile profile, int occurrence, Color color)
    {
        var appearance = profile.Appearance.Clone();
        var layer = appearance.Markings["Head"][HumanoidVisualLayers.Hair];
        layer[occurrence] = layer[occurrence].WithColor(color);
        return profile.WithCharacterAppearance(appearance);
    }

    [TestCase("P.R.T.C.L - 408", "PRTCL - 408")]
    [TestCase("S.T.B.L.T - 156", "STBLT - 156")]
    [PairConfig(nameof(ConcurrencyLobby))]
    public async Task EditorMergesDisjointFieldsAndReloadsConflicts(string rawName, string displayedName)
    {
        var user = Client.User!.Value;
        var clientPrefs = Client.Resolve<IClientPreferencesManager>();
        var serverPrefs = Server.Resolve<IServerPreferencesManager>();
        var database = Server.Resolve<IServerDbManager>();
        var manager = (ServerPreferencesManager) serverPrefs;
        var seed = ConcurrentOoc(clientPrefs.Preferences.Characters[0].WithName(rawName), "");
        await database.SaveCharacterSlotAsync(user, seed, 0);
        var session = Server.PlayerMan.GetSessionById(user);
        Task loading = Task.CompletedTask;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.RestrictedNames, true);
            loading = serverPrefs.LoadData(session, default);
        });
        await loading;
        await Server.WaitPost(() => serverPrefs.FinishLoad(session));
        await Pair.RunTicksSync(10);
        await PoolManager.WaitUntil(Client, () => clientPrefs.Preferences.Characters[0].Name == displayedName);
        Assert.That((await database.GetPlayerPreferencesAsync(user, default))!.Profiles.Single(profile => profile.Slot == 0).CharacterName,
            Is.EqualTo(rawName), "Displaying the sanitized name must not rewrite its raw value.");

        var responses = 0;
        void Received() => Interlocked.Increment(ref responses);
        try
        {
            var original = clientPrefs.Preferences.Characters[0];
            var originalToken = clientPrefs.GetProfileSaveToken(0);
            var remote = ConcurrentOoc(original, "A separately accepted fictional OOC edit.");
            await database.SaveCharacterSlotAsync(user, remote, 0);
            await Client.WaitPost(() =>
            {
                clientPrefs.OnServerDataLoaded += Received;
                var proposal = original.WithName("Concurrent Fictional Person");
                clientPrefs.UpdateCharacter(proposal, 0);
                clientPrefs.UpdateCharacter(proposal, 0);
            });
            await Pair.RunTicksSync(10);
            await PoolManager.WaitUntil(Client, () => Volatile.Read(ref responses) >= 2);
            await Pair.RunTicksSync(10);
            await Client.WaitPost(() => clientPrefs.OnServerDataLoaded -= Received);
            var merged = clientPrefs.Preferences.Characters[0];
            var mergedStored = (await database.GetPlayerPreferencesAsync(user, default))!.Profiles.Single(profile => profile.Slot == 0);
            Assert.Multiple(() =>
            {
                Assert.That(responses, Is.EqualTo(2));
                Assert.That(merged.Name, Is.EqualTo("Concurrent Fictional Person"));
                Assert.That(merged.ExtendedFlavor.Ooc, Is.EqualTo(remote.ExtendedFlavor.Ooc));
                Assert.That(serverPrefs.GetPreferences(user).Characters[0].MemberwiseEquals(merged), Is.True);
                Assert.That(manager.ConvertProfiles(mergedStored).MemberwiseEquals(merged), Is.True);
            });

            Assert.That(clientPrefs.GetProfileSaveToken(0), Is.Not.EqualTo(originalToken));
            await Client.WaitPost(() => clientPrefs.UpdateCharacter(
                original.WithName("Outdated Editor Proposal"), 0, originalToken));
            await Pair.RunTicksSync(10);
            await PoolManager.WaitUntil(Client, () => clientPrefs.Preferences.Characters[0].Name == merged.Name);
            Assert.That(serverPrefs.GetPreferences(user).Characters[0].MemberwiseEquals(merged), Is.True);

            var accepted = merged.WithName("Remote Fictional Person");
            await database.SaveCharacterSlotAsync(user, accepted, 0);
            await Client.WaitPost(() => clientPrefs.UpdateCharacter(merged.WithName("Stale Fictional Person"), 0));
            await Pair.RunTicksSync(10);
            await PoolManager.WaitUntil(Client, () => clientPrefs.Preferences.Characters[0].Name == accepted.Name);
            var stored = await database.GetPlayerPreferencesAsync(user, default);
            Assert.Multiple(() =>
            {
                Assert.That(clientPrefs.Preferences.Characters[0].MemberwiseEquals(accepted), Is.True);
                Assert.That(serverPrefs.GetPreferences(user).Characters[0].MemberwiseEquals(accepted), Is.True);
                Assert.That(manager.ConvertProfiles(stored!.Profiles.Single(profile => profile.Slot == 0)).MemberwiseEquals(accepted), Is.True);
            });
        }
        finally
        {
            await Client.WaitPost(() => clientPrefs.OnServerDataLoaded -= Received);
        }
    }

    [Test]
    [PairConfig(nameof(ConcurrencyLobby))]
    public async Task StaleDeleteRetainsConcurrentEditAndRequiresFreshIntent()
    {
        var pair = Pair;
        var client = pair.Client;
        var user = client.User!.Value;
        var preferences = client.Resolve<IClientPreferencesManager>();
        var database = pair.Server.Resolve<IServerDbManager>();
        await client.WaitPost(() => preferences.CreateCharacter(
            ((HumanoidCharacterProfile) preferences.Preferences.Characters[0]).WithName("Fictional Delete Fixture")));
        await pair.RunTicksSync(10);
        Assert.That(preferences.Preferences.Characters.ContainsKey(1), Is.True);
        var held = (HumanoidCharacterProfile) preferences.Preferences.Characters[1];
        var accepted = ConcurrentOoc(held, "An accepted edit after the delete baseline.");
        await database.SaveCharacterSlotAsync(user, accepted, 1);
        await client.WaitPost(() => preferences.DeleteCharacter(1));
        await pair.RunTicksSync(10);
        var stored = await database.GetPlayerPreferencesAsync(user, default);
        Assert.That(stored!.Profiles.Any(profile => profile.Slot == 1), Is.True,
            "A stale delete must retain the concurrently edited character slot.");
        Assert.That(((ServerPreferencesManager) pair.Server.Resolve<IServerPreferencesManager>()).ConvertProfiles(stored.Profiles.Single(profile => profile.Slot == 1)).ExtendedFlavor.Ooc, Is.EqualTo(accepted.ExtendedFlavor.Ooc));
        await PoolManager.WaitUntil(client, () => preferences.Preferences.Characters.ContainsKey(1));
        Assert.That(preferences.Preferences.Characters[1].ExtendedFlavor.Ooc, Is.EqualTo(accepted.ExtendedFlavor.Ooc));
        await client.WaitPost(() => preferences.DeleteCharacter(1));
        await pair.RunTicksSync(10);
        stored = await database.GetPlayerPreferencesAsync(user, default);
        Assert.That(stored!.Profiles.Any(profile => profile.Slot == 1), Is.False, "A fresh delete intent must be accepted.");
    }


    [Test]
    public async Task ProfileBaselinesRetainDetachedEditableValues()
    {
        var database = Server.Resolve<IServerDbManager>();
        var user = Client.User!.Value;
        var raw = (await database.GetPlayerPreferencesAsync(user, default))!.Profiles.Single(profile => profile.Slot == 0);
        var manager = (ServerPreferencesManager) Server.Resolve<IServerPreferencesManager>();
        var canonical = manager.ConvertProfiles(raw);
        var role = new RoleLoadout("ConcurrencyFixtureRole") { EntityName = "Fictional loadout name" };
        role.SelectedLoadouts["ConcurrencyFixtureGroup"] = [new Loadout { Prototype = "ConcurrencyFixtureLoadout" }];
        var shown = canonical.WithLoadout(role).WithKnowledge(new KnowledgeProfile(canonical.Knowledge));
        shown.Appearance.Markings["ConcurrencyFixtureOrgan"] = new()
        {
            [HumanoidVisualLayers.Tail] = [new Marking("ConcurrencyFixtureMarking", [Color.Aqua])],
        };
        shown.Knowledge.Mastery["ConcurrencyFixtureKnowledge"] = 7;
        var held = database.CreateProfileEditBaseline(raw, shown, canonical, 0);
        var markingSnapshot = held.Presented.OrganMarkings!.RootElement.GetRawText();
        var canonicalSnapshot = held.CanonicalStored.OrganMarkings!.RootElement.GetRawText();

        shown.Loadouts["ConcurrencyFixtureRole"].SelectedLoadouts.Clear();
        shown.Loadouts["ConcurrencyFixtureRole"].EntityName = "Sanitized live value";
        shown.Appearance.Markings.Clear();
        shown.Knowledge.Mastery.Clear();
        canonical.Appearance.Markings.Clear();
        var heldRole = held.Presented.Loadouts.Single(item => item.RoleName == "ConcurrencyFixtureRole");
        Assert.Multiple(() =>
        {
            Assert.That(heldRole.EntityName, Is.EqualTo("Fictional loadout name"));
            Assert.That(heldRole.Groups.Single().Loadouts.Single().LoadoutName, Is.EqualTo("ConcurrencyFixtureLoadout"));
            Assert.That(held.Presented.OrganMarkings.RootElement.GetRawText(), Is.EqualTo(markingSnapshot));
            Assert.That(held.CanonicalStored.OrganMarkings.RootElement.GetRawText(), Is.EqualTo(canonicalSnapshot));
            Assert.That(held.Presented.KnowledgeMastery["ConcurrencyFixtureKnowledge"], Is.EqualTo(7));
            Assert.That(held.CanonicalStored.KnowledgeMastery.ContainsKey("ConcurrencyFixtureKnowledge"), Is.False);
            Assert.That(held.Stored.KnowledgeMastery.ContainsKey("ConcurrencyFixtureKnowledge"), Is.False);
        });
    }

    [Test]
    [Explicit("Uses a dedicated temporary PostgreSQL concurrency database.")]
    public async Task SharedPostgresConcurrentProfileWrites()
    {
        var database = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_DATABASE");
        var password = Environment.GetEnvironmentVariable("ARCANE_DB_TEST_PASSWORD");
        Assert.That(database, Does.StartWith("arcane_concurrency_new_"));
        Assert.That(password, Is.Not.Null.And.Not.Empty);
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = PostgresFixturePort, Database = database, Username = PostgresFixtureUser, Password = password,
        };
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var serialization = Server.ResolveDependency<ISerializationManager>();
        var log = Server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var options = new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(connection.ConnectionString).Options;
        var first = new ServerDbPostgres(options, connection.ConnectionString, cfg, log, log, serialization);
        var manager = (ServerPreferencesManager) Server.ResolveDependency<IServerPreferencesManager>();
        var user = new NetUserId(Guid.Parse("44444444-4444-4444-8444-444444444444"));
        HumanoidCharacterProfile initial = null!;
        await Server.WaitAssertion(() => initial = HumanoidCharacterProfile.RandomWithSpecies("Human").WithName("Fictional Concurrency Fixture"));
        if (await first.GetPlayerPreferencesAsync(user) == null)
            await first.InitPrefsAsync(user, initial);
        else
            await first.SaveCharacterSlotAsync(user, initial, 0);
        await first.SaveCharacterSlotAsync(user, initial.WithName("Fictional Second Slot"), 1);
        var second = new ServerDbPostgres(options, connection.ConnectionString, cfg, log, log, serialization);

        async Task<Content.Server.Database.Profile> Read(ServerDbPostgres writer, int slot = 0)
            => (await writer.GetPlayerPreferencesAsync(user))!.Profiles.Single(profile => profile.Slot == slot);
        HumanoidCharacterProfile Presented(Content.Server.Database.Profile profile) => manager.ConvertProfiles(profile);
        ProfileEditBaseline Baseline(Content.Server.Database.Profile profile, HumanoidCharacterProfile? shown = null)
            => first.CreateProfileEditBaseline(profile, shown ?? Presented(profile), Presented(profile), profile.Slot);
        Task<ProfileSaveOutcome> Save(ServerDbPostgres writer, Content.Server.Database.Profile original,
            HumanoidCharacterProfile proposed, ProfileEditBaseline? baseline = null)
            // The real loader must work without a game-thread IoC context, as RunDbCommand uses Task.Run.
            => Task.Run(() => writer.TrySaveCharacterSlotAsync(user, proposed, original.Slot, baseline ?? Baseline(original), manager.ConvertProfiles));

        foreach (var (rawName, displayedName) in new[]
        {
            ("P.R.T.C.L - 408", "PRTCL - 408"),
            ("S.T.B.L.T - 156", "STBLT - 156"),
        })
        {
            await first.SaveCharacterSlotAsync(user, initial.WithName(rawName), 0);
            var normalizedOriginal = await Read(first);
            var normalizedShown = Presented(normalizedOriginal).WithName(displayedName);
            var normalizedBaseline = Baseline(normalizedOriginal, normalizedShown);
            await second.SaveCharacterSlotAsync(user, ConcurrentOoc(normalizedShown, "Normalized foreign OOC"), 0);
            var normalizedProposal = normalizedShown.WithName("Accepted Normalized Baseline");
            var normalizedOutcome = await Save(first, normalizedOriginal, normalizedProposal, normalizedBaseline);
            Assert.That(normalizedOutcome, Is.EqualTo(ProfileSaveOutcome.Saved),
                $"A stored {rawName} displayed as {displayedName} is still the same read baseline.");
            var normalizedLoaded = Presented(await Read(first));
            Assert.That((normalizedLoaded.Name, normalizedLoaded.ExtendedFlavor.Ooc),
                Is.EqualTo((normalizedProposal.Name, "Normalized foreign OOC")));
            var normalizedVersion = await ConcurrencyXmin(connection.ConnectionString, user);
            Assert.That(await Save(first, normalizedOriginal, normalizedProposal, normalizedBaseline), Is.EqualTo(ProfileSaveOutcome.Unchanged));
            Assert.That(await ConcurrencyXmin(connection.ConnectionString, user), Is.EqualTo(normalizedVersion));
            var beforeThird = await Read(first);
            await second.SaveCharacterSlotAsync(user, Presented(beforeThird).WithName("True Third Name"), 0);
            Assert.That(await Save(first, beforeThird, Presented(beforeThird).WithName("Rejected Stale Third Name")),
                Is.EqualTo(ProfileSaveOutcome.Conflict));
            Assert.That(Presented(await Read(first)).Name, Is.EqualTo("True Third Name"));
        }

        var a = await Read(first);
        var b = await Read(second);
        Assert.That(await Save(first, a, Presented(a).WithName("Accepted Concurrent Name")), Is.EqualTo(ProfileSaveOutcome.Saved));
        Assert.That(await Save(second, b, ConcurrentOoc(Presented(b), "Accepted Concurrent OOC")), Is.EqualTo(ProfileSaveOutcome.Saved));
        var loaded = Presented(await Read(first));
        Assert.That((loaded.Name, loaded.ExtendedFlavor.Ooc), Is.EqualTo(("Accepted Concurrent Name", "Accepted Concurrent OOC")));

        a = await Read(first);
        b = await Read(second);
        var proposal = Presented(a).WithName("Accepted Single Field");
        Assert.That(await Save(first, a, proposal), Is.EqualTo(ProfileSaveOutcome.Saved));
        Assert.That(await Save(second, b, Presented(b).WithName("Rejected Stale Field")), Is.EqualTo(ProfileSaveOutcome.Conflict));
        Assert.That(Presented(await Read(second)).Name, Is.EqualTo(proposal.Name));
        var version = await ConcurrencyXmin(connection.ConnectionString, user);
        Assert.That(await Save(first, a, proposal), Is.EqualTo(ProfileSaveOutcome.Unchanged));
        Assert.That(await ConcurrencyXmin(connection.ConnectionString, user), Is.EqualTo(version), "A retry must not physically update the profile.");

        a = await Read(first);
        b = await Read(second);
        var outcomes = await Task.WhenAll(Save(first, a, Presented(a).WithName("Parallel Fictional Name")),
            Save(second, b, Presented(b).WithAge(41)));
        Assert.That(outcomes, Is.All.EqualTo(ProfileSaveOutcome.Saved));
        loaded = Presented(await Read(first));
        Assert.That((loaded.Name, loaded.Age), Is.EqualTo(("Parallel Fictional Name", 41)));

        a = await Read(first);
        b = await Read(second);
        outcomes = await Task.WhenAll(Save(first, a, Presented(a).WithName("First Same Field")),
            Save(second, b, Presented(b).WithName("Second Same Field")));
        Assert.That(outcomes.Count(outcome => outcome == ProfileSaveOutcome.Saved), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == ProfileSaveOutcome.Conflict), Is.EqualTo(1));

        a = await Read(first);
        b = await Read(second, 1);
        outcomes = await Task.WhenAll(Save(first, a, ConcurrentOoc(Presented(a), "Slot Zero Accepted OOC")),
            Save(second, b, Presented(b).WithName("Slot One Accepted Name")));
        Assert.That(outcomes, Is.All.EqualTo(ProfileSaveOutcome.Saved));
        Assert.That(Presented(await Read(first)).ExtendedFlavor.Ooc, Is.EqualTo("Slot Zero Accepted OOC"));
        Assert.That(Presented(await Read(first, 1)).Name, Is.EqualTo("Slot One Accepted Name"));

        await using (var context = new PostgresServerDbContext(options))
        {
            var raw = await context.Profile.Include(profile => profile.Preference).Include(profile => profile.Traits)
                .SingleAsync(profile => profile.Preference.UserId == user.UserId && profile.Slot == 0);
            raw.Traits.Add(new Trait { TraitName = "ConcurrencyUnknownTrait" });
            raw.KnowledgeMastery["ConcurrencyUnknownKnowledge"] = 7;
            await context.SaveChangesAsync();
        }
        a = await Read(first);
        var shown = Presented(a).WithoutTraitPreference(new ProtoId<TraitPrototype>("ConcurrencyUnknownTrait"), SProtoMan);
        Assert.That(await Save(first, a, shown.WithName("Known Fictional Edit"), Baseline(a, shown)), Is.EqualTo(ProfileSaveOutcome.Saved));
        a = await Read(first);
        Assert.That(a.Traits.Select(trait => trait.TraitName), Does.Contain("ConcurrencyUnknownTrait"));
        Assert.That(a.KnowledgeMastery["ConcurrencyUnknownKnowledge"], Is.EqualTo(7));

        // Establish raw extra/unsupported entries through the existing authoritative fixture writer.
        var appearance = initial.Appearance.Clone();
        appearance.Markings.Clear();
        appearance.Markings["Head"] = new()
        {
            [HumanoidVisualLayers.Hair] =
            [
                new Marking("HumanHairAfro", new[] { Color.Red }) { IsChildMarking = true },
                new Marking("HumanHairAfro", new[] { Color.Blue }),
            ],
        };
        appearance.Markings["ConcurrencyUnknownOrgan"] = new()
        {
            [HumanoidVisualLayers.Tail] = [new Marking("ConcurrencyUnknownMarking", new[] { Color.Aqua })],
        };
        await first.SaveCharacterSlotAsync(user, initial.WithCharacterAppearance(appearance), 0);
        a = await Read(first);
        var projectedAppearance = Presented(a).Appearance.Clone();
        projectedAppearance.Markings.Remove("ConcurrencyUnknownOrgan");
        projectedAppearance.Markings["Head"][HumanoidVisualLayers.Hair].RemoveAt(1);
        var projected = Presented(a).WithCharacterAppearance(projectedAppearance);
        // Clone shares nested marking lists; capture the immutable displayed baseline before editing.
        var projectedBaseline = Baseline(a, projected);
        var recolored = ConcurrentHairColor(projected, 0, Color.Green);
        Assert.That(await Save(first, a, recolored, projectedBaseline), Is.EqualTo(ProfileSaveOutcome.Saved));
        loaded = Presented(await Read(first));
        var hair = loaded.Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
        Assert.Multiple(() =>
        {
            Assert.That(hair.Count, Is.EqualTo(2), "A hidden extra occurrence must survive editing the primary.");
            Assert.That(hair[0].MarkingColors[0], Is.EqualTo(Color.Green));
            Assert.That(hair[0].IsChildMarking, Is.True);
            Assert.That(hair[1].MarkingColors[0], Is.EqualTo(Color.Blue));
            Assert.That(loaded.Appearance.Markings["ConcurrencyUnknownOrgan"][HumanoidVisualLayers.Tail][0].MarkingId.Id,
                Is.EqualTo("ConcurrencyUnknownMarking"));
        });
        a = await Read(first);
        b = await Read(second);
        outcomes = await Task.WhenAll(Save(first, a, ConcurrentHairColor(Presented(a), 0, Color.Black)),
            Save(second, b, ConcurrentHairColor(Presented(b), 1, Color.White)));
        Assert.That(outcomes, Is.All.EqualTo(ProfileSaveOutcome.Saved));
        hair = Presented(await Read(first)).Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
        Assert.That(hair.Select(marking => marking.MarkingColors[0]), Is.EqualTo(new[] { Color.Black, Color.White }));
        a = await Read(first);
        b = await Read(second);
        Assert.That(await Save(first, a, ConcurrentHairColor(Presented(a), 0, Color.Red)), Is.EqualTo(ProfileSaveOutcome.Saved));
        Assert.That(await Save(second, b, ConcurrentHairColor(Presented(b), 0, Color.Yellow)), Is.EqualTo(ProfileSaveOutcome.Conflict));
        hair = Presented(await Read(first)).Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
        Assert.That(hair.Select(marking => marking.MarkingColors[0]), Is.EqualTo(new[] { Color.Red, Color.White }));

        var editing = (await first.GetProfileEditingDataAsync(user))!;
        var deleting = editing.Preferences.Profiles.Single(profile => profile.Slot == 1);
        var deleteBaseline = first.CreateProfileEditBaseline(deleting, Presented(deleting), Presented(deleting), 1, editing.Versions[1]);
        await second.SaveCharacterSlotAsync(user, ConcurrentOoc(Presented(deleting), "Accepted Before Delete"), 1);
        Assert.That(await first.TryDeleteCharacterSlotAsync(user, 1, deleteBaseline), Is.EqualTo(ProfileSaveOutcome.Conflict));
        Assert.That(Presented(await Read(first, 1)).ExtendedFlavor.Ooc, Is.EqualTo("Accepted Before Delete"));
        editing = (await first.GetProfileEditingDataAsync(user))!;
        deleting = editing.Preferences.Profiles.Single(profile => profile.Slot == 1);
        deleteBaseline = first.CreateProfileEditBaseline(deleting, Presented(deleting), Presented(deleting), 1, editing.Versions[1]);
        Assert.That(await first.TryDeleteCharacterSlotAsync(user, 1, deleteBaseline), Is.EqualTo(ProfileSaveOutcome.Saved));
        Assert.That(await first.TryDeleteCharacterSlotAsync(user, 1, deleteBaseline), Is.EqualTo(ProfileSaveOutcome.Unchanged));
    }

    private static async Task<string> ConcurrencyXmin(string connectionString, NetUserId user)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT profile.xmin::text FROM profile JOIN preference USING(preference_id) WHERE user_id = @user AND slot = 0", connection);
        command.Parameters.AddWithValue("user", user.UserId);
        return (string) (await command.ExecuteScalarAsync())!;
    }
}
