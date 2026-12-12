using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HairPaintValidationTest : InteractionTest
{
    [Test]
    public async Task BodyMarkingUpdatesRejectMalformedPaintAndPreserveValidPaint()
    {
        var human = await Spawn("MobHuman");
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(human);
            var body = SEntMan.System<SharedVisualBodySystem>();
            Assert.That(body.TryGatherMarkingsData(uid, null, out _, out var data, out _), Is.True);
            var organ = data!.Single(pair => pair.Value.Layers.Contains(HumanoidVisualLayers.Hair)).Key;
            var paint = MarkingPixelPaint.Encode(new Dictionary<ushort, Color> { [0] = Color.Red });
            Assert.That(paint, Is.Not.Null);

            var marking = new Marking("HumanHairLong", [Color.White]) { PixelPaint = "invalid" };
            var request = new Dictionary<Robust.Shared.Prototypes.ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>
            {
                [organ] = new() { [HumanoidVisualLayers.Hair] = [marking] },
            };
            body.ApplyMarkings(uid, request);
            Assert.That(body.TryGatherMarkingsData(uid, null, out _, out _, out var applied), Is.True);
            Assert.That(applied![organ][HumanoidVisualLayers.Hair].Single().PixelPaint, Is.Null);

            request[organ][HumanoidVisualLayers.Hair][0] = marking with { PixelPaint = paint };
            body.ApplyMarkings(uid, request);
            Assert.That(body.TryGatherMarkingsData(uid, null, out _, out _, out applied), Is.True);
            Assert.That(applied![organ][HumanoidVisualLayers.Hair].Single().PixelPaint, Is.EqualTo(paint));

            var full = MarkingPixelPaint.Encode(Enumerable.Range(0, MarkingPixelPaint.MaxPixels)
                .ToDictionary(index => (ushort) index, _ => Color.Red));
            request[organ][HumanoidVisualLayers.Hair] =
            [
                marking with { PixelPaint = full },
                marking with { PixelPaint = full },
                marking with { PixelPaint = paint },
            ];
            body.ApplyMarkings(uid, request);
            Assert.That(body.TryGatherMarkingsData(uid, null, out _, out _, out applied), Is.True);
            var results = applied![organ][HumanoidVisualLayers.Hair];
            Assert.That(results.Select(item => item.PixelPaint), Is.EqualTo(new[] { full, full, null }));
        });
    }
}
