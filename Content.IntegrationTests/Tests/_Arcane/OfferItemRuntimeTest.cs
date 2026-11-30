// Arcane-Start: playable species can offer items, and stale offers cannot move an old item
using System.Linq;
using Content.Arcane.Server.OfferItem;
using Content.Arcane.Shared.OfferItem;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class OfferItemRuntimeTest : GameTest
{

    [Test]
    public async Task RemovedRecipientDoesNotLeaveAnOfferStuck()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var giver = SSpawnAtPosition("MobHuman", map.GridCoords);
            var recipient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var item = SSpawnAtPosition("Pen", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(giver, item, checkActionBlocker: false), Is.True);
            var verbs = Server.System<SharedVerbSystem>();
            var offer = verbs.GetLocalVerbs(recipient, giver, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString("offer-item-verb"));
            offer.Act!();
            SEntMan.DeleteEntity(recipient);
            Server.System<SharedTransformSystem>().SetCoordinates(giver, map.GridCoords.Offset(new Vector2(0.1f, 0)));
            var next = SSpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(verbs.GetLocalVerbs(next, giver, typeof(InteractionVerb))
                .Any(v => v.Text == Loc.GetString("offer-item-verb")), Is.True);
        });
    }
}
// Arcane-End
