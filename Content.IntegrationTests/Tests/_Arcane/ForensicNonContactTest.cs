#nullable enable
using System.Linq;
using Content.Arcane.Server.Forensics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ForensicNonContactTest : InteractionTest
{
    [TestCase("ArcaneFingerprintLift", null)]
    [TestCase("ArcaneFiberCollector", "ClothingHandsGlovesLeather")]
    [TestCase("ArcaneFingerprintLift", "ClothingHandsGlovesForensic")]
    public async Task FieldInstrumentDoesNotContaminateTheTarget(string prototype, string? glove)
    {
        EntityUid user = default;
        EntityUid tool = default;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            user = SEntMan.SpawnAtPosition("MobHuman", coords);
            tool = SEntMan.SpawnAtPosition(prototype, coords);
            target = SEntMan.SpawnAtPosition("Wrench", coords);
            if (glove != null)
            {
                var gloves = SEntMan.SpawnAtPosition(glove, coords);
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(user, gloves, "gloves", force: true), Is.True);
            }

            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, tool), Is.True);
            Assert.That(SEntMan.System<SharedInteractionSystem>().InteractDoAfter(user, tool, target, coords, true), Is.True);
        });
        await RunTicks(170);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ArcaneCollectedSampleComponent>(tool), Is.False);
            var forensics = SEntMan.EnsureComponent<ForensicsComponent>(target);
            Assert.That(forensics.Fingerprints, Is.Empty);
            Assert.That(forensics.Fibers, Is.Empty);
            forensics.Fingerprints.Add("existing foreign trace");
            forensics.Fibers.Add("existing foreign fiber");
            var coords = SEntMan.GetComponent<TransformComponent>(target).Coordinates;
            Assert.That(SEntMan.System<SharedInteractionSystem>().InteractDoAfter(user, tool, target, coords, true), Is.True);
        });
        await RunTicks(170);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ArcaneCollectedSampleComponent>(tool), Is.True);
            var forensics = SEntMan.GetComponent<ForensicsComponent>(target);
            Assert.That(forensics.Fingerprints, Is.EquivalentTo(new[] { "existing foreign trace" }));
            Assert.That(forensics.Fibers, Is.EquivalentTo(new[] { "existing foreign fiber" }));
        });
    }

    [Test]
    public async Task TwoCollectorsShareOnlyTheOriginAndOrdinaryContactStillLeavesTraces()
    {
        EntityUid first = default;
        EntityUid second = default;
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var source = SEntMan.SpawnAtPosition("Wrench", coords);
            var hands = SEntMan.System<SharedHandsSystem>();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var witness = SEntMan.SpawnAtPosition("MobHuman", coords);
            Assert.That(interaction.InteractHand(witness, source), Is.True);
            var original = SEntMan.System<ArcaneForensicFingerprintSystem>().GetTraces(source);
            Assert.That(original, Has.Count.EqualTo(1));
            Assert.That(original.Single().IsPartial, Is.False);
            // Put the ordinarily touched item back on the ground before the investigators approach.
            Assert.That(hands.TryDrop(witness, source), Is.True);

            var firstUser = SEntMan.SpawnAtPosition("MobHuman", coords);
            var secondUser = SEntMan.SpawnAtPosition("MobHuman", coords);
            first = SEntMan.SpawnAtPosition("ArcaneFingerprintLift", coords);
            second = SEntMan.SpawnAtPosition("ArcaneFingerprintLift", coords);
            Assert.That(hands.TryPickupAnyHand(firstUser, first), Is.True);
            Assert.That(hands.TryPickupAnyHand(secondUser, second), Is.True);
            Assert.That(interaction.InteractDoAfter(firstUser, first, source, coords, true), Is.True);
            Assert.That(interaction.InteractDoAfter(secondUser, second, source, coords, true), Is.True);
        });
        await RunTicks(170);
        await Server.WaitAssertion(() =>
        {
            var firstSample = SEntMan.GetComponent<ArcaneCollectedSampleComponent>(first).Sample!;
            var secondSample = SEntMan.GetComponent<ArcaneCollectedSampleComponent>(second).Sample!;
            Assert.That(firstSample.Summary.SampleId, Is.Positive);
            Assert.That(secondSample.Summary.SampleId, Is.Positive.And.Not.EqualTo(firstSample.Summary.SampleId));
            Assert.That(firstSample.Summary.OriginId, Is.Positive.And.EqualTo(secondSample.Summary.OriginId));
            Assert.That(firstSample.Fingerprints, Has.Length.EqualTo(1));
            Assert.That(secondSample.Fingerprints, Is.EqualTo(firstSample.Fingerprints));
        });
    }
}
