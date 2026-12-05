using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.VendingMachines;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.VendingMachines;
using Robust.Shared.Prototypes;
// Arcane-Start
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.Vending;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Client.Animations;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.VendingMachines.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
// Arcane-End

namespace Content.IntegrationTests.Tests.Vending;

public sealed class VendingInteractionTest : InteractionTest
{
    // Arcane-Start
    protected override string PlayerPrototype => "MobHuman";
    private const string WallVendingMachineProtoId = "InteractionTestWallVendingMachine";
    private const string DelayedVendingMachineProtoId = "InteractionTestDelayedVendingMachine";
    private const string NonItemVendingMachineProtoId = "InteractionTestNonItemVendingMachine";
    private const string NonItemProductProtoId = "InteractionTestNonItemProduct";
    private const string InstantVendingMachineProtoId = "InteractionTestInstantVendingMachine";
    private const string EarlyVendingMachineProtoId = "InteractionTestEarlyVendingMachine";
    // Arcane-End
    private const string VendingMachineProtoId = "InteractionTestVendingMachine";

    private const string VendedItemProtoId = "InteractionTestItem";

    private const string RestockBoxProtoId = "InteractionTestRestockBox";

    private const string RestockBoxOtherProtoId = "InteractionTestRestockBoxOther";
    private static readonly ProtoId<DamageTypePrototype> TestDamageType = "Blunt";

    [TestPrototypes]
    private const string TestPrototypes = $@"
- type: entity
  parent: BaseItem
  id: {VendedItemProtoId}
  name: {VendedItemProtoId}
# Arcane-Start
  components:
  - type: Sprite
    sprite: error.rsi
# Arcane-End

- type: vendingMachineInventory
  id: InteractionTestVendingInventory
  startingInventory:
    {VendedItemProtoId}: 5

- type: vendingMachineInventory
  id: InteractionTestVendingInventoryOther
  startingInventory:
    {VendedItemProtoId}: 5

- type: entity
  parent: BaseVendingMachineRestock
  id: {RestockBoxProtoId}
  components:
  - type: VendingMachineRestock
    canRestock:
    - InteractionTestVendingInventory

- type: entity
  parent: BaseVendingMachineRestock
  id: {RestockBoxOtherProtoId}
  components:
  - type: VendingMachineRestock
    canRestock:
    - InteractionTestVendingInventoryOther

- type: entity
  id: {VendingMachineProtoId}
  parent: BaseVendingMachine
  components:
  - type: VendingMachine
    pack: InteractionTestVendingInventory
  - type: VendingMachineEject
    ejectDelay: 0 # no delay to speed up tests
  - type: Sprite
    sprite: error.rsi
# Arcane-Start

- type: entity
  id: {WallVendingMachineProtoId}
  parent: {VendingMachineProtoId}
  components:
  - type: WallMount
    arc: 360
    directionalVisibility: false

- type: entity
  id: {DelayedVendingMachineProtoId}
  parent: {VendingMachineProtoId}
  components:
  - type: VendingMachineEject
    ejectDelay: 2
    dispenseDelay: 2

- type: entity
  id: {NonItemProductProtoId}
  name: non-item product
  components:
  - type: Sprite
    sprite: error.rsi

- type: vendingMachineInventory
  id: InteractionTestNonItemInventory
  startingInventory:
    {NonItemProductProtoId}: 5

- type: entity
  id: {NonItemVendingMachineProtoId}
  parent: {DelayedVendingMachineProtoId}
  components:
  - type: VendingMachine
    pack: InteractionTestNonItemInventory

- type: entity
  id: {InstantVendingMachineProtoId}
  parent: {VendingMachineProtoId}
  components:
  - type: VendingMachineEject
    ejectDelay: 2
    dispenseDelay: 0

- type: entity
  id: {EarlyVendingMachineProtoId}
  parent: {InstantVendingMachineProtoId}
  components:
  - type: VendingMachineEject
    dispenseDelay: 0.5

- type: vendingMachineInventory
  id: InteractionTestFilledInventory
  startingInventory:
    JugCarbon: 5
    DrinkHotCoffee: 5

- type: entity
  id: InteractionTestFilledVendor
  parent: {InstantVendingMachineProtoId}
  components:
  - type: VendingMachine
    pack: InteractionTestFilledInventory
# Arcane-End
";

    [Test]
    public async Task InteractUITest()
    {
        await SpawnTarget(VendingMachineProtoId);

        // Should start with no BUI open
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI was open unexpectedly.");

        // Unpowered vending machine does not open BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI opened without power.");

        // Power the vending machine
        var apc = await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);

        // Interacting with powered vending machine opens BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "BUI failed to open.");

        // Interacting with it again closes the BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI failed to close on interaction.");

        // Reopen BUI for the next check
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "BUI failed to reopen.");

        // Remove power
        await Delete(apc);
        await RunTicks(1);

        // The BUI should close when power is lost
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI failed to close on power loss.");
    }

    // Arcane-Edit-Start
    [TestCase(0, true, false)]
    [TestCase(1, true, false)]
    [TestCase(2, true, false)]
    [TestCase(0, false, false)]
    [TestCase(0, true, true)]
    public async Task DispenseItemTest(int occupiedHands, bool animations, bool wall)
    // Arcane-Edit-End
    {
        // Arcane-Edit-Start
        var vendorEnt = await PrepareVendor(wall ? WallVendingMachineProtoId : VendingMachineProtoId);
        // Arcane-Edit-End
        var vendingSystem = SEntMan.System<VendingMachineSystem>();
        var items = vendingSystem.GetAllInventory(vendorEnt);
        // Arcane-Edit-Start
        Assert.That(items.Single().Amount, Is.EqualTo(5));
        if (occupiedHands > 0)
            await PlaceInHands("Crowbar");
        if (occupiedHands > 1)
        {
            await SwapHands();
            await PlaceInHands("Screwdriver");
        }

        var activeHand = Hands.ActiveHandId;
        var expectedHand = occupiedHands == 0 ? activeHand : Hands.SortedHands.Single(hand => hand != activeHand);
        var expectedSource = Transform.GetMapCoordinates(vendorEnt).Position + (wall ? new Vector2(0, -1) : Vector2.Zero);
        var samples = new List<(NetEntity Item, int Clones, bool Inventory, Vector2 Source, Vector2 Scale)>();
        var network = (IEntityNetworkManager) CEntMan;
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var previous = true;
        void OnMessage(object sender, object message)
        {
            if (message is not PickupAnimationEvent ev)
                return;

            var count = 0;
            var scale = Vector2.Zero;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            while (query.MoveNext(out _, out _, out var sprite))
            {
                count++;
                scale = sprite.Scale;
            }
            var source = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(ev.InitialPosition)).Position;
            samples.Add((ev.ItemUid, count, ev.FromInventory, source, scale));
        }

        await Client.WaitPost(() =>
        {
            previous = cfg.GetCVar(ArcaneCVars.ItemAnimations);
            cfg.SetCVar(ArcaneCVars.ItemAnimations, animations);
            network.ReceivedSystemMessage += OnMessage;
        });
        try
        {
            await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, VendedItemProtoId));
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                cfg.SetCVar(ArcaneCVars.ItemAnimations, previous);
            });
        }

        EntityUid? purchased = null;
        await Server.WaitPost(() =>
        {
            purchased = HandSys.GetHeldItem((SPlayer, Hands), expectedHand);
            if (occupiedHands < 2)
                Assert.That(purchased.HasValue && Meta(purchased.Value).EntityPrototype?.ID == VendedItemProtoId, Is.True);
            Assert.That(SEntMan.HasComponent<PendingVendingDeliveryComponent>(vendorEnt), Is.False);
        });
        Assert.That(items.Single().Amount, Is.EqualTo(4));
        if (occupiedHands == 2)
        {
            Assert.That(samples, Is.Empty);
            await AssertEntityLookup(("APCBasic", 1), (VendedItemProtoId, 1));
            return;
        }

        await AssertEntityLookup(("APCBasic", 1));
        var netItem = SEntMan.GetNetEntity(purchased.Value);
        await Client.WaitPost(() =>
        {
            var hands = CEntMan.GetComponent<HandsComponent>(CPlayer);
            Assert.That(Client.System<SharedHandsSystem>().GetHeldItem((CPlayer, hands), expectedHand), Is.EqualTo(ToClient(netItem)));
        });
        Assert.That(samples, Has.Count.EqualTo(1), "The buyer must receive exactly one server-confirmed pickup.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(samples[0].Item, Is.EqualTo(netItem));
            Assert.That(samples[0].Clones, Is.EqualTo(animations ? 1 : 0), "The newly spawned product must already be drawable when its effect arrives.");
            Assert.That(samples[0].Inventory, Is.False);
            Assert.That(Vector2.Distance(samples[0].Source, expectedSource), Is.LessThan(0.0001f));
            if (animations)
                Assert.That(samples[0].Scale, Is.EqualTo(Vector2.One));
        }
        // Arcane-Edit-End
    }

    // Arcane-Start
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task DelayedOrderRetainsItsBuyerAndRechecksReach(bool moveAway, bool revokeAccess)
    {
        var vendor = await PrepareVendor(DelayedVendingMachineProtoId);
        var otherBuyer = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
        var vending = Server.System<VendingMachineSystem>();
        await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, VendedItemProtoId));
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.HasComponent<PendingVendingDeliveryComponent>(vendor), Is.True);
            vending.TryEjectVendorItem(vendor, InventoryType.Regular, VendedItemProtoId, false, ToServer(otherBuyer));
            if (moveAway)
                Transform.SetCoordinates(SPlayer, Position(SPlayer).Offset(new Vector2(10, 0)));
            if (revokeAccess)
            {
                var reader = SEntMan.EnsureComponent<AccessReaderComponent>(vendor);
                var access = Server.System<AccessReaderSystem>();
                access.TrySetAccesses((vendor, reader), [["Captain"]]);
                Assert.That(access.IsAllowed(SPlayer, vendor, reader), Is.False);
            }
        });
        await FinishDelayedVend();

        await Server.WaitPost(() =>
        {
            Assert.That(vending.GetAllInventory(vendor).Single().Amount, Is.EqualTo(4), "Rejected requests cannot spend another item.");
            Assert.That(HandSys.GetActiveItem(ToServer(otherBuyer)), Is.Null, "A rejected request must not replace the buyer.");
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)) != null, Is.EqualTo(!moveAway && !revokeAccess));
            Assert.That(SEntMan.HasComponent<PendingVendingDeliveryComponent>(vendor), Is.False);
        });
        if (moveAway || revokeAccess)
            await AssertEntityLookup(("APCBasic", 1), ("MobHuman", 1), (VendedItemProtoId, 1));
        else
            await AssertEntityLookup(("APCBasic", 1), ("MobHuman", 1));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task NonDeliverableDispenseLeavesHandsUntouched(bool forced, bool projectile)
    {
        var vendor = await PrepareVendor(DelayedVendingMachineProtoId);
        var vending = Server.System<VendingMachineSystem>();
        if (projectile)
            await Server.WaitPost(() => vending.SetShooting((vendor, null), true));
        if (forced || projectile)
            await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, VendedItemProtoId));
        if (!projectile)
            await Server.WaitPost(() => vending.EjectRandom((vendor, null, null), throwItem: false, forceEject: forced));
        await FinishDelayedVend();
        await Server.WaitPost(() =>
        {
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
            Assert.That(SEntMan.HasComponent<PendingVendingDeliveryComponent>(vendor), Is.False);
            Assert.That(vending.GetAllInventory(vendor).Single().Amount, Is.EqualTo(forced ? 3 : 4));
        });
        if (!projectile)
            await AssertEntityLookup(("APCBasic", 1), (VendedItemProtoId, 1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task NonItemProductDropsAtTheBuyerOnlyWhileReachable(bool moveAway)
    {
        var vendor = await PrepareVendor(NonItemVendingMachineProtoId);
        var network = (IEntityNetworkManager) CEntMan;
        var pickupMessages = 0;
        void OnMessage(object sender, object message)
        {
            if (message is PickupAnimationEvent)
                pickupMessages++;
        }
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, NonItemProductProtoId));
            if (moveAway)
                await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, Position(SPlayer).Offset(new Vector2(10, 0))));
            await FinishDelayedVend();
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }

        var product = await FindEntity(NonItemProductProtoId);
        var expectedPosition = Vector2.Zero;
        await Server.WaitPost(() =>
        {
            expectedPosition = Transform.GetMapCoordinates(moveAway ? vendor : SPlayer).Position;
            Assert.That(SEntMan.HasComponent<ItemComponent>(product), Is.False);
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
            Assert.That(Vector2.Distance(Transform.GetMapCoordinates(product).Position, expectedPosition), Is.LessThan(0.0001f));
            Assert.That(SEntMan.HasComponent<PendingVendingDeliveryComponent>(vendor), Is.False);
            Assert.That(Server.System<VendingMachineSystem>().GetAllInventory(vendor).Single().Amount, Is.EqualTo(4));
        });
        var netProduct = SEntMan.GetNetEntity(product);
        await Client.WaitPost(() =>
        {
            var position = Client.System<SharedTransformSystem>().GetMapCoordinates(ToClient(netProduct)).Position;
            Assert.That(Vector2.Distance(position, expectedPosition), Is.LessThan(0.0001f));
        });
        Assert.That(pickupMessages, Is.Zero, "A product without Item must not start a pickup animation.");
        await AssertEntityLookup(("APCBasic", 1), (NonItemProductProtoId, 1));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task EarlyDeliveryPreservesTheOriginalInterval(bool delayed, bool paused)
    {
        var vendor = await PrepareVendor(delayed ? EarlyVendingMachineProtoId : InstantVendingMachineProtoId);
        var vending = Server.System<VendingMachineSystem>();
        var metadata = Server.System<MetaDataSystem>();
        await Server.WaitPost(() =>
        {
            vending.AuthorizedVend(vendor, SPlayer, InventoryType.Regular, VendedItemProtoId,
                SEntMan.GetComponent<VendingMachineComponent>(vendor));
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)) != null, Is.EqualTo(!delayed), "Zero delay must dispense in the accepting call.");
            Assert.That(SEntMan.GetComponent<VendingMachineEjectComponent>(vendor).Ejecting, Is.True);
            vending.TryEjectVendorItem(vendor, InventoryType.Regular, VendedItemProtoId, false, SPlayer);
            Assert.That(vending.GetAllInventory(vendor).Single().Amount, Is.EqualTo(4));
            if (paused)
                metadata.SetEntityPaused(vendor, true);
        });
        if (paused)
        {
            await AdvanceVendTime(3);
            await Server.WaitPost(() =>
            {
                Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
                metadata.SetEntityPaused(vendor, false);
            });
        }
        await AdvanceVendTime(0.2);
        await Server.WaitPost(() => Assert.That(HandSys.GetActiveItem((SPlayer, Hands)) != null, Is.EqualTo(!delayed), "A paused delivery deadline must retain its remaining time."));
        await AdvanceVendTime(0.4);
        await Server.WaitPost(() =>
        {
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Not.Null);
            Assert.That(SEntMan.GetComponent<VendingMachineEjectComponent>(vendor).Ejecting, Is.True);
            vending.TryEjectVendorItem(vendor, InventoryType.Regular, VendedItemProtoId, false, SPlayer);
            Assert.That(vending.GetAllInventory(vendor).Single().Amount, Is.EqualTo(4), "Delivery must not unlock a second purchase early.");
        });
        await DeleteHeldEntity();
        await FinishDelayedVend();
        await Server.WaitPost(() =>
        {
            var eject = SEntMan.GetComponent<VendingMachineEjectComponent>(vendor);
            Assert.That(eject.Ejecting, Is.False);
            Assert.That(eject.DispenseEnd, Is.Null);
            vending.AuthorizedVend(vendor, SPlayer, InventoryType.Regular, VendedItemProtoId,
                SEntMan.GetComponent<VendingMachineComponent>(vendor));
            Assert.That(vending.GetAllInventory(vendor).Single().Amount, Is.EqualTo(3));
        });
        await AdvanceVendTime(0.6);
        await Server.WaitPost(() => Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Not.Null));
        await AssertEntityLookup(("APCBasic", 1));
    }

    [Test]
    public async Task ConfiguredDeliveryTimesKeepExistingIntervals()
    {
        var expected = new (string Id, double Interval, double Delivery)[]
        {
            ("VendingMachineSnack", 1.2, 0),
            ("VendingMachineMedical", 0.6, 0),
            ("VendingMachineGames", 1.8, 0),
            ("VendingMachineCola", 1.9, 0),
            ("VendingMachineHappyHonk", 1.9, 0),
            ("VendingMachineChemicals", 2, 0.5),
            ("VendingMachineChemicalsSyndicate", 2, 0.5),
            ("VendingMachineCoffee", 5, 5),
            ("VendingMachineWallMedical", 1.2, 0),
        };
        await Server.WaitPost(() =>
        {
            foreach (var entry in expected)
            {
                var prototype = ProtoMan.Index<EntityPrototype>(entry.Id);
                Assert.That(prototype.TryComp(out VendingMachineEjectComponent eject, Server.ResolveDependency<IComponentFactory>()), Is.True);
                Assert.That(eject.EjectDelay.TotalSeconds, Is.EqualTo(entry.Interval), entry.Id);
                Assert.That((eject.DispenseDelay ?? eject.EjectDelay).TotalSeconds, Is.EqualTo(entry.Delivery), entry.Id);
                if (entry.Id == "VendingMachineCoffee")
                    Assert.That(eject.DispenseDelay, Is.Null, "Coffee must continue to follow its original delay.");
            }
        });
    }

    private async Task AdvanceVendTime(double seconds)
    {
        var ticks = 0;
        await Server.WaitPost(() => ticks = (int) Math.Ceiling(seconds / Server.ResolveDependency<IGameTiming>().TickPeriod.TotalSeconds));
        await RunTicks(ticks);
    }

    [TestCase("JugCarbon", false)]
    [TestCase("DrinkHotCoffee", false)]
    [TestCase("Jug", true)]
    public async Task LiquidPickupsCaptureUpdatedSolutionLayers(string product, bool fillImmediatelyBeforePickup)
    {
        await PrepareVendor("InteractionTestFilledVendor");
        var samples = new List<(bool Visible, Color Color, Color Expected, string State)>();
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object sender, object message)
        {
            if (message is not PickupAnimationEvent ev)
                return;
            var uid = ToClient(ev.ItemUid);
            Assert.That(Client.System<AppearanceSystem>().TryGetData<Color>(uid, SolutionContainerVisuals.Color, out var expected), Is.True);
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            while (query.MoveNext(out var clone, out _, out var sprite))
            {
                Assert.That(Client.System<SpriteSystem>().LayerMapTryGet((clone, sprite), SolutionContainerLayers.Fill, out var layer, false), Is.True);
                var fill = sprite[layer];
                samples.Add((fill.Visible, fill.Color, expected, fill.RsiState.ToString()));
            }
        }
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            if (fillImmediatelyBeforePickup)
            {
                await Server.WaitAssertion(() =>
                {
                    var item = SEntMan.SpawnEntity(product, Xform(STarget!.Value).Coordinates);
                    var solutions = Server.System<SharedSolutionContainerSystem>();
                    Assert.That(solutions.TryGetSolution(item, "drink", out var solution, out _), Is.True);
                    Assert.That(solutions.TryAddReagent(solution!.Value, "Water", 100, out _), Is.True);
                    Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animateUser: true), Is.True);
                });
            }
            else
                await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, product));
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }
        Assert.That(samples, Has.Count.EqualTo(1));
        Assert.That(samples[0].Visible, Is.True, "The first snapshot must include the liquid, before the normal appearance queue runs.");
        Assert.That(samples[0].Color, Is.EqualTo(samples[0].Expected));
        Assert.That(samples[0].State, Is.Not.Empty);
    }

    private async Task<EntityUid> PrepareVendor(string prototype)
    {
        await SpawnTarget(prototype);
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.True);
        return SEntMan.GetEntity(Target.Value);
    }

    private async Task FinishDelayedVend()
    {
        var ticks = 0;
        await Server.WaitPost(() =>
        {
            var delay = SEntMan.GetComponent<VendingMachineEjectComponent>(STarget.Value).EjectDelay;
            var period = Server.ResolveDependency<IGameTiming>().TickPeriod;
            ticks = (int) Math.Ceiling((delay + TimeSpan.FromSeconds(0.1)) / period);
        });
        await RunTicks(ticks);
    }
    // Arcane-End

    // Arcane-Start
    [Test]
    public async Task CigaretteMachineDispensesHookahWithItsPipeOnce()
    {
        await SpawnTarget("VendingMachineCigs");
        var vendor = SEntMan.GetEntity(Target!.Value);
        var vending = Server.System<VendingMachineSystem>();
        var stock = vending.GetAllInventory(vendor).Single(item => item.ID == "Hookah");
        Assert.That(stock.Amount, Is.EqualTo(1));

        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.True);
        await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, "Hookah"));
        var delay = SComp<VendingMachineEjectComponent>(vendor).EjectDelay;
        await RunSeconds((float) delay.TotalSeconds + 0.1f);

        Assert.That(stock.Amount, Is.Zero);
        await AssertEntityLookup(("APCBasic", 1));
        var hookah = await FindEntity("Hookah");
        await Server.WaitAssertion(() => Assert.That(HandSys.EnumerateHeld((SPlayer, Hands)), Is.EqualTo(new[] { hookah })));
        var pipe = await FindEntity("hookah-pipe");
        Assert.That(SComp<TransformComponent>(pipe).ParentUid, Is.EqualTo(hookah));

        await SendBui(VendingMachineUiKey.Key, new VendingMachineEjectMessage(InventoryType.Regular, "Hookah"));
        await RunSeconds((float) delay.TotalSeconds + 0.1f);
        await AssertEntityLookup(("APCBasic", 1));
        await Server.WaitAssertion(() => Assert.That(HandSys.EnumerateHeld((SPlayer, Hands)), Is.EqualTo(new[] { hookah })));
    }
    // Arcane-End

    [Test]
    public async Task RestockTest()
    {
        var vendingSystem = SEntMan.System<VendingMachineSystem>();

        await SpawnTarget(VendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);

        var items = vendingSystem.GetAllInventory(vendorEnt);

        Assert.That(items, Is.Not.Empty, $"{VendingMachineProtoId} spawned with no items.");
        Assert.That(items.First().Amount, Is.EqualTo(5), $"{VendingMachineProtoId} spawned with unexpected item count.");

        // Try to restock with the maintenance panel closed (nothing happens)
        await InteractUsing(RestockBoxProtoId);

        Assert.That(items.First().Amount, Is.EqualTo(5), "Restocked without opening maintenance panel.");

        // Open the maintenance panel
        await InteractUsing(Screw);

        // Try to restock using the wrong restock box (nothing happens)
        await InteractUsing(RestockBoxOtherProtoId);

        Assert.That(items.First().Amount, Is.EqualTo(5), "Restocked with wrong restock box.");

        // Restock the machine
        await InteractUsing(RestockBoxProtoId);

        Assert.That(items.First().Amount, Is.EqualTo(10), "Restocking resulted in unexpected item count.");
    }

    [Test]
    public async Task RepairTest()
    {
        await SpawnTarget(VendingMachineProtoId);

        // Power the vending machine
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);

        // Break it
        await BreakVendor();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI did not close when vending machine broke.");

        // Make sure we can't open the BUI while it's broken
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "Opened BUI of broken vending machine.");

        // Repair the vending machine
        await InteractUsing(Weld);

        // Make sure the BUI can open now that the machine has been repaired
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "Failed to open BUI after repair.");
    }

    private async Task BreakVendor()
    {
        var damageableSys = SEntMan.System<DamageableSystem>();
        Assert.That(HasComp<DamageableComponent>(), $"{VendingMachineProtoId} does not have DamageableComponent.");
        Assert.That(damageableSys.GetAllDamage(STarget!.Value).GetTotal(), Is.EqualTo(FixedPoint2.Zero), $"{VendingMachineProtoId} started with unexpected damage.");

        // Damage the vending machine to the point that it breaks
        var damageType = ProtoMan.Index(TestDamageType);
        var damage = new DamageSpecifier(damageType, FixedPoint2.New(100));
        await Server.WaitPost(() => damageableSys.TryChangeDamage(SEntMan.GetEntity(Target).Value, damage, ignoreResistances: true));
        await RunTicks(5);
        Assert.That(damageableSys.GetAllDamage(STarget!.Value).GetTotal(), Is.GreaterThan(FixedPoint2.Zero), $"{VendingMachineProtoId} did not take damage.");
    }
}
