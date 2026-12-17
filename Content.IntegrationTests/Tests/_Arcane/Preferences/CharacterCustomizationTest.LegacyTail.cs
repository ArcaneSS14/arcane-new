using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    [Test]
    public async Task LegacyTailPreservesDistinctMarkingsWithoutRepeatingTorsoMarkings()
    {
        await Server.WaitAssertion(() =>
        {
            var markingManager = IoCManager.Resolve<MarkingManager>();
            var humanLayers = markingManager.GetMarkingData("Human")["Torso"].Layers;
            Assert.That(humanLayers, Does.Contain(HumanoidVisualLayers.Chest));
            Assert.That(humanLayers, Does.Contain(HumanoidVisualLayers.TailOverlay));
            Assert.That(humanLayers, Does.Contain(HumanoidVisualLayers.Tail));
            var vulpLayers = markingManager.GetMarkingData("Vulpkanin");
            Assert.That(vulpLayers["Torso"].Layers, Does.Not.Contain(HumanoidVisualLayers.Tail));
            Assert.That(vulpLayers["Tail"].Layers, Does.Contain(HumanoidVisualLayers.Tail));

            var legacy = new Marking("VulpTail", new[] { Color.Black, Color.White });
            var current = new Marking("VulpTail", new[] { Color.Black, Color.White });
            var different = new Marking("VulpTail", new[] { Color.White, Color.Black });
            var appearance = new HumanoidCharacterAppearance(Color.Black, Color.White, new()
            {
                ["Tail"] = new() { [HumanoidVisualLayers.Tail] = [different, legacy] },
                ["Torso"] = new() { [HumanoidVisualLayers.Tail] = [current] },
            });

            var result = HumanoidCharacterAppearance.EnsureValid(appearance, "Human", Sex.Male);

            Assert.That(result.Markings.ContainsKey("Tail"), Is.False);
            Assert.That(result.Markings["Torso"][HumanoidVisualLayers.Tail],
                Is.EqualTo(new[] { different, current }));
        });
    }
}
