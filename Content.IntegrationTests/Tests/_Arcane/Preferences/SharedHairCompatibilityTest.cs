// Arcane-Start
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class SharedHairCompatibilityTest : GameTest
{
    [Test]
    public async Task LegacyHairScalarsReconcileOnlyTheirOwnLayers()
    {
        var server = Pair.Server;
        var manager = (ServerPreferencesManager)server.ResolveDependency<IServerPreferencesManager>();
        await server.WaitAssertion(() =>
        {
            var stored = Fixture();
            var initial = manager.ConvertProfiles(stored);
            var initialHair = initial.Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
            Assert.That(initialHair.Count, Is.EqualTo(2));
            Assert.That(initialHair[0].MarkingColors, Is.EqualTo(new[] { Color.FromHex("#112233"), Color.FromHex("#334455") }));

            // Choosing a style already present as a secondary mark must still update
            // the primary, while retaining the existing secondary occurrence.
            stored.HairName = "HumanHairAfro2";
            stored.HairColor = "#556677";
            var repeated = manager.ConvertProfiles(stored).Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
            Assert.That(repeated[0].MarkingId.Id, Is.EqualTo("HumanHairAfro2"));
            Assert.That(repeated[0].MarkingColors[0], Is.EqualTo(Color.FromHex("#556677")));
            Assert.That(repeated[0].IsChildMarking, Is.True);
            Assert.That(repeated[1], Is.EqualTo(initialHair[1]));

            // An earlier unknown organ is outside the scalar's authority, even if
            // its marking exactly matches the old selection.
            var otherOrgan = Fixture(secondary: "FixtureSecondaryHair", unknown: "HumanHairAfro2");
            otherOrgan.HairName = "HumanHairAfro2";
            otherOrgan.HairColor = "#556677";
            var otherLoaded = manager.ConvertProfiles(otherOrgan).Appearance.Markings;
            Assert.That(otherLoaded["Head"][HumanoidVisualLayers.Hair][0].MarkingId.Id, Is.EqualTo("HumanHairAfro2"));
            Assert.That(otherLoaded["FixtureUnknownOrgan"][HumanoidVisualLayers.Hair][0].IsChildMarking, Is.True);

            // If the expected organ is empty, fill that organ instead of editing a
            // fallback occurrence in an unknown organ.
            otherOrgan.OrganMarkings = JsonDocument.Parse("""
                {"FixtureUnknownOrgan":{"Hair":[{"markingId":"HumanHairAfro2","markingColor":["#556677"],"isChildMarking":true}]},
                 "Head":{"Hair":[]}}
                """);
            otherOrgan.HairName = "HumanHairAfro";
            otherOrgan.HairColor = "#112233";
            otherLoaded = manager.ConvertProfiles(otherOrgan).Appearance.Markings;
            Assert.That(otherLoaded["Head"][HumanoidVisualLayers.Hair][0].MarkingId.Id, Is.EqualTo("HumanHairAfro"));
            Assert.That(otherLoaded["FixtureUnknownOrgan"][HumanoidVisualLayers.Hair][0].MarkingId.Id, Is.EqualTo("HumanHairAfro2"));

            stored.HairName = "HumanHairAfro2";
            stored.HairColor = "#123456";
            stored.FacialHairName = "HumanFacialHairFullbeard";
            stored.FacialHairColor = "#ABCDEF";
            var changed = manager.ConvertProfiles(stored);
            var head = changed.Appearance.Markings["Head"];
            Assert.Multiple(() =>
            {
                Assert.That(head[HumanoidVisualLayers.Hair][0].MarkingId.Id, Is.EqualTo("HumanHairAfro2"));
                Assert.That(head[HumanoidVisualLayers.Hair][0].MarkingColors[0], Is.EqualTo(Color.FromHex("#123456")));
                Assert.That(head[HumanoidVisualLayers.Hair][0].IsChildMarking, Is.True);
                Assert.That(head[HumanoidVisualLayers.FacialHair][0].MarkingId.Id, Is.EqualTo("HumanFacialHairFullbeard"));
                Assert.That(head[HumanoidVisualLayers.FacialHair][0].MarkingColors[0], Is.EqualTo(Color.FromHex("#ABCDEF")));
                Assert.That(head[HumanoidVisualLayers.Hair][1], Is.EqualTo(initialHair[1]));
                Assert.That(changed.Appearance.Markings["FixtureUnknownOrgan"][HumanoidVisualLayers.Tail],
                    Is.EqualTo(initial.Appearance.Markings["FixtureUnknownOrgan"][HumanoidVisualLayers.Tail]));
            });

            // Recoloring one scalar retains the extra new-format color and metadata.
            stored.HairName = "HumanHairAfro";
            var recolored = manager.ConvertProfiles(stored).Appearance.Markings["Head"][HumanoidVisualLayers.Hair][0];
            Assert.That(recolored.MarkingColors, Is.EqualTo(new[] { Color.FromHex("#123456"), Color.FromHex("#334455") }));
            Assert.That(recolored.IsChildMarking, Is.True);

            stored.OrganMarkings = JsonDocument.Parse("{}");
            stored.HairName = "HairBald";
            stored.FacialHairName = "FacialHairShaved";
            Assert.That(manager.ConvertProfiles(stored).Appearance.Markings, Is.Empty,
                "An intentional empty new layer must stay empty.");

            // New code retains an unsupported ID selected by the other build.
            stored.HairName = "FixtureHairUnknownToNewBuild";
            var unknown = manager.ConvertProfiles(stored).Appearance.Markings["Head"][HumanoidVisualLayers.Hair][0];
            Assert.That(unknown.MarkingId.Id, Is.EqualTo(stored.HairName));
        });
    }

    [Test]
    public async Task LegacyCloudyHairResolvesInTheNewBuild()
    {
        const string cloudy = "HumanHairCloudy";
        var server = Pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var manager = (ServerPreferencesManager) server.ResolveDependency<IServerPreferencesManager>();
        await server.WaitAssertion(() =>
        {
            Assert.That(prototypes.HasIndex<MarkingPrototype>(cloudy), Is.True);
            var stored = Fixture();
            stored.HairName = cloudy;
            var hair = manager.ConvertProfiles(stored).Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
            Assert.That(hair[0].MarkingId.Id, Is.EqualTo(cloudy));
        });
    }

    [TestCase("HumanHairCotton", "cotton")]
    [TestCase("HumanHairLongTails", "longdtails")]
    [TestCase("HumanHairCloudy", "HumanHairCloudy")]
    public async Task LegacyHairAliasesKeepTheSharedScalarReadable(string legacy, string current)
    {
        var server = Pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var manager = (ServerPreferencesManager) server.ResolveDependency<IServerPreferencesManager>();
        await server.WaitAssertion(() =>
        {
            Assert.That(prototypes.HasIndex<MarkingPrototype>(current), Is.True);
            Assert.That(LegacyHairStyleIds.ToLegacy(current), Is.EqualTo(legacy));
            var stored = Fixture();
            stored.HairName = legacy;
            var hair = manager.ConvertProfiles(stored).Appearance.Markings["Head"][HumanoidVisualLayers.Hair];
            Assert.That(hair[0].MarkingId.Id, Is.EqualTo(current));
        });
    }

    private static Content.Server.Database.Profile Fixture(string secondary = "HumanHairAfro2", string unknown = "FixtureUnknownHair") => new()
    {
        CharacterName = "Fixture Hair",
        FlavorText = string.Empty,
        Species = "Human", Sex = "Male", Gender = "Male", Age = 30,
        Voice = "MaleHuman", TtsVoice = "Jackie",
        EyeColor = "#112233", SkinColor = "#CCBBAA",
        HairName = "HumanHairAfro", HairColor = "#112233",
        FacialHairName = "HumanFacialHairAbe", FacialHairColor = "#AABBCC",
        OrganMarkings = JsonDocument.Parse($$$"""
            {"FixtureUnknownOrgan": {
                "Hair": [{"markingId":"{{{unknown}}}","markingColor":["#556677"],"isChildMarking":true}],
                "Tail": [{"markingId":"FixtureUnknownTail","markingColor":["#778899"],"isChildMarking":true}]},
             "Head": {
                "Hair": [
                    {"markingId":"HumanHairAfro","markingColor":["#112233","#334455"],"isChildMarking":true},
                    {"markingId":"{{{secondary}}}","markingColor":["#556677"]}],
                "FacialHair": [{"markingId":"HumanFacialHairAbe","markingColor":["#AABBCC"]}]}}
            """),
    };
}
// Arcane-End
