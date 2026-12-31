using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Chat;

public sealed class DepartmentTypingIndicatorTest : GameTest
{
    [Test]
    public async Task SelectedCardFollowsHudAndTypingToggleDoesNotChangeAccess()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var actor = SSpawnAtPosition("MobHuman", map.GridCoords);
            var pda = SSpawnAtPosition("PassengerPDA", map.GridCoords);
            var card = SEntity<IdCardComponent>(SSpawnAtPosition("PassengerIDCard", map.GridCoords));
            var pdaCard = SEntity<IdCardComponent>(SComp<PdaComponent>(pda).ContainedId!.Value);
            var ids = Server.System<SharedIdCardSystem>();
            var job = Server.System<SharedJobStatusSystem>();
            var hands = Server.System<SharedHandsSystem>();
            var inventory = Server.System<InventorySystem>();
            var access = Server.System<SharedAccessSystem>();
            var reader = Server.System<AccessReaderSystem>();
            var status = SComp<JobStatusComponent>(actor);

            // Distinct icons and access are test inputs, not assumptions about job balance.
            var otherIcon = SProtoMan.EnumeratePrototypes<JobIconPrototype>().First(icon => icon.ID != pdaCard.Comp.JobIcon.Id);
            ProtoId<AccessLevelPrototype> accessTag = SProtoMan.EnumeratePrototypes<AccessLevelPrototype>().First().ID;
            ids.TryChangeJobIcon(card, otherIcon, card.Comp);
            Assert.That(card.Comp.JobIcon, Is.Not.EqualTo(pdaCard.Comp.JobIcon));
            Assert.That(access.TrySetTags(card, [accessTag]), Is.True);

            Assert.That(inventory.TryEquip(actor, pda, "id", force: true), Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(pdaCard.Owner));
            Assert.That(hands.TryPickupAnyHand(actor, card, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(card.Owner));

            var originalAccess = reader.FindAccessTags(actor).ToArray();
            Assert.That(originalAccess, Does.Contain(accessTag));
            Assert.That(card.Comp.ShowDepartmentTypingIndicator, Is.True);
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);
            ids.ToggleDepartmentTypingIndicator(card);
            Assert.That(card.Comp.ShowDepartmentTypingIndicator, Is.False);
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(card.Owner));
            Assert.That(reader.FindAccessTags(actor), Is.EquivalentTo(originalAccess));

            Assert.That(inventory.TryUnequip(actor, "id", force: true), Is.True);
            Assert.That(hands.TryPickupAnyHand(actor, pda, checkActionBlocker: false, animate: false), Is.True);
            var heldHands = hands.EnumerateHands(actor).Where(hand => hands.GetHeldItem(actor, hand) != null).ToArray();
            Assert.That(heldHands, Has.Length.EqualTo(2));
            foreach (var hand in heldHands)
            {
                if (hands.GetActiveHand(actor) != hand)
                    Assert.That(hands.TrySetActiveHand(actor, hand), Is.True);
                AssertSelectedCard();
            }
            Assert.That(reader.FindAccessTags(actor), Is.EquivalentTo(originalAccess));

            Assert.That(hands.TryDrop(actor, pda, checkActionBlocker: false), Is.True);
            Assert.That(inventory.TryEquip(actor, pda, "id", force: true), Is.True);
            Assert.That(hands.TryDrop(actor, card, checkActionBlocker: false), Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(pdaCard.Owner));
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);

            ids.ToggleDepartmentTypingIndicator(card);
            Assert.That(card.Comp.ShowDepartmentTypingIndicator, Is.True);

            Entity<IdCardComponent> AssertSelectedCard()
            {
                Assert.That(job.TryGetStatusIdCard(actor, out var selected), Is.True);
                Assert.That(status.JobStatusIcon, Is.EqualTo(selected.Comp.JobIcon));
                Assert.That(status.IsCrew, Is.EqualTo(SProtoMan.Index(selected.Comp.JobIcon).IsCrewJob));
                return selected;
            }
        });
    }
}
