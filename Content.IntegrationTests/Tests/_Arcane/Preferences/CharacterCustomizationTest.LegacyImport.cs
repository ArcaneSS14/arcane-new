using System.IO;
using System.Linq;
using System.Text;
using Content.Arcane.Common.Preferences;
using Content.Shared.Preferences;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    [Test]
    public async Task HarpyProfileKeepsItsCustomSpeciesName()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Harpy")
                .WithCustomization(new CharacterCustomization { CustomSpeciesName = "Fixture Songbird" });
            var validated = profile.Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
            Assert.That(validated.Customization.CustomSpeciesName, Is.EqualTo("Fixture Songbird"));
        });
    }

    [TestCase("Human", false, "WhiteCane")]
    [TestCase("RemovedForkSpecies", false, "WhiteCane")]
    [TestCase("Human", true, "OffsetCane")]
    public async Task LegacyImportRetainsSupportedValues(string species, bool alreadySelected, string expectedChoice)
    {
        var existingGroup = alreadySelected ? "        AssistiveItems:\n        - prototype: OffsetCane\n" : string.Empty;
        var yaml = $"""
            version: 1
            forkId: another-build
            profile:
              name: Legacy Import
              species: {species}
              age: 30
              sex: Male
              gender: Male
              appearance:
                hair: HumanHairPoofy
                hairColor: '#B28561'
                facialHair: ''
                eyeColor: '#112233'
                skinColor: '#BB9988'
              _loadouts:
                JobPassenger:
                  role: JobPassenger
                  selectedLoadouts:
                    Trinkets:
                    - prototype: WhiteCane
                    - prototype: RemovedSelection
                    PassengerShoes:
                    - prototype: RemovedFootwear
                    - prototype: WinterBoots
            """ + "\n" + existingGroup;
        var session = Server.PlayerMan.GetSessionById(Client.User!.Value);
        await Server.WaitAssertion(() =>
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(yaml));
            var profile = HumanoidCharacterProfile.FromStream(input, session);
            Assert.That(profile.Name, Is.EqualTo("Legacy Import"));
            Assert.That(profile.Species.Id, Is.EqualTo("Human"));
            Assert.That(profile.Appearance.Markings.Values.SelectMany(organ => organ.Values)
                .SelectMany(layer => layer).Select(marking => marking.MarkingId.Id), Does.Contain("HumanHairPoofy"));
            var loadout = profile.Loadouts["JobPassenger"];
            Assert.That(loadout.SelectedLoadouts["AssistiveItems"].Select(item => item.Prototype.Id),
                Is.EqualTo(new[] { expectedChoice }));
            Assert.That(loadout.SelectedLoadouts["PassengerShoes"].Select(item => item.Prototype.Id), Is.EqualTo(new[] { "WinterBoots" }));
            Assert.That(loadout.SelectedLoadouts.Values.SelectMany(group => group).Select(item => item.Prototype.Id),
                Does.Not.Contain("RemovedSelection"));
        });
    }
}
