using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Stack;
using static Content.IntegrationTests.Tests.Stacks.StackTestPrototypes;
// Arcane-Start
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Animations;
using Content.Shared.Hands;
using Content.Shared.Input;
using Content.Shared.Stacks;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Input;
using Content.Goobstation.Shared.Stacks;
using Content.Goobstation.Common.Stack;
// Arcane-End

namespace Content.IntegrationTests.Tests.Stacks;

[TestFixture]
[TestOf(typeof(StackSystem))]
public sealed class StackInteractionTest : InteractionTest
{
    [SidedDependency(Side.Server)] private readonly StackSystem _sStackSystem = default!;

    [Test]
    [Description("Test that using a stack on a stack will combine them to the hand.")]
    public async Task InteractUsingTest()
    {
        var held = await Spawn(StackEnt1);
        await Pickup(held);

        await SpawnTarget(StackEnt1);
        await Interact();

        using (Assert.EnterMultipleScope())
        {
            // Assert that the held stack has the full count
            // And the ground stack was deleted
            Assert.That(_sStackSystem.GetCount(ToServer(held)), Is.EqualTo(2));
            Assert.That(SEntMan.EntityExists(ToServer(Target)), Is.False);
        }
    }

    // Arcane-Start
    [TestCase(20)]
    [TestCase(2)]
    public async Task OrdinaryMergeAnimatesOnlyTheTransferredAmount(int donorCount)
    {
        var held = await PlaceInHands("SheetGlass", 28);
        var donor = await SpawnTarget("SheetGlass");
        await Server.WaitPost(() =>
        {
            _sStackSystem.SetCount((ToServer(donor), null), donorCount);
            Transform.SetLocalRotationNoLerp(ToServer(donor), Angle.FromDegrees(23));
        });
        await RunUntilSynced();
        var samples = new List<(int? Amount, string State, double Angle)>();
        var created = 0;
        void OnInitialized(Entity<MetaDataComponent> ent)
        {
            if (ent.Comp.EntityPrototype?.ID == "clientsideclone")
                created++;
        }
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object sender, object message)
        {
            if (message is not PickupAnimationEvent ev || ev.ItemUid != held)
                return;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent, TransformComponent>();
            while (query.MoveNext(out var clone, out _, out var sprite, out var xform))
            {
                Assert.That(Client.System<SpriteSystem>().LayerMapTryGet((clone, sprite), "base", out var layer, false), Is.True);
                samples.Add((ev.VisualStackCount, sprite[layer].RsiState.ToString(), xform.LocalRotation.Degrees));
            }
        }
        await Client.WaitPost(() => {network.ReceivedSystemMessage += OnMessage; CEntMan.EntityInitialized += OnInitialized;});
        try
        {
            await PressKey(EngineKeyFunctions.Use, coordinates: TargetCoords, cursorEntity: donor);
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => {network.ReceivedSystemMessage -= OnMessage; CEntMan.EntityInitialized -= OnInitialized;});
        }
        Assert.That(created, Is.EqualTo(1), "The server-confirmed merge must not duplicate a predicted flight.");
        Assert.That(samples, Has.Count.EqualTo(1));
        Assert.That(samples[0].Amount, Is.EqualTo(2));
        Assert.That(samples[0].State, Is.EqualTo("glass"));
        Assert.That(samples[0].Angle, Is.EqualTo(23).Within(0.001));
        await Server.WaitAssertion(() => Assert.That(_sStackSystem.GetCount(ToServer(held)), Is.EqualTo(30)));
    }

    [TestCase(20)]
    [TestCase(10)]
    public async Task CustomSplitUiIncludesTheActorExactlyOnce(int amount)
    {
        var source = await SpawnTarget("SheetGlass");
        await Server.WaitPost(() => _sStackSystem.SetCount((STarget!.Value, null), 20));
        await Server.WaitAssertion(() => Assert.That(Server.System<SharedUserInterfaceSystem>()
            .TryOpenUi(ToServer(source), StackCustomSplitUiKey.Key, SPlayer), Is.True));
        await RunUntilSynced();
        var deliveries = 0;
        var created = 0;
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object sender, object message)
        {
            if (message is PickupAnimationEvent)
                deliveries++;
        }
        void OnInitialized(Entity<MetaDataComponent> ent)
        {
            if (ent.Comp.EntityPrototype?.ID == "clientsideclone")
                created++;
        }
        await Client.WaitPost(() => {network.ReceivedSystemMessage += OnMessage; CEntMan.EntityInitialized += OnInitialized;});
        try
        {
            await SendBui(StackCustomSplitUiKey.Key, new StackCustomSplitAmountMessage(amount));
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => {network.ReceivedSystemMessage -= OnMessage; CEntMan.EntityInitialized -= OnInitialized;});
        }
        Assert.That(deliveries, Is.EqualTo(1));
        Assert.That(created, Is.EqualTo(1));
        await Server.WaitAssertion(() =>
        {
            var held = HandSys.GetActiveItem((SPlayer, Hands));
            Assert.That(held, Is.Not.Null);
            Assert.That(_sStackSystem.GetCount(held!.Value), Is.EqualTo(amount));
            if (amount == 20)
                Assert.That(held, Is.EqualTo(ToServer(source)));
        });
    }
    // Arcane-End

    [Test]
    [Description("Test alt interact with a stack splits it in half.")]
    // Arcane-Edit-Start: keep failures visible when the integration pair is dirty-disposed.
    public async Task SplitTest()
    {
        try
        {
            await CheckSplitPickup();
        }
        catch (Exception error)
        {
            Assert.Fail($"Stack split regression failed: {error}");
        }
    }

    private async Task CheckSplitPickup()
    {
        // Arcane-Edit-End
        // Arcane-Edit-Start: exercise the real stack appearance and the actor's non-predicted pickup.
        await SpawnTarget("SheetGlass");
        var initial = Vector2.Zero;
        await Server.WaitPost(() =>
        {
            _sStackSystem.SetCount((STarget!.Value, null), 30);
            Transform.SetLocalRotationNoLerp(MapData.Grid, Angle.FromDegrees(90));
            Transform.SetCoordinates(SPlayer, new EntityCoordinates(MapData.Grid, new Vector2(0.5f, 0.5f)));
            Transform.SetCoordinates(STarget.Value, new EntityCoordinates(MapData.Grid, new Vector2(1.5f, 0.5f)));
            Transform.SetLocalRotationNoLerp(SPlayer, Angle.FromDegrees(90));
            Transform.SetLocalRotationNoLerp(STarget.Value, Angle.FromDegrees(23));
            PlayerCoords = SEntMan.GetNetCoordinates(Xform(SPlayer).Coordinates);
            TargetCoords = SEntMan.GetNetCoordinates(Xform(STarget.Value).Coordinates);
            initial = Transform.GetMapCoordinates(STarget.Value).Position;
        });
        await RunTicks(1);
        var visuals = new List<(NetEntity Item, int Count, int? Transferred, Vector2 Initial, string State, int Clones, double Rotation)>();
        EventHandler<object> onMessage = (sender, message) =>
        {
            if (message is not PickupAnimationEvent ev)
                return;

            var item = CEntMan.GetEntity(ev.ItemUid);
            var count = CEntMan.TryGetComponent<StackComponent>(item, out var stack) ? stack.Count : -1;
            var start = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(ev.InitialPosition)).Position;
            var state = "missing";
            var clones = 0;
            var rotation = double.NaN;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent, TransformComponent>();
            while (query.MoveNext(out var cloneUid, out _, out var sprite, out var cloneTransform))
            {
                var sprites = Client.System<SpriteSystem>();
                if (sprites.LayerMapTryGet((cloneUid, sprite), "base", out var layer, logMissing: false))
                    state = sprites.LayerGetRsiState((cloneUid, sprite), layer).ToString();
                clones++;
                rotation = cloneTransform.LocalRotation.Degrees;
            }
            visuals.Add((ev.ItemUid, count, ev.VisualStackCount, start, state, clones, rotation));
        };
        var network = (IEntityNetworkManager)CEntMan;
        await Client.WaitPost(() => network.ReceivedSystemMessage += onMessage);
        NetEntity? heldStack = null;
        var targetCount = 0;
        var heldCount = 0;
        try
        {
            await Interact(altInteract: true);
            await RunTicks(3);
            await Server.WaitPost(() =>
            {
                targetCount = _sStackSystem.GetCount(STarget!.Value);
                if (HandSys.GetActiveItem((ToServer(Player), Hands)) is { } held)
                {
                    heldCount = _sStackSystem.GetCount(held);
                    heldStack = SEntMan.GetNetEntity(held);
                }
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(targetCount, Is.EqualTo(15));
                Assert.That(heldCount, Is.EqualTo(15));
            }
            await Client.WaitAssertion(() =>
            {
                Assert.That(visuals, Has.Count.EqualTo(1), "The actor cannot predict the newly spawned split stack.");
                var visual = visuals[0];
                Assert.That(visual.Item, Is.EqualTo(heldStack), "Animate the detached stack, not the donor.");
                Assert.That(visual.Count, Is.EqualTo(15));
                Assert.That(Vector2.Distance(visual.Initial, initial), Is.LessThan(0.01f));
                Assert.That(visual.Clones, Is.EqualTo(1));
                Assert.That(visual.Rotation, Is.EqualTo(23).Within(0.001), "Keep the donor's angle in grid space, not the actor-relative split angle.");
                Assert.That(visual.State, Is.EqualTo("glass_2"), "Use the detached amount instead of the full-stack sprite.");
                visuals.Clear();
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
                while (query.MoveNext(out var cloneUid, out _))
                    CEntMan.DeleteEntity(cloneUid);
            });

            await Server.WaitPost(() =>
            {
                _sStackSystem.SetCount((SEntMan.GetEntity(heldStack!.Value), null), 28);
                _sStackSystem.UserSplit((STarget!.Value, SEntMan.GetComponent<StackComponent>(STarget.Value)), SPlayer, 5);
            });
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(visuals, Has.Count.EqualTo(1), "Merging into the occupied hand still needs one actor-visible pickup.");
                var visual = visuals[0];
                Assert.That(visual.Item, Is.EqualTo(heldStack));
                Assert.That(visual.Count, Is.EqualTo(30));
                Assert.That(visual.Transferred, Is.EqualTo(2), "Animate the amount that fits, not the requested five or the full recipient.");
                Assert.That(visual.State, Is.EqualTo("glass"));
                Assert.That(visual.Rotation, Is.EqualTo(23).Within(0.001));
                Assert.That(Vector2.Distance(visual.Initial, initial), Is.LessThan(0.01f));
                var uid = CEntMan.GetEntity(heldStack.Value);
                var sprites = Client.System<SpriteSystem>();
                Assert.That(sprites.LayerMapTryGet(uid, "base", out var layer, logMissing: false), Is.True);
                Assert.That(sprites.LayerGetRsiState(uid, layer).ToString(), Is.EqualTo("glass_3"), "Do not change the real held stack's appearance.");
                visuals.Clear();
                var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
                while (query.MoveNext(out var cloneUid, out _))
                    CEntMan.DeleteEntity(cloneUid);
            });

            await Server.WaitPost(() => _sStackSystem.UserSplit((STarget!.Value, SEntMan.GetComponent<StackComponent>(STarget.Value)), SPlayer, 0));
            await RunTicks(2);
            await Client.WaitAssertion(() => Assert.That(visuals, Is.Empty, "A zero split has no pickup effect."));

            await PlaceInHands("Wrench");
            await Server.WaitPost(() => _sStackSystem.UserSplit((STarget!.Value, SEntMan.GetComponent<StackComponent>(STarget.Value)), SPlayer, 7));
            await RunTicks(2);
            await Client.WaitAssertion(() => Assert.That(visuals, Is.Empty, "Dropping a split beside full hands is not a pickup."));

            var replacement = await PlaceInHands("SheetGlass");
            await Server.WaitPost(() =>
            {
                _sStackSystem.SetCount((ToServer(replacement), null), 28);
                _sStackSystem.SetCount((STarget!.Value, null), 2);
                _sStackSystem.UserSplit((STarget.Value, SEntMan.GetComponent<StackComponent>(STarget.Value)), SPlayer, 5);
            });
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(visuals, Has.Count.EqualTo(1), "Consuming the donor must retain the pickup effect.");
                Assert.That(visuals[0].Item, Is.EqualTo(replacement));
                Assert.That(visuals[0].Transferred, Is.EqualTo(2));
                Assert.That(visuals[0].State, Is.EqualTo("glass"));
                visuals.Clear();
            });

            await Server.WaitAssertion(() =>
            {
                _sStackSystem.SetCount((ToServer(replacement), null), 28);
                var maps = Server.System<SharedMapSystem>();
                var remoteMap = maps.CreateMap(out var remoteMapId);
                try
                {
                    var remote = SEntMan.SpawnEntity("SheetGlass", new EntityCoordinates(remoteMap, Vector2.Zero));
                    var stack = SEntMan.GetComponent<StackComponent>(remote);
                    _sStackSystem.UserSplit((remote, stack), SPlayer, 1);
                    Assert.That(stack.Count, Is.EqualTo(29), "Skipping an unavailable visual must not interrupt the split itself.");
                    Assert.That(_sStackSystem.GetCount(ToServer(replacement)), Is.EqualTo(29), "The remote merge succeeds while only its effect is suppressed.");
                }
                finally
                {
                    maps.DeleteMap(remoteMapId);
                }
            });
            await RunTicks(2);
            await Client.WaitAssertion(() => Assert.That(visuals, Is.Empty, "Do not animate a donor on another map."));

            await DropAll();
            var single = await Spawn("SheetGlass1", TargetCoords);
            await RunUntilSynced();
            var created = 0;
            void OnInitialized(Entity<MetaDataComponent> ent)
            {
                if (ent.Comp.EntityPrototype?.ID == "clientsideclone")
                    created++;
            }

            await Client.WaitPost(() => CEntMan.EntityInitialized += OnInitialized);
            try
            {
                // The final unit is an existing entity: it must use the client's predicted pickup, without a server duplicate.
                await PressKey(ContentKeyFunctions.AltActivateItemInWorld, coordinates: TargetCoords, cursorEntity: single);
                await RunUntilSynced();
                await Server.WaitAssertion(() => Assert.That(HandSys.IsHolding(SPlayer, ToServer(single)), Is.True));
                await Client.WaitAssertion(() =>
                {
                    var hands = Client.System<Content.Client.Hands.Systems.HandsSystem>();
                    Assert.That(hands.TryGetActiveItem(CPlayer, out var held), Is.True);
                    Assert.That(held, Is.EqualTo(ToClient(single)));
                    Assert.That(created, Is.EqualTo(1), "Alt-clicking the last unit must create exactly one predicted clone.");
                    Assert.That(visuals, Is.Empty, "The server excludes the actor who already predicted the final unit's pickup.");
                });
            }
            finally
            {
                await Client.WaitPost(() => CEntMan.EntityInitialized -= OnInitialized);
            }
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= onMessage);
        }
        // Arcane-Edit-End
    }

    // TODO test split verb
    // I don't know how to navigate the right click menu in integration tests to find verbs

    // TODO a test for eating a stack
    // Currently the player supplied by InteractionTest doesn't have a body or a stomach to eat with
    // And BodySystem has no API for cleanly adding the needed parts
}
