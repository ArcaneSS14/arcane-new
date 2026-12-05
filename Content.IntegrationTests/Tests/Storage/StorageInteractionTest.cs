using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Storage.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Input;
using Content.Shared.PDA;
using Content.Shared.Storage;
using Content.Shared.Timing.Components;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
// Arcane-Start
using Content.Shared.Whitelist;
using Content.Shared.Stacks;
using Content.Client.Animations;
using Content.Arcane.Client.ItemAnimations;
using Content.Arcane.Shared.ItemAnimations;
using Robust.Client.GameObjects;
using System.Numerics;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stealth.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Arcane.Common.CCVar;
using Robust.Shared.Configuration;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using System.Linq;
// Arcane-End

namespace Content.IntegrationTests.Tests.Storage;

public sealed class StorageInteractionTest : InteractionTest
{
    // Arcane-Start
    [TestCase(false)]
    [TestCase(true)]
    public async Task DumpToFloorPresentsTheConfirmedBatchOnce(bool cancel)
    {
        var bag = await PlaceInHands("ChemBag");
        var first = await Spawn("Beaker");
        var second = await Spawn("Syringe");
        await Server.WaitAssertion(() =>
        {
            var storage = Server.System<SharedStorageSystem>();
            Assert.That(storage.Insert(ToServer(bag), ToServer(first), out _, playVisual: false), Is.True);
            Assert.That(storage.Insert(ToServer(bag), ToServer(second), out _, playVisual: false), Is.True);
            STestSystem.StorageFeedback.Clear();
            STestSystem.PlacedItems.Clear();
        });
        await RunUntilSynced();
        var presented = new HashSet<EntityUid>();
        void OnAdded(AddedComponentEventArgs args)
        {
            if (args.BaseArgs.Component is ItemPlacementVisualComponent)
                presented.Add(args.BaseArgs.Owner);
        }
        await Client.WaitPost(() => CEntMan.ComponentAdded += OnAdded);
        try
        {
            await Server.WaitAssertion(() =>
            {
                var verbs = Server.System<SharedVerbSystem>();
                var verb = verbs.GetLocalVerbs(ToServer(bag), SPlayer, typeof(AlternativeVerb))
                    .SingleOrDefault(v => v.Text == Loc.GetString("dump-verb-name"));
                Assert.That(verb, Is.Not.Null);
                verbs.ExecuteVerb(verb!, SPlayer, ToServer(bag));
            });
            await RunTicks(1);
            if (cancel)
                await CancelDoAfters();
            else
                await AwaitDoAfters();
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.ComponentAdded -= OnAdded);
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StorageComponent>(ToServer(bag)).Container.ContainedEntities,
                Has.Count.EqualTo(cancel ? 2 : 0));
            Assert.That(STestSystem.StorageFeedback, Has.Count.EqualTo(cancel ? 0 : 1));
            Assert.That(STestSystem.PlacedItems, Has.Count.EqualTo(cancel ? 0 : 2));
            if (!cancel)
                Assert.That(STestSystem.StorageFeedback[0].Removing, Is.True);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(presented, Has.Count.EqualTo(cancel ? 0 : 2), "The actor needs the confirmed effects even with the bag UI closed.");
            if (!cancel)
                Assert.That(presented, Is.EquivalentTo(new[] { ToClient(first), ToClient(second) }));
        });
    }

    [TestCase(0)]
    [TestCase(90)]
    public async Task InPlaceHopStartsBesideTheActorAndVaries(int gridRotation)
    {
        var item = await SpawnTarget("Wrench");
        var samples = new List<(Vector2 Start, Vector2 Middle, Angle Rotation)>();
        var counts = new List<int>();
        await Client.WaitPost(() =>
        {
            // The test pool resets the client's random seed before every test.
            Client.ResolveDependency<IRobustRandom>().SetSeed(47);
            var uid = ToClient(item);
            var xform = CEntMan.GetComponent<TransformComponent>(uid);
            var transforms = Client.System<TransformSystem>();
            transforms.SetLocalRotationNoLerp(xform.ParentUid, Angle.FromDegrees(gridRotation));
            var parentRotation = transforms.GetWorldRotation(xform.ParentUid);
            for (var i = 0; i < 32; i++)
            {
                Client.System<EntityPickupAnimationSystem>().AnimateEntityPickup(
                    uid, xform.Coordinates, xform.LocalPosition, xform.LocalRotation);
                var count = 0;
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent, TransformComponent>();
                while (query.MoveNext(out var cloneUid, out _, out var sprite, out var cloneXform))
                {
                    // Inspect the actual clone before the first animation frame: no centre-frame flash.
                    var start = parentRotation.RotateVec(cloneXform.LocalPosition - xform.LocalPosition);
                    Client.System<AnimationPlayerSystem>().FrameUpdate(0.15f);
                    var middle = parentRotation.RotateVec(cloneXform.LocalPosition - xform.LocalPosition);
                    samples.Add((start, middle, sprite.Rotation));
                    CEntMan.DeleteEntity(cloneUid);
                    count++;
                }
                counts.Add(count);
            }
        });

        Assert.That(counts, Has.All.EqualTo(1));
        var variants = new HashSet<(int Side, int Turn)>();
        var offsets = new HashSet<double>();
        var turns = new HashSet<double>();
        foreach (var sample in samples)
        {
            Assert.That(Math.Abs(sample.Start.X), Is.EqualTo(6f / 32f).Within(0.00001f));
            Assert.That(sample.Start.Y, Is.EqualTo(0).Within(0.00001f));
            Assert.That(sample.Middle.Y, Is.GreaterThan(0));
            variants.Add((Math.Sign(sample.Start.X), Math.Sign(sample.Rotation.Degrees)));
            // At half time the cubic track has reached half of TG's fixed 30 degree turn.
            Assert.That(Math.Abs(sample.Rotation.Degrees), Is.EqualTo(15).Within(0.0001));
            offsets.Add(Math.Round(Math.Abs(sample.Start.X) * 32, 3));
            turns.Add(Math.Round(Math.Abs(sample.Rotation.Degrees), 3));
        }
        Assert.That(variants.Count, Is.EqualTo(4), "Hop side and turn must vary independently for the same item.");
        Assert.That(offsets, Is.EquivalentTo(new[] { 6d }));
        Assert.That(turns, Is.EquivalentTo(new[] { 15d }));
    }

    [Test]
    public async Task PickupStartsAtFullScaleForEveryInventorySource()
    {
        var bag = await Spawn("ClothingBackpack");
        var innerBag = await Spawn("AnimationTestUnrelatedName");
        foreach (var prototype in new[] { "SheetSteel", "IngotGold", "Wrench", "BoxFolderCentComClipboardEmpty" })
        {
            var item = await SpawnTarget(prototype);
            await Client.WaitAssertion(() =>
            {
                var uid = ToClient(item);
                var originalScale = CEntMan.GetComponent<SpriteComponent>(uid).Scale;
                var bagUid = ToClient(bag);
                var innerUid = ToClient(innerBag);
                var containers = Client.System<SharedContainerSystem>();
                var transforms = Client.System<SharedTransformSystem>();
                var hands = Client.System<Content.Client.Hands.Systems.HandsSystem>();
                var coords = CEntMan.GetComponent<TransformComponent>(CPlayer).Coordinates;
                var pocket = containers.EnsureContainer<ContainerSlot>(CPlayer, "animation-test-pocket");
                var other = CEntMan.SpawnAtPosition(null, coords);
                CEntMan.EnsureComponent<Content.Shared.Hands.Components.HandsComponent>(other);
                var otherPocket = containers.EnsureContainer<ContainerSlot>(other, "animation-test-pocket");
                var outerStorage = CEntMan.GetComponent<StorageComponent>(bagUid).Container;
                var innerStorage = CEntMan.GetComponent<StorageComponent>(innerUid).Container;
                Assert.That(containers.Insert(innerUid, outerStorage), Is.True);

                foreach (var source in new[] { "floor", "same-cell floor", "own pocket", "own nested bag", "external nested bag", "other inventory" })
                {
                    transforms.SetCoordinates(uid, source == "floor" ? coords.Offset(Vector2.UnitX) : coords);
                    switch (source)
                    {
                        case "own pocket":
                            Assert.That(containers.Insert(uid, pocket), Is.True);
                            break;
                        case "own nested bag":
                            Assert.That(containers.Insert(bagUid, pocket), Is.True);
                            Assert.That(containers.Insert(uid, innerStorage), Is.True);
                            break;
                        case "external nested bag":
                            Assert.That(containers.Remove(bagUid, pocket), Is.True);
                            transforms.SetCoordinates(bagUid, coords);
                            Assert.That(containers.Insert(uid, innerStorage), Is.True);
                            break;
                        case "other inventory":
                            Assert.That(containers.Insert(uid, otherPocket), Is.True);
                            break;
                    }

                    // Use the real pickup: source ownership must be captured before insertion into the hand.
                    Assert.That(hands.TryPickup(CPlayer, uid, checkActionBlocker: false), Is.True, source);
                    var count = 0;
                    var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
                    while (query.MoveNext(out var cloneUid, out _, out var clone))
                    {
                        Assert.That(clone.Scale, Is.EqualTo(originalScale), $"{prototype}: {source}, before first frame");
                        Client.System<AnimationPlayerSystem>().FrameUpdate(0);
                        Assert.That(clone.Scale, Is.EqualTo(originalScale), $"{prototype}: {source}, first key");
                        if (source is "own pocket" or "own nested bag")
                        {
                            var previous = clone.Scale.LengthSquared();
                            for (var frame = 0; frame < 39; frame++)
                            {
                                Client.System<AnimationPlayerSystem>().FrameUpdate(0.01f);
                                var current = clone.Scale.LengthSquared();
                                Assert.That(current, Is.LessThanOrEqualTo(previous + 0.00001f),
                                    $"{prototype}: {source}, pickup must not grow again before fading out");
                                previous = current;
                            }
                            Assert.That(Vector2.Distance(clone.Scale, originalScale * 0.4875f), Is.LessThan(0.00001f));
                        }
                        CEntMan.DeleteEntity(cloneUid);
                        count++;
                    }
                    Assert.That(count, Is.EqualTo(1), source);
                    Assert.That(CEntMan.GetComponent<SpriteComponent>(uid).Scale, Is.EqualTo(originalScale));
                    Assert.That(containers.TryGetContainingContainer(uid, out var hand), Is.True);
                    Assert.That(containers.Remove(uid, hand), Is.True);
                }
                Assert.That(containers.Remove(innerUid, outerStorage), Is.True);
                transforms.SetCoordinates(innerUid, coords);
                CEntMan.DeleteEntity(other);
            });
        }
    }

    [Test]
    public void BagsInheritAnimationWithoutSpriteOrIdMatching()
    {
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        foreach (var prototype in new[]
                 {
                     "AnimationTestUnrelatedName", "ClothingBackpack", "ClothingBeltUtility",
                     "ChemBag", "OreBagOfHolding", "TrashBag", "BooksBag", "MailBag",
                     "PlantBag", "MaterialBag", "ConstructionBag", "DiceBag",
                 })
        {
            Assert.That(prototypes.Index<EntityPrototype>(prototype).Components.ContainsKey("BagRustle"),
                Is.True, prototype);
        }
        EntProtoId rigidStorage = "AnimationTestRigidStorage";
        Assert.That(prototypes.Index(rigidStorage).Components.ContainsKey("BagRustle"),
            Is.False, "Rigid storage must remain opt-in.");
    }

    [Test]
    public async Task BulkTransferRustlesOncePerStorageOnlyOnSuccess()
    {
        var source = await Spawn("ClothingBackpack");
        var target = await Spawn("ClothingBackpack");
        var first = await Spawn("Wrench");
        var second = await Spawn("Wrench");
        var counts = new List<int>();
        var directions = Array.Empty<bool>();
        var moved = false;
        var movedWhileCloaked = false;
        await Server.WaitPost(() =>
        {
            var system = Server.System<SharedStorageSystem>();
            var sourceUid = ToServer(source);
            var targetUid = ToServer(target);
            system.Insert(sourceUid, ToServer(first), out _);
            system.Insert(sourceUid, ToServer(second), out _);
            var targetStorage = SEntMan.GetComponent<StorageComponent>(targetUid);
            targetStorage.Blacklist = new EntityWhitelist { Components = new[] { "Item" } };
            STestSystem.StorageFeedback.Clear();
            system.TransferEntities(sourceUid, targetUid, SPlayer);
            counts.Add(STestSystem.StorageFeedback.Count);
            targetStorage.Blacklist = null;
            var stealth = SEntMan.EnsureComponent<StealthComponent>(SPlayer);
            stealth.Enabled = true;
            system.TransferEntities(sourceUid, targetUid, SPlayer);
            counts.Add(STestSystem.StorageFeedback.Count);
            movedWhileCloaked = targetStorage.Container.Contains(ToServer(first)) && targetStorage.Container.Contains(ToServer(second));
            system.TransferEntities(targetUid, sourceUid);
            stealth.Enabled = false;
            system.TransferEntities(sourceUid, targetUid, SPlayer);
            counts.Add(STestSystem.StorageFeedback.Count);
            directions = STestSystem.StorageFeedback.ConvertAll(e => e.Removing).ToArray();
            moved = targetStorage.Container.Contains(ToServer(first)) && targetStorage.Container.Contains(ToServer(second));
            STestSystem.StorageFeedback.Clear();
            system.TransferEntities(sourceUid, targetUid, SPlayer);
            counts.Add(STestSystem.StorageFeedback.Count);
        });
        Assert.That(counts, Is.EqualTo(new[] { 0, 0, 2, 0 }));
        Assert.That(directions, Is.EqualTo(new[] { true, false }));
        Assert.That(moved, Is.True);
        Assert.That(movedWhileCloaked, Is.True, "Cloaking must suppress presentation, not the transfer.");
    }

    [Test]
    public async Task PlacementSurvivesContainerStateReplay()
    {
        var item = await SpawnTarget("Wrench");
        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(item);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var originalColor = sprite.Color;
            var originalScale = sprite.Scale;
            var originalOffset = sprite.Offset;
            var coords = CEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            var containers = Client.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(CPlayer, "hand_left", out var hand), Is.True);

            var placed = new ItemPlacementAnimationEvent(item, PlayerCoords);
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref placed);
            var state = CEntMan.GetComponent<ItemPlacementVisualComponent>(uid);
            Assert.That(state.Active, Is.True);

            // The rollback and replay use the real container transitions, including their notifications.
            using (CTiming.StartStateApplicationArea())
                Assert.That(containers.Insert(uid, hand), Is.True);
            Assert.That(state.Active, Is.True);
            Assert.That(sprite.Color.A, Is.Zero);
            using (CTiming.StartPastPredictionArea())
            {
                Assert.That(containers.Remove(uid, hand), Is.True);
                Client.System<SharedTransformSystem>().SetCoordinates(uid, coords);
            }

            Client.System<AnimationPlayerSystem>().FrameUpdate(0.15f);
            Assert.That(state.Active, Is.True);
            Assert.That(sprite.Color.A, Is.GreaterThan(0).And.LessThan(originalColor.A));

            // A new, genuine insertion must still cancel and restore the effect.
            Assert.That(containers.Insert(uid, hand), Is.True);
            Assert.That(state.Active, Is.False);
            Assert.That(sprite.Color, Is.EqualTo(originalColor));
            Assert.That(sprite.Scale, Is.EqualTo(originalScale));
            Assert.That(sprite.Offset, Is.EqualTo(originalOffset));
        });
    }

    [Test]
    public async Task TransferFromCarriedBagToWorldBagAnimates()
    {
        var source = await PlaceInHands("ClothingBackpack");
        var target = await SpawnTarget("ClothingBackpack");
        var item = await Spawn("Wrench");
        var secondItem = await Spawn("Screwdriver");
        var sourceInserted = false;
        var targetInserted = false;
        var count = 0;
        var reverseCount = 0;
        var returnedToCarried = false;
        await Client.WaitPost(() =>
        {
            var sourceUid = ToClient(source);
            var targetUid = ToClient(target);
            var itemUid = ToClient(item);
            var secondUid = ToClient(secondItem);
            var storage = Client.System<Content.Client.Storage.Systems.StorageSystem>();
            sourceInserted = storage.Insert(sourceUid, itemUid, out _, playVisual: false);
            sourceInserted &= storage.Insert(sourceUid, secondUid, out _, playVisual: false);
            storage.TransferEntities(sourceUid, targetUid, CPlayer);
            targetInserted = CEntMan.GetComponent<StorageComponent>(targetUid).Container.Contains(itemUid);
            targetInserted &= CEntMan.GetComponent<StorageComponent>(targetUid).Container.Contains(secondUid);
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
            while (query.MoveNext(out var cloneUid, out _))
            {
                count++;
                CEntMan.DeleteEntity(cloneUid);
            }
            storage.TransferEntities(targetUid, sourceUid, CPlayer);
            returnedToCarried = CEntMan.GetComponent<StorageComponent>(sourceUid).Container.Contains(itemUid);
            returnedToCarried &= CEntMan.GetComponent<StorageComponent>(sourceUid).Container.Contains(secondUid);
            var reverseQuery = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
            while (reverseQuery.MoveNext(out _))
                reverseCount++;
        });
        Assert.That(sourceInserted, Is.True);
        Assert.That(targetInserted, Is.True);
        Assert.That(count, Is.EqualTo(2));
        Assert.That(returnedToCarried, Is.True);
        Assert.That(reverseCount, Is.Zero, "No public flight into the carried bag.");
    }

    [Test]
    public async Task FloorStorageFlightsKeepTheirDepthDuringRapidReversal()
    {
        var bag = await SpawnTarget("ClothingBackpack");
        var item = await Spawn("Crowbar");
        await Client.WaitAssertion(() =>
        {
            var owner = ToClient(bag);
            var itemUid = ToClient(item);
            var hands = Client.System<Content.Client.Hands.Systems.HandsSystem>();
            var storage = Client.System<Content.Client.Storage.Systems.StorageSystem>();
            var animations = Client.System<AnimationPlayerSystem>();
            var bagSprite = CEntMan.GetComponent<SpriteComponent>(owner);
            var bagDepth = bagSprite.DrawDepth;
            Assert.That(bagDepth, Is.EqualTo((int) Content.Shared.DrawDepth.DrawDepth.Items));
            Assert.That(hands.TryPickup(CPlayer, itemUid, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(storage.PlayerInsertHeldEntity(owner, CPlayer), Is.True);

            // Reverse before the insertion flight has completed, as with rapid clicks in the UI.
            Assert.That(hands.TryPickup(CPlayer, itemUid, checkActionBlocker: false), Is.True);
            var clones = new List<EntityUid>();
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            while (query.MoveNext(out var cloneUid, out _, out var sprite))
            {
                Assert.That(sprite.DrawDepth, Is.LessThan(bagDepth));
                clones.Add(cloneUid);
            }
            Assert.That(clones, Has.Count.EqualTo(2));

            // Position, rotation, scale and the bag's rustle all change the bounding boxes.
            animations.FrameUpdate(0.15f);
            Client.System<BagRustleVisualSystem>().FrameUpdate(0.15f);
            foreach (var clone in clones)
            {
                Assert.That(CEntMan.GetComponent<SpriteComponent>(clone).DrawDepth, Is.LessThan(bagDepth));
                CEntMan.DeleteEntity(clone);
            }
            Assert.That(bagSprite.DrawDepth, Is.EqualTo(bagDepth), "The real bag must keep its original layer.");
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task InsertionKeepsFlyingUntilItVanishesWithoutAnArrivalTail(bool sameTile)
    {
        try
        {
            await CheckInsertionFlight(sameTile);
        }
        catch (Exception error)
        {
            // Register remote assertion failures in this test's NUnit context.
            Assert.Fail($"Client insertion regression failed: {error}");
        }
    }

    private async Task CheckInsertionFlight(bool sameTile)
    {
        var bag = await SpawnTarget("ClothingBackpack");
        var item = await Spawn("Wrench");
        await Client.WaitAssertion(() =>
        {
            var owner = ToClient(bag);
            var uid = ToClient(item);
            var coords = CEntMan.GetComponent<TransformComponent>(CPlayer).Coordinates;
            Client.System<TransformSystem>().SetCoordinates(owner, sameTile ? coords : coords.Offset(Vector2.UnitX));
            var hands = Client.System<Content.Client.Hands.Systems.HandsSystem>();
            Assert.That(hands.TryPickup(CPlayer, uid, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(Client.System<Content.Client.Storage.Systems.StorageSystem>().PlayerInsertHeldEntity(owner, CPlayer), Is.True);
            var clones = new List<EntityUid>();
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
            while (query.MoveNext(out var clone, out _))
                clones.Add(clone);
            Assert.That(clones, Has.Count.EqualTo(1));
            var effect = clones[0];
            var sprite = CEntMan.GetComponent<SpriteComponent>(effect);
            var scale = sprite.Scale;
            var animations = Client.System<AnimationPlayerSystem>();
            try
            {
                animations.FrameUpdate(0.3f);
                Assert.That(CEntMan.EntityExists(effect), Is.True, "The flight must continue beyond the previous 0.30s endpoint.");
                var approachingScale = sprite.Scale;
                var approachingPosition = CEntMan.GetComponent<TransformComponent>(effect).LocalPosition;
                var approachingAlpha = sprite.Color.A;
                Assert.That(approachingScale.LengthSquared(), Is.LessThan(scale.LengthSquared()));
                Assert.That(approachingAlpha, Is.InRange(0.0001f, 0.999f));
                animations.FrameUpdate(0.04f);
                Assert.That(Vector2.Distance(CEntMan.GetComponent<TransformComponent>(effect).LocalPosition, approachingPosition),
                    Is.GreaterThan(0.00001f), "The final 0.05s must still be movement, not a stationary fade.");
                Assert.That(sprite.Scale.LengthSquared(), Is.LessThanOrEqualTo(approachingScale.LengthSquared()));
                Assert.That(sprite.Color.A, Is.LessThan(approachingAlpha));
                animations.FrameUpdate(0.011f);
                Assert.That(sprite.Visible, Is.False,
                    "The flight must disappear at 0.35s without any post-arrival tail.");
                // Release the player's finished entry before deleting its hidden clone.
                var pickup = Client.System<EntityPickupAnimationSystem>();
                pickup.FrameUpdate(0);
                animations.FrameUpdate(0);
                pickup.FrameUpdate(0);
                Assert.That(CEntMan.EntityExists(effect), Is.False,
                    "The invisible clone must be deleted after the animation player releases it.");
                Assert.That(CEntMan.GetComponent<StorageComponent>(owner).Container.Contains(uid), Is.True);
            }
            finally
            {
                if (CEntMan.EntityExists(effect))
                    CEntMan.DeleteEntity(effect);
            }
        });
    }

    [Test]
    public async Task CarriedBagAllowsExtractionButSuppressesInsertion()
    {
        foreach (var prototype in new[] { "ClothingBackpack", "BoxFolderCentComClipboardEmpty", "Medkit", "BriefcaseBrown", "ToolboxMechanical", "BoxBottle" })
        {
            var bag = await PlaceInHands(prototype);
            var item = await SpawnTarget("Wrench");
            await Client.WaitAssertion(() =>
            {
                var uid = ToClient(item);
                var coords = CEntMan.GetComponent<TransformComponent>(uid).Coordinates;
                var pickup = new PickupAnimationProfileEvent(coords, coords.Position, ToClient(bag));
                CEntMan.EventBus.RaiseLocalEvent(uid, ref pickup);
                Assert.That(pickup.Suppress, Is.False);
                Assert.That(pickup.Animation?.Length, Is.EqualTo(TimeSpan.FromSeconds(0.4)));
                Assert.That(pickup.Animation, Is.Not.Null, prototype);

                var insertion = new PickupAnimationProfileEvent(coords, coords.Position, ToClient(bag), Inserting: true);
                CEntMan.EventBus.RaiseLocalEvent(uid, ref insertion);
                Assert.That(insertion.Suppress, Is.True, prototype);

                var attempt = new StorageInsertionAnimationAttemptEvent();
                CEntMan.EventBus.RaiseLocalEvent(ToClient(bag), ref attempt);
                Assert.That(attempt.Cancelled, Is.True, "Suppress flight before allocating the network payload.");
            });
        }

        var disabledItem = await SpawnTarget("Wrench");
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var enabled = cfg.GetCVar(ArcaneCVars.ItemAnimations);
            try
            {
                cfg.SetCVar(ArcaneCVars.ItemAnimations, false);
                var uid = ToClient(disabledItem);
                var xform = CEntMan.GetComponent<TransformComponent>(uid);
                Client.System<EntityPickupAnimationSystem>().AnimateEntityPickup(uid, xform.Coordinates, xform.LocalPosition + Vector2.UnitX, xform.LocalRotation);
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
                Assert.That(query.MoveNext(out _), Is.False, "Disabling the new profile must not revive the legacy animation.");
            }
            finally
            {
                cfg.SetCVar(ArcaneCVars.ItemAnimations, enabled);
            }
        });
    }

    [Test]
    public async Task ItemSlotFeedbackSupportsHolstersAndMachines()
    {
        try
        {
            await CheckItemSlotFeedback();
        }
        catch (Exception error)
        {
            TestContext.Out.WriteLine(error);
            throw;
        }
    }

    private async Task CheckItemSlotFeedback()
    {
        var holster = await Spawn("ClothingBeltHolster");
        var pistol = await Spawn("WeaponPistolMk58");
        var machine = await Spawn("ChemMaster");
        var beaker = await Spawn("Beaker");
        await Client.WaitAssertion(() =>
        {
            var owner = ToClient(holster);
            var item = ToClient(pistol);
            var containers = Client.System<SharedContainerSystem>();
            var transforms = Client.System<SharedTransformSystem>();
            var hands = Client.System<Content.Client.Hands.Systems.HandsSystem>();
            var slots = Client.System<ItemSlotsSystem>();
            var rustle = Client.System<BagRustleVisualSystem>();
            var animations = Client.System<AnimationPlayerSystem>();
            var coords = CEntMan.GetComponent<TransformComponent>(CPlayer).Coordinates;
            var pocket = containers.EnsureContainer<ContainerSlot>(CPlayer, "animation-test-holster");
            var scale = CEntMan.GetComponent<SpriteComponent>(item).Scale;
            var holderScale = CEntMan.GetComponent<SpriteComponent>(owner).Scale;
            Assert.That(slots.TryGetSlot(owner, "item", out var slot), Is.True);

            foreach (var carried in new[] { false, true })
            {
                transforms.SetCoordinates(owner, coords.Offset(Vector2.UnitX));
                if (carried)
                    Assert.That(containers.Insert(owner, pocket), Is.True);
                Assert.That(hands.TryPickup(CPlayer, item, checkActionBlocker: false, animate: false), Is.True);

                // A denied slot action must not start either presentation effect.
                slots.SetLock(owner, slot, true);
                Assert.That(slots.TryInsertFromHand(owner, slot, (CPlayer, null)), Is.False);
                if (CEntMan.TryGetComponent<BagRustleVisualComponent>(owner, out var previous))
                    Assert.That(previous.Elapsed, Is.GreaterThanOrEqualTo(0.35f));
                slots.SetLock(owner, slot, false);

                Assert.That(slots.TryInsertFromHand(owner, slot, (CPlayer, null)), Is.True);
                var state = CEntMan.GetComponent<BagRustleVisualComponent>(owner);
                Assert.That(state.Removing, Is.False);
                Assert.That(state.Elapsed, Is.Zero);
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
                var count = 0;
                while (query.MoveNext(out var clone, out _, out var sprite))
                {
                    Assert.That(sprite.Scale, Is.EqualTo(scale));
                    CEntMan.DeleteEntity(clone);
                    count++;
                }
                Assert.That(count, Is.EqualTo(1), "Both floor and carried holsters allow insertion flight.");
                rustle.FrameUpdate(0.15f);
                Assert.That(Vector2.Distance(state.Scale, new Vector2(1.1f, 0.9f)), Is.LessThan(0.00001f));
                rustle.FrameUpdate(0.2f);

                Assert.That(slots.TryEjectToHands(owner, slot, CPlayer, doAfter: false), Is.True);
                Assert.That(hands.IsHolding(CPlayer, item), Is.True);
                Assert.That(state.Removing, Is.True);
                Assert.That(state.Elapsed, Is.Zero);
                query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
                count = 0;
                while (query.MoveNext(out var clone, out _, out var sprite))
                {
                    Assert.That(sprite.Scale, Is.EqualTo(scale));
                    animations.FrameUpdate(0);
                    CEntMan.DeleteEntity(clone);
                    count++;
                }
                Assert.That(count, Is.EqualTo(1));
                rustle.FrameUpdate(0.15f);
                Assert.That(Vector2.Distance(state.Scale, new Vector2(0.9f, 1.1f)), Is.LessThan(0.00001f));
                rustle.FrameUpdate(0.2f);
                Assert.That(Vector2.Distance(CEntMan.GetComponent<SpriteComponent>(owner).Scale, holderScale), Is.LessThan(0.00001f));
                Assert.That(slots.TryEjectToHands(owner, slot, CPlayer, doAfter: false), Is.False);
                Assert.That(state.Elapsed, Is.GreaterThanOrEqualTo(0.35f));
                Assert.That(containers.TryGetContainingContainer(item, out var hand), Is.True);
                Assert.That(containers.Remove(item, hand), Is.True);
                transforms.SetCoordinates(item, coords);
                if (carried)
                    Assert.That(containers.Remove(owner, pocket), Is.True);
            }

            var machineUid = ToClient(machine);
            var beakerUid = ToClient(beaker);
            var beakerScale = CEntMan.GetComponent<SpriteComponent>(beakerUid).Scale;
            Assert.That(slots.TryGetSlot(machineUid, "beakerSlot", out var beakerSlot), Is.True);
            Assert.That(hands.TryPickup(CPlayer, beakerUid, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(slots.TryInsertFromHand(machineUid, beakerSlot, (CPlayer, null)), Is.True);
            Assert.That(CEntMan.HasComponent<BagRustleVisualComponent>(machineUid), Is.False);
            var beakerQuery = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            var beakerCount = 0;
            while (beakerQuery.MoveNext(out var clone, out _, out var sprite))
            {
                Assert.That(sprite.Scale, Is.EqualTo(beakerScale));
                animations.FrameUpdate(0.175f);
                Assert.That(Vector2.Distance(sprite.Scale, beakerScale * 0.74375f), Is.LessThan(0.00001f));
                CEntMan.DeleteEntity(clone);
                beakerCount++;
            }
            Assert.That(beakerCount, Is.EqualTo(1), "A fixed machine uses the same new insertion profile without an opt-in tag.");
        });
    }

    [Test]
    public async Task AreaInsertionRustlesOnce()
    {
        var bag = await PlaceInHands("ClothingBackpack");
        // Area pickup excludes sensor fixtures; Screwdriver has a non-hard fixture in Trauma.
        var first = await SpawnTarget("Wrench", PlayerCoords);
        var second = await Spawn("Wrench", PlayerCoords);
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<StorageComponent>(ToServer(bag)).AreaInsert = true;
            STestSystem.StorageFeedback.Clear();
        });
        await Interact((NetEntity?) null, PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var container = SEntMan.GetComponent<StorageComponent>(ToServer(bag)).Container;
            Assert.That(container.Contains(ToServer(first)), Is.True);
            Assert.That(container.Contains(ToServer(second)), Is.True);
            Assert.That(STestSystem.StorageFeedback.Count, Is.EqualTo(1));
            Assert.That(STestSystem.StorageFeedback[0].Removing, Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task DeliberatePlacementEmitsOnce(bool table)
    {
        await SpawnTarget(table ? "Table" : "Wrench");
        var item = await PlaceInHands("Screwdriver");
        await Server.WaitPost(() => STestSystem.PlacedItems.Clear());
        if (table)
            await Interact(awaitDoAfters: false);
        else
            await PressKey(ContentKeyFunctions.Drop);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(STestSystem.PlacedItems, Is.EqualTo(new[] { ToServer(item) }));
            Assert.That(HandSys.IsHolding(SPlayer, ToServer(item)), Is.False);
        });
    }

    [Test]
    public async Task PlacementCancellationRestoresSpriteBeforePickup()
    {
        var item = await SpawnTarget("Wrench");
        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(item);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var originalScale = sprite.Scale;
            var originalOffset = sprite.Offset;
            var originalRotation = sprite.Rotation;
            var originalColor = sprite.Color;
            var placed = new ItemPlacementAnimationEvent(item, PlayerCoords);
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref placed);
            Assert.That(CEntMan.TryGetComponent<ItemPlacementVisualComponent>(uid, out var state), Is.True);
            Assert.That(state.Active, Is.True);
            Assert.That(sprite.Color.A, Is.Zero);

            var coords = CEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            var pickup = new PickupAnimationProfileEvent(coords, coords.Position + Vector2.UnitX, null);
            CEntMan.EventBus.RaiseLocalEvent(uid, ref pickup);
            Assert.That(state.Active, Is.False);
            Assert.That(sprite.Scale, Is.EqualTo(originalScale));
            Assert.That(sprite.Offset, Is.EqualTo(originalOffset));
            Assert.That(sprite.Rotation, Is.EqualTo(originalRotation));
            Assert.That(sprite.Color, Is.EqualTo(originalColor));
            Assert.That(pickup.Animation.Length, Is.EqualTo(TimeSpan.FromSeconds(0.3)));
        });

        foreach (var paused in new[] { false, true })
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                var uid = ToClient(item);
                var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                var originalScale = sprite.Scale;
                var originalOffset = sprite.Offset;
                var originalRotation = sprite.Rotation;
                var originalColor = sprite.Color;
                var metadata = Client.System<MetaDataSystem>();
                var cfg = Client.ResolveDependency<IConfigurationManager>();
                var enabled = cfg.GetCVar(ArcaneCVars.ItemAnimations);
                try
                {
                    var placed = new ItemPlacementAnimationEvent(item, PlayerCoords);
                    CEntMan.EventBus.RaiseEvent(EventSource.Local, ref placed);
                    var state = CEntMan.GetComponent<ItemPlacementVisualComponent>(uid);
                    var animations = Client.System<AnimationPlayerSystem>();
                    animations.FrameUpdate(0.1f);
                    Assert.That(sprite.Color.A, Is.LessThan(originalColor.A));
                    metadata.SetEntityPaused(uid, paused);

                    cfg.SetCVar(ArcaneCVars.ItemAnimations, false);
                    Assert.That(state.Active, Is.False, "Disabling animations must also restore a paused item.");
                    Assert.That(sprite.Scale, Is.EqualTo(originalScale));
                    Assert.That(sprite.Offset, Is.EqualTo(originalOffset));
                    Assert.That(sprite.Rotation, Is.EqualTo(originalRotation));
                    Assert.That(sprite.Color, Is.EqualTo(originalColor));
                    metadata.SetEntityPaused(uid, false);
                    animations.FrameUpdate(0.1f);
                    Assert.That(sprite.Scale, Is.EqualTo(originalScale));
                    Assert.That(sprite.Offset, Is.EqualTo(originalOffset));
                    Assert.That(sprite.Rotation, Is.EqualTo(originalRotation));
                    Assert.That(sprite.Color, Is.EqualTo(originalColor), "Stopped placement tracks must not change the restored item again.");
                }
                finally
                {
                    metadata.SetEntityPaused(uid, false);
                    cfg.SetCVar(ArcaneCVars.ItemAnimations, enabled);
                }
            });
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task HeldInsertionVisualRequiresSuccess(bool reject)
    {
        await SpawnTarget("ClothingBackpack");
        var item = await PlaceInHands("Wrench");
        await Server.WaitPost(() =>
        {
            if (reject)
                SEntMan.GetComponent<StorageComponent>(STarget!.Value).Blacklist =
                    new EntityWhitelist { Components = new[] { "Item" } };
        });

        await WithInsertionObserver(async deliveries =>
        {
            await Interact(awaitDoAfters: false);
            await RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(HandSys.IsHolding(SPlayer, ToServer(item)), Is.EqualTo(reject)));
            Assert.That(deliveries, Has.Count.EqualTo(reject ? 0 : 1));
            if (!reject)
                Assert.That(deliveries[0].StoredEntities, Is.EqualTo(new[] { item }));
        });
    }

    [Test]
    public async Task MergedStackUsesSurvivingVisualSource()
    {
        await SpawnTarget("ClothingBackpack");
        var survivor = await PlaceInHands("SheetSteel", 5);
        await Interact(awaitDoAfters: false);
        var consumed = await PlaceInHands("SheetSteel", 10);
        var consumedUid = ToServer(consumed);
        await WithInsertionObserver(async deliveries =>
        {
            await Interact(awaitDoAfters: false);
            await RunUntilSynced();
            Assert.That(deliveries, Has.Count.EqualTo(1));
            Assert.That(deliveries[0].StoredEntities, Is.EqualTo(new[] { survivor }));
            await Server.WaitAssertion(() =>
            {
                var survivorUid = ToServer(survivor);
                Assert.That(survivorUid, Is.Not.EqualTo(consumedUid));
                Assert.That(SEntMan.GetComponent<StackComponent>(survivorUid).Count, Is.EqualTo(15));
                Assert.That(SEntMan.GetComponent<StorageComponent>(STarget!.Value).Container.Contains(survivorUid), Is.True);
            });

            // The same path must retain a live source when only part of a stack fits.
            var remainder = await PlaceInHands("SheetSteel", 10);
            await Client.WaitPost(deliveries.Clear);
            await Server.WaitAssertion(() =>
            {
                var stackSystem = Server.System<SharedStackSystem>();
                var survivorUid = ToServer(survivor);
                var max = stackSystem.GetMaxCount(survivorUid);
                stackSystem.SetCount((survivorUid, null), max - 1);
                var storage = SEntMan.GetComponent<StorageComponent>(STarget!.Value);
                storage.Grid.Clear();
                var storageSystem = Server.System<SharedStorageSystem>();
                Assert.That(storageSystem.PlayerInsertHeldEntity(STarget.Value, SPlayer), Is.True);
                Assert.That(SEntMan.GetComponent<StackComponent>(survivorUid).Count, Is.EqualTo(max));
                Assert.That(SEntMan.GetComponent<StackComponent>(ToServer(remainder)).Count, Is.EqualTo(9));
                Assert.That(HandSys.IsHolding(SPlayer, ToServer(remainder)), Is.True);
            });
            await RunTicks(1);
            await RunUntilSynced();
            Assert.That(deliveries, Has.Count.EqualTo(1));
            Assert.That(deliveries[0].StoredEntities, Is.EqualTo(new[] { remainder }));
        });
    }

    private async Task WithInsertionObserver(Func<List<AnimateInsertingEntitiesEvent>, Task> action)
    {
        var observer = await Spawn("InteractionTestMob", PlayerCoords);
        var deliveries = new List<AnimateInsertingEntitiesEvent>();
        var target = Target;
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object sender, object message)
        {
            if (message is AnimateInsertingEntitiesEvent ev && ev.Storage == target)
                deliveries.Add(ev);
        }

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, ToServer(observer)));
        await RunTicks(1);
        await RunUntilSynced();
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await action(deliveries);
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, SPlayer));
            await RunTicks(1);
            await RunUntilSynced();
        }
    }
    // Arcane-End

    // <Trauma> - give this test mob 2 hands
    protected override string PlayerPrototype => "InteractionTestMobStorage";

    [TestPrototypes]
    private const string TestPrototypes = @"
- type: entity
  parent: InteractionTestMob
  id: InteractionTestMobStorage
  components:
  - type: Hands
    hands:
      hand_left:
        location: Left
      hand_right:
        location: Right
    sortedHands:
    - hand_left
    - hand_right

# Arcane-Start
- type: entity
  parent: BaseStorageBag
  id: AnimationTestUnrelatedName
  components:
  - type: Item
    size: Small
  - type: Storage
    maxItemSize: Normal
    grid:
    - 0,0,3,3

- type: entity
  parent: BaseStorageItem
  id: AnimationTestRigidStorage
# Arcane-End
    ";
    // </Trauma>

    /// <summary>
    /// Check that players can interact with items in storage if the storage UI is open
    /// </summary>
    [Test]
    public async Task UiInteractTest()
    {
        var sys = Server.System<SharedContainerSystem>();

        await SpawnTarget("ClothingBackpack");
        var backpack = ToServer(Target);

        // Initially no BUI is open.
        Assert.That(IsUiOpen(StorageComponent.StorageUiKey.Key), Is.False);
        Assert.That(IsUiOpen(PdaUiKey.Key), Is.False);

        await Server.WaitPost(() => SEntMan.RemoveComponent<UseDelayComponent>(STarget!.Value));
        await RunTicks(5);

        // Activating the backpack opens the UI
        await Activate();
        Assert.That(IsUiOpen(StorageComponent.StorageUiKey.Key), Is.True);
        Assert.That(IsUiOpen(PdaUiKey.Key), Is.False);

        // Activating it again closes the UI
        await Activate();
        Assert.That(IsUiOpen(StorageComponent.StorageUiKey.Key), Is.False);

        // Open it again
        await Activate();
        Assert.That(IsUiOpen(StorageComponent.StorageUiKey.Key), Is.True);

        // Pick up a PDA
        var pda = await PlaceInHands("PassengerPDA");
        var sPda = ToServer(pda);
        Assert.That(sys.IsEntityInContainer(sPda), Is.True);
        Assert.That(sys.TryGetContainingContainer((sPda, null), out var container));
        Assert.That(container!.Owner, Is.EqualTo(SPlayer));

        // <Trauma> - pick up the backpack as well to allow interactions with the pda inside of it
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, backpack!.Value));
        });
        // </Trauma>

        // Insert the PDA into the backpack
        await Interact();
        Assert.That(sys.TryGetContainingContainer((sPda, null), out container));
        Assert.That(container!.Owner, Is.EqualTo(backpack));

        // Use "e" / ActivateInWorld to open the PDA UI while it is still in the backpack.
        var ctrl = GetStorageControl(pda);
        await ClickControl(ctrl, ContentKeyFunctions.ActivateItemInWorld);
        await RunTicks(10);
        Assert.That(IsUiOpen(StorageComponent.StorageUiKey.Key), Is.True);
        Assert.That(IsUiOpen(PdaUiKey.Key), Is.True);

        // Click on the pda to pick it up and remove it from the backpack.
        await Server.WaitPost(() => STestSystem.StorageFeedback.Clear()); // Arcane
        await ClickControl(ctrl, ContentKeyFunctions.MoveStoredItem);
        await RunTicks(10);
        // Arcane-Start
        await Server.WaitAssertion(() =>
        {
            Assert.That(STestSystem.StorageFeedback.Count, Is.EqualTo(1));
            Assert.That(STestSystem.StorageFeedback[0].Removing, Is.True);
        });
        // Arcane-End
        Assert.That(sys.TryGetContainingContainer((sPda, null), out container));
        Assert.That(container!.Owner, Is.EqualTo(SPlayer));

        // UIs should still be open
        Assert.That(IsUiOpen(StorageComponent.StorageUiKey.Key), Is.True);
        Assert.That(IsUiOpen(PdaUiKey.Key), Is.True);
    }

    /// <summary>
    /// Retrieve the control that corresponds to the given entity in the currently open storage UI.
    /// </summary>
    private ItemGridPiece GetStorageControl(NetEntity target)
    {
        var uid = ToClient(target);
        var hotbar = GetWidget<HotbarGui>();
        var storageContainer  = GetControlFromField<Control>(nameof(HotbarGui.SingleStorageContainer), hotbar);
        return GetControlFromChildren<ItemGridPiece>(c => c.Entity == uid, storageContainer);
    }
}
