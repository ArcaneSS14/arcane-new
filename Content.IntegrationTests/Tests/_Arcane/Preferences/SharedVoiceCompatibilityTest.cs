// Arcane-Start
using Content.IntegrationTests.Fixtures;
using Content.Server.Preferences.Managers;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class SharedVoiceCompatibilityTest : GameTest
{
    [Test]
    public async Task SelectedSoundUsesTheEmotePrototypeKind()
    {
        var server = Pair.Server;
        var manager = (ServerPreferencesManager)server.ResolveDependency<IServerPreferencesManager>();
        await server.WaitAssertion(() =>
        {
            var stored = new Content.Server.Database.Profile
            {
                CharacterName = "Fixture Sound", FlavorText = string.Empty,
                Species = "Human", Sex = "Male", Gender = "Male", Age = 30,
                Voice = "FemaleHuman", TtsVoice = "Jackie",
                HairName = "HairBald", HairColor = "#000000",
                FacialHairName = "FacialHairShaved", FacialHairColor = "#000000",
                EyeColor = "#000000", SkinColor = "#FFFFFF",
            };
            var loaded = manager.ConvertProfiles(stored);
            Assert.That(loaded.Voice.Id, Is.EqualTo("FemaleHuman"),
                "A valid non-default emote sound is not an entity prototype.");
            Assert.That(loaded.TtsVoice.Id, Is.EqualTo("Jackie"));

            stored.Voice = "FixtureUnknownSound";
            Assert.That(manager.ConvertProfiles(stored).Voice.Id, Is.EqualTo("MaleHuman"));
            stored.Voice = null;
            Assert.That(manager.ConvertProfiles(stored).Voice.Id, Is.EqualTo("MaleHuman"));
        });
    }
}
// Arcane-End
