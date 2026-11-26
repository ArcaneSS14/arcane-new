// Arcane-Start
using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class SharedBodyMarkingsCompatibilityTest : GameTest
{
    [Test]
    public async Task FlatBodyEditsRetainOrgansColorsOrderAndMetadata()
    {
        await Server.WaitAssertion(() =>
        {
            var manager = (ServerPreferencesManager)Server.ResolveDependency<IServerPreferencesManager>();
            var stored = Fixture();
            var originalJson = stored.OrganMarkings!.RootElement.GetRawText();
            var initial = manager.ConvertProfiles(stored).Appearance.Markings;
            var extraChest = initial["FixtureExtraOrgan"][HumanoidVisualLayers.Chest].Single();
            var extraTail = initial["FixtureExtraOrgan"][HumanoidVisualLayers.Tail].Single();
            SetFlat(stored,
                "TattooHiveChest@#010203", "TattooNightlingChest@#ABCDEF", "TattooHiveChest@#765432",
                "FixtureUnknownChest@#334455", "FixtureUnknownTail@#556677", "TattooCampbellLeftArm@#667788");

            var edited = manager.ConvertProfiles(stored).Appearance.Markings;
            var chest = edited["Torso"][HumanoidVisualLayers.Chest];
            Assert.Multiple(() =>
            {
                Assert.That(chest.Select(marking => marking.MarkingId.Id),
                    Is.EqualTo(new[] { "TattooNightlingChest", "TattooHiveChest", "FixtureUnknownChest" }));
                Assert.That(chest[0].IsChildMarking, Is.True);
                Assert.That(chest[1].MarkingColors[0], Is.EqualTo(Color.FromHex("#765432")));
                Assert.That(chest[1].IsChildMarking, Is.False);
                Assert.That(edited["FixtureExtraOrgan"][HumanoidVisualLayers.Chest].Single(), Is.EqualTo(extraChest));
                Assert.That(edited["FixtureExtraOrgan"][HumanoidVisualLayers.Chest].Single().IsChildMarking, Is.True);
                Assert.That(edited["FixtureExtraOrgan"][HumanoidVisualLayers.Tail].Single(), Is.EqualTo(extraTail));
                Assert.That(edited.Values.SelectMany(layers => layers.GetValueOrDefault(HumanoidVisualLayers.LArm) ?? [])
                    .Select(marking => marking.MarkingId.Id), Does.Contain("TattooCampbellLeftArm"));
                Assert.That(edited["Head"][HumanoidVisualLayers.Hair].Single().MarkingId.Id, Is.EqualTo("HumanHairAfro"));
                Assert.That(edited["Head"][HumanoidVisualLayers.FacialHair].Single().MarkingColors[0], Is.EqualTo(Color.FromHex("#AABBCC")));
                Assert.That(stored.OrganMarkings.RootElement.GetRawText(), Is.EqualTo(originalJson),
                    "Loading must not mutate the borrowed persisted document.");
            });

            SetFlat(stored, "TattooHiveChest@#123456", "FixtureUnknownChest@#334455",
                "TattooHiveChest@#010203", "FixtureUnknownTail@#556677");
            var deleted = manager.ConvertProfiles(stored).Appearance.Markings;
            Assert.That(deleted["Torso"][HumanoidVisualLayers.Chest].Select(marking => marking.MarkingId.Id),
                Does.Not.Contain("TattooNightlingChest"));
            SetFlat(stored);
            var cleared = manager.ConvertProfiles(stored).Appearance.Markings;
            Assert.That(cleared["Torso"][HumanoidVisualLayers.Chest].Select(marking => marking.MarkingId.Id),
                Is.EqualTo(new[] { "FixtureUnknownChest" }));
            Assert.That(cleared["FixtureExtraOrgan"][HumanoidVisualLayers.Chest].Single(), Is.EqualTo(extraChest));
            Assert.That(cleared["FixtureExtraOrgan"][HumanoidVisualLayers.Tail].Single(), Is.EqualTo(extraTail));
        });
    }

    [Test]
    public async Task DuplicateIdsKeepTheirOwnColorsAndChildMetadata()
    {
        await Server.WaitAssertion(() =>
        {
            var stored = Fixture();
            stored.OrganMarkings = JsonDocument.Parse("""
                {"Torso":{"Chest":[
                    {"markingId":"TattooHiveChest","markingColor":["#111111"],"isChildMarking":true},
                    {"markingId":"TattooHiveChest","markingColor":["#222222"]}]},
                 "FixtureExtraOrgan":{"Chest":[
                    {"markingId":"TattooHiveChest","markingColor":["#333333"],"isChildMarking":true}]}}
                """);
            SetFlat(stored, "TattooHiveChest@#333333", "TattooHiveChest@#222222", "TattooHiveChest@#AAAAAA");
            var manager = (ServerPreferencesManager)Server.ResolveDependency<IServerPreferencesManager>();
            var loaded = manager.ConvertProfiles(stored).Appearance.Markings;
            var chest = loaded["Torso"][HumanoidVisualLayers.Chest];
            Assert.That(chest.Count, Is.EqualTo(2));
            Assert.That(chest[0].MarkingColors[0], Is.EqualTo(Color.FromHex("#222222")));
            Assert.That(chest[0].IsChildMarking, Is.False);
            Assert.That(chest[1].MarkingColors[0], Is.EqualTo(Color.FromHex("#AAAAAA")));
            Assert.That(chest[1].IsChildMarking, Is.True);
            Assert.That(loaded["FixtureExtraOrgan"][HumanoidVisualLayers.Chest].Single().MarkingColors[0],
                Is.EqualTo(Color.FromHex("#333333")));
            Assert.That(loaded["FixtureExtraOrgan"][HumanoidVisualLayers.Chest].Single().IsChildMarking, Is.True);
        });
    }

    [Test]
    public async Task MissingOrMalformedFlatProjectionDoesNotDeleteOrganData()
    {
        await Server.WaitAssertion(() =>
        {
            var manager = (ServerPreferencesManager)Server.ResolveDependency<IServerPreferencesManager>();
            var stored = Fixture();
            foreach (var document in new JsonDocument[]
            {
                null, JsonDocument.Parse("false"), JsonSerializer.SerializeToDocument(new[] { "invalid" }),
                JsonSerializer.SerializeToDocument(new[] { "@#123456" }),
                JsonSerializer.SerializeToDocument(new[] { "TattooHiveChest@invalid-color" }),
            })
            {
                stored.Markings = document;
                var loaded = manager.ConvertProfiles(stored).Appearance.Markings;
                Assert.That(loaded["Torso"][HumanoidVisualLayers.Chest].Select(marking => marking.MarkingId.Id),
                    Is.EqualTo(new[] { "TattooHiveChest", "TattooNightlingChest", "FixtureUnknownChest" }));
            }
        });
    }

    private static void SetFlat(Content.Server.Database.Profile profile, params string[] markings)
        => profile.Markings = JsonSerializer.SerializeToDocument(markings);

    private static Content.Server.Database.Profile Fixture()
    {
        var profile = new Content.Server.Database.Profile
        {
            CharacterName = "Fixture Body", FlavorText = string.Empty, Species = "Human", Age = 30,
            Sex = "Male", Gender = "Male", Voice = "MaleHuman", TtsVoice = "Jackie",
            HairName = "HumanHairAfro", HairColor = "#112233", FacialHairName = "HumanFacialHairAbe",
            FacialHairColor = "#AABBCC", EyeColor = "#000000", SkinColor = "#FFFFFF",
            OrganMarkings = JsonDocument.Parse("""
                {"Head":{"Hair":[{"markingId":"HumanHairAfro","markingColor":["#112233"]}],
                         "FacialHair":[{"markingId":"HumanFacialHairAbe","markingColor":["#AABBCC"]}]},
                 "Torso":{"Chest":[
                    {"markingId":"TattooHiveChest","markingColor":["#123456"]},
                    {"markingId":"TattooNightlingChest","markingColor":["#ABCDEF"],"isChildMarking":true},
                    {"markingId":"FixtureUnknownChest","markingColor":["#334455"],"isChildMarking":true}]},
                 "FixtureExtraOrgan":{"Chest":[
                    {"markingId":"TattooHiveChest","markingColor":["#010203"],"isChildMarking":true}],
                    "Tail":[{"markingId":"FixtureUnknownTail","markingColor":["#556677"],"isChildMarking":true}]}}
                """),
        };
        SetFlat(profile, "HumanHairAfro@#112233", "HumanFacialHairAbe@#AABBCC", "TattooHiveChest@#123456",
            "TattooNightlingChest@#ABCDEF", "FixtureUnknownChest@#334455", "TattooHiveChest@#010203", "FixtureUnknownTail@#556677");
        return profile;
    }
}
// Arcane-End
