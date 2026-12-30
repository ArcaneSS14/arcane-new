using Content.Goobstation.Shared.SmartLinkImplant;
using Content.Shared.Body;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(SmartLinkSystem))]
public sealed class SmartLinkTest : GameTest
{
    [Test]
    public async Task InstalledHandsDetermineSmartLink()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SSpawnAtPosition("MobHuman", map.GridCoords);
            var bodies = SEntMan.System<BodySystem>();
            var left = SSpawnAtPosition("SmartlinkLeftHand", map.GridCoords);
            var right = SSpawnAtPosition("SmartlinkRightHand", map.GridCoords);
            Assert.That(bodies.ReplaceOrgan(body, left), Is.True);
            Assert.That(SEntMan.HasComponent<SmartLinkComponent>(body), Is.False);
            Assert.That(bodies.ReplaceOrgan(body, right), Is.True);
            Assert.That(SEntMan.HasComponent<SmartLinkComponent>(body), Is.True);

            var ordinary = SSpawnAtPosition("OrganHumanHandLeft", map.GridCoords);
            Assert.That(bodies.ReplaceOrgan(body, ordinary), Is.True);
            Assert.That(SEntMan.HasComponent<SmartLinkComponent>(body), Is.False);
            Assert.That(bodies.RemoveOrgan(body, ordinary), Is.True);
            Assert.That(SEntMan.HasComponent<SmartLinkComponent>(body), Is.True);
            Assert.That(bodies.RemoveOrgan(body, right), Is.True);
            Assert.That(SEntMan.HasComponent<SmartLinkComponent>(body), Is.False);
        });
    }
}
