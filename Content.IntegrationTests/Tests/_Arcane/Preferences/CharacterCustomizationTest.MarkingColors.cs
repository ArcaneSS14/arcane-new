using System.IO;
using System.Text;
using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    [Test]
    public async Task LegacyVulpkaninKeepsDarkFur()
    {
        const string yaml = """
            version: 1
            forkId: another-build
            profile:
              name: Legacy Fur
              species: Vulpkanin
              age: 30
              sex: Male
              gender: Male
              appearance:
                skinColor: '#01015A'
                eyeColor: '#442211'
            """;
        var session = Server.PlayerMan.GetSessionById(Client.User!.Value);
        await Server.WaitAssertion(() =>
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(yaml));
            var profile = HumanoidCharacterProfile.FromStream(input, session);
            Assert.That(profile.Species.Id, Is.EqualTo("Vulpkanin"));
            Assert.That(profile.Appearance.SkinColor, Is.EqualTo(Color.FromHex("#01015A")));
        });
    }

    [Test]
    public async Task NewFurMarkingDoesNotInheritAnUnrelatedColor()
    {
        var marking = Client.ResolveDependency<MarkingManager>();
        await Client.WaitAssertion(() =>
        {
            var skin = Color.FromHex("#01015A");
            var organ = HumanoidProfileSystem.TorsoCategory;
            const HumanoidVisualLayers layer = HumanoidVisualLayers.Chest;
            var model = new MarkingsViewModel
            {
                OrganProfileData = marking.GetProfileData("Vulpkanin", Sex.Male, skin, Color.Brown),
                OrganData = marking.GetMarkingData("Vulpkanin"),
            };

            Assert.That(model.TrySelectMarking(organ, layer, "VulpBellyCrest"), Is.True);
            model.TrySetMarkingColor(organ, layer, "VulpBellyCrest", 0, Color.Yellow);
            Assert.That(model.TryDeselectMarking(organ, layer, "VulpBellyCrest"), Is.True);
            Assert.That(model.TrySelectMarking(organ, layer, "VulpBellyFull"), Is.True);
            Assert.That(model.GetMarking(organ, layer, "VulpBellyFull")!.Value.MarkingColors[0], Is.EqualTo(skin));
            Assert.That(model.TryDeselectMarking(organ, layer, "VulpBellyFull"), Is.True);

            Assert.That(model.TrySelectMarking(organ, layer, "VulpBellyCrest"), Is.True);
            Assert.That(model.GetMarking(organ, layer, "VulpBellyCrest")!.Value.MarkingColors[0], Is.EqualTo(Color.Yellow));

            model.Markings = new();
            Assert.That(model.TrySelectMarking(organ, layer, "VulpBellyCrest"), Is.True);
            Assert.That(model.GetMarking(organ, layer, "VulpBellyCrest")!.Value.MarkingColors[0], Is.EqualTo(skin));
            Assert.That(model.OrganProfileData[organ].SkinColor, Is.EqualTo(skin));
        });
    }
}
