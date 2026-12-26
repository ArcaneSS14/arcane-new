using System.Linq;
using System.Threading;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;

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

    [TestCase("P.R.T.C.L - 408", "PRTCL - 408")]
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
    public async Task CyrillicNameSurvivesCreateAndReload()
    {
        const string name = "Алёна Соловьёва";
        const int slot = 1;
        var user = Client.User!.Value;
        var clientPrefs = Client.Resolve<IClientPreferencesManager>();
        var serverPrefs = Server.Resolve<IServerPreferencesManager>();
        var database = Server.Resolve<IServerDbManager>();
        var session = Server.PlayerMan.GetSessionById(user);
        var restrictedNames = Content.Shared.CCVar.CCVars.RestrictedNames;
        var wasRestricted = Server.CfgMan.GetCVar(restrictedNames);

        await Server.WaitPost(() => Server.CfgMan.SetCVar(restrictedNames, true));
        await Pair.RunTicksSync(5);
        try
        {
            await Client.WaitPost(() => clientPrefs.CreateCharacter(clientPrefs.Preferences.Characters[0].WithName(name)));
            await PoolManager.WaitUntil(Server, () => serverPrefs.GetPreferences(user).Characters.ContainsKey(slot), maxTicks: 60);

            Assert.That(serverPrefs.GetPreferences(user).Characters[slot].Name, Is.EqualTo(name));
            var stored = await database.GetPlayerPreferencesAsync(user, default);
            Assert.That(stored!.Profiles.Single(profile => profile.Slot == slot).CharacterName, Is.EqualTo(name));

            Task loading = Task.CompletedTask;
            await Server.WaitPost(() => { loading = serverPrefs.LoadData(session, default); });
            await loading;
            await Server.WaitPost(() => serverPrefs.FinishLoad(session));
            await Pair.RunTicksSync(5);

            Assert.That(serverPrefs.GetPreferences(user).Characters[slot].Name, Is.EqualTo(name));
            Assert.That(clientPrefs.Preferences.Characters[slot].Name, Is.EqualTo(name));
        }
        finally
        {
            if (clientPrefs.Preferences.Characters.ContainsKey(slot))
            {
                await Client.WaitPost(() => clientPrefs.DeleteCharacter(slot));
                await PoolManager.WaitUntil(Server, () => !serverPrefs.GetPreferences(user).Characters.ContainsKey(slot), maxTicks: 60);
            }
            await Server.WaitPost(() => Server.CfgMan.SetCVar(restrictedNames, wasRestricted));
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
}
