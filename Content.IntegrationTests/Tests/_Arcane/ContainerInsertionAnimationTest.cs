// Arcane-Start
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client.Animations;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Ame.EntitySystems;
using Content.Server.Kitchen.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Ame.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Disposal.Components;
using Content.Shared.Disposal.Unit;
using Content.Shared.Hands;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ContainerInsertionAnimationTest : InteractionTest
{
    [TestCase("DisposalUnit", false, false)]
    [TestCase("DisposalUnit", true, false)]
    [TestCase("KitchenMicrowave", false, false)]
    [TestCase("PaperBin", false, false)]
    [TestCase("PaperBin", false, true)]
    public async Task SuccessfulTransferReachesTheActorExactlyOnce(string prototype, bool ground, bool directHands)
    {
        await SetTile(Plating, grid: MapData.Grid);
        var target = await SpawnTarget(prototype);
        if (prototype == "KitchenMicrowave")
        {
            await Server.WaitPost(() => Server.System<PowerReceiverSystem>().SetNeedsPower(STarget!.Value, false));
            await RunTicks(1);
        }

        var item = await PrepareItem(prototype, ground);
        var deliveries = new List<(int Items, NetEntity Item, int Clones, double Angle)>();
        var expectedAngle = 0d;
        await Server.WaitPost(() =>
        {
            // Held items inherit the actor's rotation; the flight is parented to the target's grid.
            Transform.SetLocalRotationNoLerp(SPlayer, Angle.FromDegrees(70));
            expectedAngle = (Transform.GetWorldRotation(ToServer(item)) -
                Transform.GetWorldRotation(Xform(STarget!.Value).ParentUid)).Degrees;
        });
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is not AnimateInsertingEntitiesEvent ev || ev.Storage != target)
                return;
            var clones = 0;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
            while (query.MoveNext(out _, out _))
                clones++;
            deliveries.Add((ev.StoredEntities.Count,
                ev.StoredEntities.Count > 0 ? ev.StoredEntities[0] : NetEntity.Invalid, clones,
                ev.EntityAngles.Count > 0 ? ev.EntityAngles[0].Degrees : double.NaN));
        }

        var accepted = !ground;
        var contains = false;
        var held = true;
        var discoveryUnchanged = true;
        var binReplicated = prototype != "PaperBin";
        var replicatedBinCount = -1;
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            if (ground)
            {
                await Server.WaitPost(() => accepted = Server.System<SharedDisposalUnitSystem>().TryInsert(
                    (STarget!.Value, SEntMan.GetComponent<DisposalUnitComponent>(STarget.Value)), ToServer(item), SPlayer));
            }
            else if (directHands)
            {
                await Server.WaitPost(() =>
                {
                    if (prototype != "PaperBin")
                    {
                        accepted = HandSys.TryDropIntoContainer((SPlayer, Hands), ToServer(item),
                            SEntMan.GetComponent<MicrowaveComponent>(STarget!.Value).Storage);
                        return;
                    }
                    var verbs = Server.System<SharedVerbSystem>();
                    var container = SEntMan.GetComponent<BinComponent>(STarget!.Value).ItemContainer;
                    var verb = verbs.GetLocalVerbs(STarget.Value, SPlayer, typeof(AlternativeVerb))
                        .SingleOrDefault(v => v.Category == VerbCategory.Insert);
                    discoveryUnchanged = HandSys.IsHolding(SPlayer, ToServer(item)) && !container.Contains(ToServer(item));
                    accepted = false;
                    if (verb == null || !discoveryUnchanged)
                        return;
                    verbs.ExecuteVerb(verb, SPlayer, STarget.Value);
                    accepted = container.Contains(ToServer(item));
                });
            }
            else
                await Interact();

            await Server.WaitRunTicks(1);
            await RunUntilSynced();
            await Server.WaitPost(() =>
            {
                var container = prototype == "DisposalUnit"
                    ? SEntMan.GetComponent<DisposalUnitComponent>(STarget!.Value).Container
                    : prototype == "PaperBin"
                        ? SEntMan.GetComponent<BinComponent>(STarget!.Value).ItemContainer
                        : SEntMan.GetComponent<MicrowaveComponent>(STarget!.Value).Storage;
                contains = container?.Contains(ToServer(item)) == true;
                held = HandSys.IsHolding(SPlayer, ToServer(item));
            });
            if (prototype == "PaperBin")
                await Client.WaitPost(() =>
                {
                    IReadOnlyList<EntityUid> items = CEntMan.GetComponent<BinComponent>(ToClient(target)).Items;
                    replicatedBinCount = items.Count;
                    binReplicated = items.Count == 1 && items[0] == ToClient(item);
                });
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(contains, Is.True, "Exercise an actual successful transfer, not just its visual helper.");
            Assert.That(held, Is.False);
            Assert.That(discoveryUnchanged, Is.True, "Listing verbs must not move the held item.");
            Assert.That(binReplicated, Is.True, $"The client must contain exactly the confirmed item; actual count={replicatedBinCount}.");
            Assert.That(deliveries, Has.Count.EqualTo(1), "The acting client also needs the server-confirmed effect.");
        }
        Assert.That(deliveries[0].Items, Is.EqualTo(1));
        Assert.That(deliveries[0].Item, Is.EqualTo(item));
        Assert.That(deliveries[0].Clones, Is.EqualTo(1));
        // UserInteraction faces the actor toward the target; direct transfers preserve the pre-action angle.
        if (ground || directHands)
            Assert.That(deliveries[0].Angle, Is.EqualTo(expectedAngle).Within(0.001));
    }

    [TestCase("KitchenMicrowave")]
    [TestCase("DisposalUnit")]
    [TestCase("PaperBin")]
    public async Task RefusedTransferDoesNotRetryOrPublishAFlight(string prototype)
    {
        var disposalVerb = prototype == "DisposalUnit";
        var bin = prototype == "PaperBin";
        var useVerb = disposalVerb || bin;
        await SetTile(Plating, grid: MapData.Grid);
        await SpawnTarget(prototype);
        var item = await PrepareItem(prototype);
        var deliveries = 0;
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is AnimateInsertingEntitiesEvent ev && ev.Storage == Target)
                deliveries++;
        }

        var accepted = true;
        var contains = true;
        var checks = 0;
        var foundVerb = !useVerb;
        var discoveryUnchanged = true;
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await Server.WaitPost(() =>
            {
                var probe = Server.System<InteractionTestSystem>();
                var verbs = Server.System<SharedVerbSystem>();
                var verb = useVerb
                    ? verbs.GetLocalVerbs(STarget!.Value, SPlayer, bin ? typeof(AlternativeVerb) : typeof(InteractionVerb))
                        .SingleOrDefault(v => v.Category == VerbCategory.Insert && v.Text == SEntMan.GetComponent<MetaDataComponent>(ToServer(item)).EntityName)
                    : null;
                foundVerb = !useVerb || verb != null;
                discoveryUnchanged = HandSys.IsHolding(SPlayer, ToServer(item));
                probe.RejectContainerOwner = STarget;
                probe.ContainerInsertChecks = 0;
                try
                {
                    var container = disposalVerb
                        ? SEntMan.GetComponent<DisposalUnitComponent>(STarget!.Value).Container
                        : bin ? SEntMan.GetComponent<BinComponent>(STarget!.Value).ItemContainer
                            : SEntMan.GetComponent<MicrowaveComponent>(STarget!.Value).Storage;
                    if (container == null)
                        return;
                    if (verb != null)
                    {
                        verbs.ExecuteVerb(verb, SPlayer, STarget.Value);
                        accepted = container.Contains(ToServer(item));
                    }
                    else if (!useVerb)
                        accepted = HandSys.TryDropIntoContainer((SPlayer, Hands), ToServer(item), container);
                    contains = container.Contains(ToServer(item));
                    checks = probe.ContainerInsertChecks;
                }
                finally
                {
                    probe.RejectContainerOwner = null;
                }
            });
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(foundVerb, Is.True);
            Assert.That(discoveryUnchanged, Is.True);
            Assert.That(checks, Is.EqualTo(2));
            Assert.That(accepted, Is.False);
            Assert.That(contains, Is.False);
            Assert.That(deliveries, Is.Zero);
        }
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task ServerOnlySlotEjectionReachesTheActorAfterSuccess(bool delayed, bool cancel)
    {
        try
        {
            await CheckServerOnlySlotEjection(delayed, cancel);
        }
        catch (Exception error)
        {
            TestContext.Out.WriteLine(error);
            throw;
        }
    }

    private async Task CheckServerOnlySlotEjection(bool delayed, bool cancel)
    {
        await SetTile(Plating, grid: MapData.Grid);
        await SpawnTarget("AmeController");
        var item = await Spawn("AmeJar", PlayerCoords);
        var owner = STarget!.Value;
        await Server.WaitAssertion(() =>
        {
            var slots = Server.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(owner, SharedAmeControllerComponent.FuelSlotId, out var slot), Is.True);
            Assert.That(slots.TryInsert(owner, slot!, ToServer(item), null), Is.True);
            slot!.EjectDelay = delayed ? TimeSpan.FromSeconds(0.5) : null;
        });
        await RunTicks(1);
        await RunUntilSynced();

        var deliveries = new List<int>();
        var created = 0;
        void OnInitialized(Entity<MetaDataComponent> ent)
        {
            if (ent.Comp.EntityPrototype?.ID == "clientsideclone")
                created++;
        }
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is not PickupAnimationEvent ev || ev.ItemUid != item)
                return;
            var count = 0;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
            while (query.MoveNext(out _, out _))
                count++;
            deliveries.Add(count);
        }

        await Client.WaitPost(() =>
        {
            network.ReceivedSystemMessage += OnMessage;
            CEntMan.EntityInitialized += OnInitialized;
        });
        try
        {
            await Server.WaitPost(() => Server.System<AmeControllerSystem>().TryEject(owner, SPlayer));
            if (delayed)
            {
                Assert.That(deliveries, Is.Empty, "A pending transfer must not publish success feedback.");
                if (cancel)
                    await CancelDoAfters();
                else
                {
                    await Server.WaitRunTicks(1);
                    await RunUntilSynced();
                    await Client.WaitAssertion(() =>
                    {
                        // Without new server states the client freezes simulation. Step the real owner at a future
                        // client tick to exercise first-time completion before the authoritative result arrives.
                        var tick = CGameTiming.CurTick;
                        try
                        {
                            CGameTiming.CurTick = tick + 60;
                            Assert.That(CGameTiming.IsFirstTimePredicted, Is.True);
                            Client.System<Content.Client.DoAfter.DoAfterSystem>().Update(TickPeriod);
                        }
                        finally
                        {
                            CGameTiming.CurTick = tick;
                        }
                        Assert.That(Client.System<Content.Client.Hands.Systems.HandsSystem>().IsHolding(CPlayer, ToClient(item)), Is.True,
                            "The client must predict completion before receiving the server's result.");
                        Assert.That(created, Is.Zero, "Server-confirmed feedback must not also create a predicted clone.");
                    });
                    await Server.WaitAssertion(() => Assert.That(HandSys.IsHolding(SPlayer, ToServer(item)), Is.False));
                    await AwaitDoAfters();
                }
            }
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, ToServer(item)), Is.EqualTo(!cancel));
                var slots = Server.System<ItemSlotsSystem>();
                Assert.That(slots.TryGetSlot(owner, SharedAmeControllerComponent.FuelSlotId, out var slot), Is.True);
                Assert.That(slot!.Item == ToServer(item), Is.EqualTo(cancel));
            });
            Assert.That(deliveries, Has.Count.EqualTo(cancel ? 0 : 1));
            Assert.That(created, Is.EqualTo(cancel ? 0 : 1), "Count the entire action, including clones that already expired.");
            if (!cancel)
                Assert.That(deliveries[0], Is.EqualTo(1), "The server-only caller needs one visible clone on the acting client.");
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                CEntMan.EntityInitialized -= OnInitialized;
            });
        }
    }

    private async Task<NetEntity> PrepareItem(string target, bool ground = false)
    {
        if (target != "PaperBin")
            return ground ? await Spawn("BrokenBottle", PlayerCoords) : await PlaceInHands("BrokenBottle");
        // PlaceInHands("Paper") resolves the stack prototype of that name, not the writable paper entity.
        var item = await Spawn("Paper", PlayerCoords);
        var pickedUp = false;
        await Server.WaitPost(() => pickedUp = HandSys.TryPickup(SPlayer, ToServer(item), animate: false));
        Assert.That(pickedUp, Is.True);
        await RunTicks(1);
        return item;
    }
}
// Arcane-End
