using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class SharedLegacySpeciesCompatibilityTest : GameTest
{
    [TestCase("Felinid", "MobFelinid", "MobFelinidDummy", "Felinetailstripes", "Tail", HumanoidVisualLayers.Tail)]
    [TestCase("Harpy", "MobHarpy", "MobHarpyDummy", "PointyEarsStandard", "Head", HumanoidVisualLayers.HeadSide)]
    [TestCase("Yowie", "MobYowie", "MobYowieDummy", "YowieFurGroin", "Torso", HumanoidVisualLayers.Groin)]
    public async Task LegacyStoredSpeciesRemainsPlayable(string speciesId, string mobId, string dollId,
        string markingId, string organ, HumanoidVisualLayers layer)
    {
        var map = await Pair.CreateTestMap();
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var manager = (ServerPreferencesManager) Server.ResolveDependency<IServerPreferencesManager>();
        var markings = Server.ResolveDependency<MarkingManager>();
        using var flat = JsonSerializer.SerializeToDocument(new[] { $"{markingId}@#334455" });
        await Server.WaitAssertion(() =>
        {
            var species = prototypes.Index<SpeciesPrototype>(speciesId);
            Assert.That(species.RoundStart, Is.True);
            Assert.That(species.Prototype.Id, Is.EqualTo(mobId));
            Assert.That(species.DollPrototype.Id, Is.EqualTo(dollId));

            var restored = manager.ConvertProfiles(new Profile
            {
                Species = speciesId,
                Markings = flat,
                CharacterName = "Fictional legacy character",
                FlavorText = string.Empty,
                Sex = "Male",
                Gender = "Male",
                Age = 30,
                SkinColor = "#BBAA99",
                EyeColor = "#443322",
                HairColor = "#554433",
                FacialHairColor = "#554433",
            });
            Assert.That(restored.Species.Id, Is.EqualTo(speciesId));
            Assert.That(restored.Appearance.Markings[organ][layer].Any(m => m.MarkingId.Id == markingId), Is.True);
            Assert.That(markings.CanBeApplied(speciesId, Sex.Male, prototypes.Index(new ProtoId<MarkingPrototype>(markingId))), Is.True);

            var mob = SSpawnAtPosition(mobId, map.GridCoords);
            var doll = SSpawnAtPosition(dollId, map.GridCoords);
            Assert.That(SEntMan.GetComponent<HumanoidProfileComponent>(mob).Species.Id, Is.EqualTo(speciesId));
            Assert.That(SEntMan.GetComponent<HumanoidProfileComponent>(doll).Species.Id, Is.EqualTo(speciesId));
        });
    }
}
