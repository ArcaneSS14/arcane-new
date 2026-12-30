// Arcane-Start
#nullable enable
using System.Linq;
using Content.Arcane.Server.Cards;
using Content.Arcane.Shared.Cards;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Timing.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Random;
using Robust.Shared.Audio.Components;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PlayingCardsRuntimeTest : InteractionTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task DealFlipShuffleSplitAndJoinConserveEveryCard()
    {
        await SpawnTarget("CardDeckBlack");
        var deck = STarget!.Value;
        string[] original = [];
        await Server.WaitAssertion(() =>
        {
            original = AllFaces();
            Assert.That(original.Length, Is.GreaterThanOrEqualTo(4));
        });
        await Activate();
        await WaitForDeckDelay(deck);
        await Activate();
        await Server.WaitAssertion(() =>
        {
            var hand = SEntMan.System<SharedHandsSystem>().GetActiveItem(SPlayer)!.Value;
            Assert.That(Storage(deck).Cards.Count, Is.EqualTo(original.Length - 2));
            Assert.That(Storage(hand).Cards.Count, Is.EqualTo(2));
            Assert.That(SEntMan.GetComponent<PlayingCardsComponent>(hand).Kind, Is.EqualTo(PlayingCardKind.Hand));
            Execute(hand, "cards-verb-organize-up");
            Assert.That(Storage(hand).Cards.All(card => !card.FaceDown), Is.True);
            Execute(hand, "cards-verb-organize-down");
            Assert.That(Storage(hand).Cards.All(card => card.FaceDown), Is.True);
            Assert.That(SEntMan.System<PlayingCardsSystem>().TryTransfer(SPlayer, hand, deck, 2), Is.True);
        });
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(AllFaces(), Is.EqualTo(original));
            var order = Storage(deck).Cards.Select(c => c.Face.Id).ToArray();
            Server.ResolveDependency<IRobustRandom>().SetSeed(44);
            Execute(deck, "cards-verb-shuffle");
            Assert.That(Storage(deck).Cards.Select(c => c.Face.Id), Is.Not.EqualTo(order));
            Execute(deck, "cards-verb-organize-up");
            Execute(deck, "cards-verb-split");
            var splitCount = original.Length / 2;
            Assert.That(Storage(deck).Cards.Count, Is.EqualTo(original.Length - splitCount));
            var split = SEntMan.System<SharedHandsSystem>().GetActiveItem(SPlayer)!.Value;
            Assert.That(Storage(split).Cards.Count, Is.EqualTo(splitCount));
            Execute(split, "arcane-cards-convert-to-hand");
            Execute(split, "cards-verb-flip");
            Assert.That(Storage(split).Cards.All(c => c.FaceDown), Is.True);
            Assert.That(SEntMan.System<PlayingCardsSystem>().TryTransfer(SPlayer, deck, split, 1), Is.True);
            Assert.That(Storage(split).Cards.All(c => c.FaceDown), Is.True,
                "Adding a card revealed a hand concealed after splitting a face-up deck.");
            Assert.That(SEntMan.System<PlayingCardsSystem>().TryTransfer(SPlayer, split, deck, splitCount + 1), Is.True);
            Assert.That(SEntMan.System<PlayingCardsSystem>().TryTransfer(SPlayer, split, deck, splitCount + 1), Is.False,
                "A repeated transfer duplicated consumed cards.");
            Assert.That(AllFaces(), Is.EqualTo(original));
        });
    }

    [Test]
    public async Task PrivateHandRejectsStaleForgedAndDroppedRequests()
    {
        await SpawnTarget("CardDeckNanotrasen");
        var deck = STarget!.Value;
        string[] original = [];
        await Server.WaitAssertion(() => original = AllFaces());
        await Activate();
        await WaitForDeckDelay(deck);
        await Activate();
        EntityUid hand = default;
        string[] hiddenBackStates = [];
        NetEntity[] audioChildren = [];
        await Server.WaitAssertion(() =>
        {
            hand = SEntMan.System<SharedHandsSystem>().GetActiveItem(SPlayer)!.Value;
            var ui = SEntMan.System<UserInterfaceSystem>();
            Assert.That(SEntMan.GetComponent<PlayingCardsComponent>(hand).Kind, Is.EqualTo(PlayingCardKind.Hand));
            Assert.That(SEntMan.GetComponent<ActorComponent>(SPlayer).PlayerSession.AttachedEntity, Is.EqualTo(SPlayer));
            Assert.That(ui.HasUi(hand, PlayingCardsUiKey.Key), Is.True);
            ui.OpenUi(hand, PlayingCardsUiKey.Key, SPlayer);
            Assert.That(ui.IsUiOpen(hand, PlayingCardsUiKey.Key, SPlayer), Is.True);
            var revision = Storage(hand).Revision;
            SendDraw(hand, revision, -1, SPlayer);
            SendDraw(hand, revision, int.MaxValue, SPlayer);
            var other = SEntMan.SpawnEntity("InteractionTestMob", Xform(SPlayer).Coordinates);
            SendDraw(hand, revision, 0, other);
            Assert.That(Storage(hand).Cards.Count, Is.EqualTo(2));
            Execute(hand, "cards-verb-shuffle");
            SendDraw(hand, revision, 0, SPlayer);
            Assert.That(Storage(hand).Cards.Count, Is.EqualTo(2), "A stale menu index selected a reordered card.");
            hiddenBackStates = Storage(hand).Cards.Select(card => card.BackState).ToArray();
            Assert.That(SEntMan.GetComponent<PlayingCardsComponent>(hand).VisibleStates, Is.EqualTo(hiddenBackStates));
            audioChildren = GetServerAudioChildren(hand);
        });
        await RunTicks(10);
        var netHand = SEntMan.GetNetEntity(hand);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(netHand);
            var visual = CEntMan.GetComponent<PlayingCardsComponent>(uid);
            Assert.That(visual.Count, Is.EqualTo(2));
            Assert.That(visual.VisibleStates, Is.EqualTo(hiddenBackStates));
            AssertClientChildrenAreKnownAudio(uid, audioChildren);
        });
        await DropAll();
        await Server.WaitAssertion(() =>
        {
            var ui = SEntMan.System<UserInterfaceSystem>();
            Assert.That(ui.IsUiOpen(hand, PlayingCardsUiKey.Key, SPlayer), Is.False);
            SendDraw(hand, Storage(hand).Revision, 0, SPlayer);
            ui.OpenUi(hand, PlayingCardsUiKey.Key, SPlayer);
            Assert.That(ui.IsUiOpen(hand, PlayingCardsUiKey.Key, SPlayer), Is.False, "A dropped hand disclosed its menu.");
            Assert.That(Storage(hand).Cards.Count, Is.EqualTo(2));
            Assert.That(AllFaces(), Is.EqualTo(original));
            Execute(hand, "cards-verb-convert-to-deck");
        });
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<PlayingCardDeckComponent>(CEntMan.GetEntity(netHand)),
            Is.True, "Converted decks do not satisfy the deck-box whitelist on the client."));

        await Pickup(netHand);
        var revisionToDraw = 0;
        var drawnFace = string.Empty;
        var keptFace = string.Empty;
        await Server.WaitAssertion(() =>
        {
            Execute(hand, "arcane-cards-convert-to-hand");
            var storage = Storage(hand);
            revisionToDraw = storage.Revision;
            drawnFace = storage.Cards[0].Face.Id;
            keptFace = storage.Cards[1].Face.Id;
            SEntMan.System<UserInterfaceSystem>().OpenUi(hand, PlayingCardsUiKey.Key, SPlayer);
        });
        await RunTicks(10);
        await SendBui(PlayingCardsUiKey.Key, new PlayingCardsDrawMessage(revisionToDraw, 0), netHand);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Storage(hand).Cards.Single().Face.Id, Is.EqualTo(keptFace));
            Assert.That(SEntMan.AllEntities<PlayingCardsStorageComponent>().Any(other =>
                other.Owner != hand && Xform(other.Owner).MapID == MapId &&
                other.Comp.Cards.Count == 1 && other.Comp.Cards[0].Face.Id == drawnFace), Is.True);
            Assert.That(AllFaces(), Is.EqualTo(original));
        });
    }

    [Test]
    public async Task HiddenJokerKeepsItsServerEffectWithoutPublicComponentIdentity()
    {
        await SpawnTarget("CardDeckBlack");
        var deck = STarget!.Value;
        string[] original = [];
        await Server.WaitAssertion(() =>
        {
            var cards = Storage(deck).Cards;
            var special = cards.First(card => card.Face.Id == "CardScJokerBlack");
            cards.Remove(special);
            cards.Add(special);
            original = AllFaces();
        });
        await Activate();
        EntityUid joker = default;
        var fullVolume = FixedPoint2.Zero;
        var backState = string.Empty;
        NetEntity[] audioChildren = [];
        await Server.WaitAssertion(() =>
        {
            joker = SEntMan.System<SharedHandsSystem>().GetActiveItem(SPlayer)!.Value;
            Assert.That(Storage(joker).Cards.Single().Face.Id, Is.EqualTo("CardScJokerBlack"));
            Assert.That(SEntMan.HasComponent<EmbeddableProjectileComponent>(joker), Is.True);
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(joker).NetSyncEnabled, Is.False);
            var solution = SEntMan.GetComponent<SolutionComponent>(joker);
            var regen = SComp<SolutionRegenerationComponent>(joker);
            fullVolume = solution.Solution.Volume;
            backState = Storage(joker).Cards.Single().BackState;
            var removed = FixedPoint2.Min(fullVolume, regen.Generated.Volume);
            Assert.That(removed, Is.GreaterThan(FixedPoint2.Zero));
            SEntMan.System<SharedSolutionContainerSystem>().SplitSolution((joker, solution), removed);
            regen.NextRegenTime = SGameTiming.CurTime + SGameTiming.TickPeriod;
            audioChildren = GetServerAudioChildren(joker);
        });
        await RunTicks(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<SolutionComponent>(joker).Solution.Volume,
            Is.GreaterThanOrEqualTo(fullVolume), "The native regeneration did not refill the Joker."));
        var netJoker = SEntMan.GetNetEntity(joker);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(netJoker);
            Assert.That(CEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID, Is.EqualTo("CardBase"));
            Assert.That(CEntMan.GetComponent<PlayingCardsComponent>(uid).VisibleStates, Is.EqualTo(new[] { backState }));
            Assert.That(CEntMan.HasComponent<EmbeddableProjectileComponent>(uid), Is.False);
            Assert.That(CEntMan.HasComponent<SolutionComponent>(uid), Is.False);
            AssertClientChildrenAreKnownAudio(uid, audioChildren);
        });
        await WaitForDeckDelay(deck);
        await Activate();
        await Server.WaitAssertion(() =>
        {
            var hand = SEntMan.System<SharedHandsSystem>().GetActiveItem(SPlayer)!.Value;
            Assert.That(hand, Is.Not.EqualTo(joker));
            Assert.That(Storage(hand).Cards.Count, Is.EqualTo(2));
            Assert.That(SEntMan.HasComponent<EmbeddableProjectileComponent>(hand), Is.False,
                "A merged hand retained the materialized Joker's weapon components.");
            Assert.That(Storage(deck).Cards.Count, Is.EqualTo(original.Length - 2));
            Assert.That(AllFaces(), Is.EqualTo(original));
        });
    }

    private async Task WaitForDeckDelay(EntityUid deck)
    {
        var ticks = 1;
        await Server.WaitAssertion(() =>
        {
            var delays = SEntMan.System<UseDelaySystem>();
            if (delays.TryGetDelayInfo(deck, out var delay))
                ticks = Math.Max(1, (int) Math.Ceiling((delay.EndTime - SGameTiming.CurTime) / SGameTiming.TickPeriod) + 1);
        });
        await RunTicks(ticks);
    }

    private PlayingCardsStorageComponent Storage(EntityUid entity) => SEntMan.GetComponent<PlayingCardsStorageComponent>(entity);

    private NetEntity[] GetServerAudioChildren(EntityUid owner)
    {
        var children = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == owner).ToArray();
        Assert.That(children.All(e => SEntMan.HasComponent<AudioComponent>(e.Owner)), Is.True,
            "A card or solution was materialized as a child entity.");
        return children.Select(e => SEntMan.GetNetEntity(e.Owner)).ToArray();
    }

    private void AssertClientChildrenAreKnownAudio(EntityUid owner, NetEntity[] audioChildren)
    {
        // Audio state is session-filtered, so a known audio entity can have only metadata and a transform here.
        var children = CEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == owner)
            .Select(e => CEntMan.GetNetEntity(e.Owner));
        Assert.That(children, Is.SubsetOf(audioChildren), "An unexpected child entity reached the client.");
    }

    private string[] AllFaces() => SEntMan.AllEntities<PlayingCardsStorageComponent>()
        .Where(e => !SEntMan.IsQueuedForDeletion(e.Owner) && Xform(e.Owner).MapID == MapId)
        .SelectMany(e => e.Comp.Cards.Select(c => c.Face.Id)).Order().ToArray();

    private void Execute(EntityUid target, string key)
    {
        var verbs = SEntMan.System<SharedVerbSystem>();
        var verb = verbs.GetLocalVerbs(target, SPlayer, typeof(AlternativeVerb)).Single(v => v.Text == Loc.GetString(key));
        verbs.ExecuteVerb(verb, SPlayer, target);
    }

    private void SendDraw(EntityUid hand, int revision, int index, EntityUid actor)
    {
        var message = new PlayingCardsDrawMessage(revision, index) { Actor = actor, UiKey = PlayingCardsUiKey.Key };
        SEntMan.EventBus.RaiseLocalEvent(hand, message);
    }
}
// Arcane-End
