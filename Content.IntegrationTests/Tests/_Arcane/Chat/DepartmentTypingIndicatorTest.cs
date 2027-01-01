using System.Linq;
using System.Numerics;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Content.Shared.Verbs;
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
            var verbs = Server.System<SharedVerbSystem>();
            var hideTyping = Loc.GetString("id-card-hide-department-typing");
            var showTyping = Loc.GetString("id-card-show-department-typing");
            var status = SComp<JobStatusComponent>(actor);

            // Distinct icons and access are test inputs, not assumptions about job balance.
            var otherIcon = SProtoMan.EnumeratePrototypes<JobIconPrototype>().First(icon => icon.ID != pdaCard.Comp.JobIcon.Id);
            ProtoId<AccessLevelPrototype> accessTag = SProtoMan.EnumeratePrototypes<AccessLevelPrototype>().First().ID;
            ids.TryChangeJobIcon(card, otherIcon, card.Comp);
            Assert.That(card.Comp.JobIcon, Is.Not.EqualTo(pdaCard.Comp.JobIcon));
            Assert.That(access.TrySetTags(card, [accessTag]), Is.True);
            ProtoId<AccessLevelPrototype> pdaAccessTag = SProtoMan.EnumeratePrototypes<AccessLevelPrototype>()
                .First(tag => tag.ID != accessTag.Id).ID;
            Assert.That(access.TrySetTags(pdaCard, [pdaAccessTag]), Is.True);

            Assert.That(inventory.TryEquip(actor, pda, "id", force: true), Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(pdaCard.Owner));
            Assert.That(hands.TryPickupAnyHand(actor, card, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(card.Owner));

            var originalAccess = reader.FindAccessTags(actor).ToArray();
            Assert.That(originalAccess, Does.Contain(accessTag).And.Contain(pdaAccessTag));
            Assert.That(card.Comp.ShowDepartmentTypingIndicator, Is.True);
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);
            ToggleThroughVerb(card, currentlyShown: true);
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
                var expectedCard = hands.GetHeldItem(actor, hand) == pda ? pdaCard : card;
                Assert.That(AssertSelectedCard().Owner, Is.EqualTo(expectedCard.Owner));
            }
            Assert.That(reader.FindAccessTags(actor), Is.EquivalentTo(originalAccess));

            Assert.That(hands.TryDrop(actor, pda, checkActionBlocker: false), Is.True);
            Assert.That(inventory.TryEquip(actor, pda, "id", force: true), Is.True);
            Assert.That(hands.TryDrop(actor, card, checkActionBlocker: false), Is.True);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(pdaCard.Owner));
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);

            var pdaAccess = reader.FindAccessTags(actor).ToArray();
            Assert.That(pdaAccess, Does.Contain(pdaAccessTag));
            ToggleThroughVerb(pda, currentlyShown: true);
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.False);
            Assert.That(card.Comp.ShowDepartmentTypingIndicator, Is.False);
            Assert.That(AssertSelectedCard().Owner, Is.EqualTo(pdaCard.Owner));
            Assert.That(reader.FindAccessTags(actor), Is.EquivalentTo(pdaAccess));
            ToggleThroughVerb(pda, currentlyShown: false);
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);

            Assert.That(TypingVerbs(actor), Is.Empty);
            var transforms = Server.System<SharedTransformSystem>();
            transforms.SetCoordinates(actor,
                map.GridCoords.Offset(new Vector2(SharedInteractionSystem.InteractionRange + 1f, 0f)));
            Assert.That(TypingVerbs(card), Is.Empty);
            transforms.SetCoordinates(actor, map.GridCoords);

            ToggleThroughVerb(card, currentlyShown: false);
            Assert.That(card.Comp.ShowDepartmentTypingIndicator, Is.True);
            Assert.That(pdaCard.Comp.ShowDepartmentTypingIndicator, Is.True);
            Assert.That(reader.FindAccessTags(actor), Is.EquivalentTo(pdaAccess));

            // Agent ID UI message must toggle ShowDepartmentTypingIndicator on the card.
            var agentCard = SEntity<IdCardComponent>(SSpawnAtPosition("AgentIDCard", map.GridCoords));
            Assert.That(agentCard.Comp.ShowDepartmentTypingIndicator, Is.True);
            var hideMsg = new AgentIDCardDepartmentTypingChangedMessage(false);
            SEntMan.EventBus.RaiseLocalEvent(agentCard.Owner, hideMsg);
            Assert.That(agentCard.Comp.ShowDepartmentTypingIndicator, Is.False);
            var showMsg = new AgentIDCardDepartmentTypingChangedMessage(true);
            SEntMan.EventBus.RaiseLocalEvent(agentCard.Owner, showMsg);
            Assert.That(agentCard.Comp.ShowDepartmentTypingIndicator, Is.True);

            Verb[] TypingVerbs(EntityUid target) => verbs.GetLocalVerbs(target, actor, typeof(Verb))
                .Where(verb => verb.Text == hideTyping || verb.Text == showTyping).ToArray();

            void ToggleThroughVerb(EntityUid target, bool currentlyShown)
            {
                var available = TypingVerbs(target);
                Assert.That(available, Has.Length.EqualTo(1));
                var verb = available[0];
                Assert.That(verb.Text, Is.EqualTo(currentlyShown ? hideTyping : showTyping));
                Assert.That(verb.Disabled, Is.False);
                verbs.ExecuteVerb(verb, actor, target);
            }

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
