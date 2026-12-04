using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class SharedIPCAppearanceCompatibilityTest : GameTest
{
    [Test]
    public async Task LegacyChassisAndWingsKeepTheirOwnLayers()
    {
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var markings = Server.ResolveDependency<MarkingManager>();
        await Server.WaitAssertion(() =>
        {
            var torso = markings.GetMarkingData("IPC")["Torso"];
            Assert.That(torso.Layers, Does.Contain(HumanoidVisualLayers.Chest));
            Assert.That(torso.Layers, Does.Contain(HumanoidVisualLayers.Groin));
            var converted = markings.ConvertMarkings(
                [new Marking("IPCGroin", [Color.White]), new Marking("WingsRoboticRGB", [Color.White]),
                    new Marking("IPCTailHologram", [Color.White])], "IPC");
            Assert.That(converted["Torso"][HumanoidVisualLayers.Groin].Single().MarkingId.Id, Is.EqualTo("IPCGroin"));
            Assert.That(converted["Tail"][HumanoidVisualLayers.Tail].Single().MarkingId.Id, Is.EqualTo("IPCTailHologram"));
            Assert.That(converted["Wings"][HumanoidVisualLayers.Wings].Single().MarkingId.Id, Is.EqualTo("WingsRoboticRGB"));
            Assert.That(prototypes.Index(new ProtoId<MarkingPrototype>("WingsRoboticRGB")).Shaders, Does.ContainKey("robotic_light_rgb"));
        });
    }
}
