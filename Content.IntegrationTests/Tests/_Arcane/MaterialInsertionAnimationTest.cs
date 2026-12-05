// Arcane-Start
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Common.ItemAnimations;
using Content.Arcane.Common.CCVar;
using Content.Client.Animations;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Materials;
using Content.Server.Power.EntitySystems;
using Content.Shared.Materials;
using Content.Trauma.Shared.Materials;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class MaterialInsertionAnimationTest : InteractionTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task NativeMachineFeedbackRequiresServerConfirmation(bool rejectedByServer)
    {
        await SetTile(Plating, grid: MapData.Grid);
        await SpawnTarget("Protolathe");
        var owner = STarget!.Value;
        await Server.WaitPost(() => Server.System<PowerReceiverSystem>().SetNeedsPower(owner, rejectedByServer));
        var item = await PlaceInHands("SheetSteel", 20);
        var source = ToServer(item);
        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var target = CTarget!.Value;
            var appearance = Client.System<AppearanceSystem>();
            Assert.That(CGameTiming.ApplyingState, Is.False);
            // Exercise the same public path as predicted InteractUsing, without delivering the action
            // to the server yet. The server-only power check can still reject this local success.
            Assert.That(Client.System<Content.Client.Materials.MaterialStorageSystem>()
                .TryInsertMaterialEntity(CPlayer, ToClient(item), target), Is.True);
            var sprite = CEntMan.GetComponent<SpriteComponent>(target);
            appearance.OnChangeData(target, sprite);
            Assert.That(CEntMan.HasComponent<InsertingMaterialStorageComponent>(target), Is.False,
                "Local prediction must not start the machine's insertion state.");
            Assert.That(appearance.TryGetData<bool>(target, MaterialStorageVisuals.Inserting, out var inserting), Is.True);
            Assert.That(inserting, Is.False);
            AssertMachineLayerVisible(false);
        });

        await Server.WaitAssertion(() => Assert.That(Server.System<MaterialStorageSystem>()
            .TryInsertMaterialEntity(SPlayer, source, owner), Is.EqualTo(!rejectedByServer)));
        await Server.WaitRunTicks(1);
        await RunUntilSynced();
        await Client.WaitAssertion(() => AssertMachineLayerVisible(!rejectedByServer));
        if (rejectedByServer)
        {
            await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<InsertingMaterialStorageComponent>(CTarget!.Value), Is.False));
            return;
        }

        var confirmedEnd = TimeSpan.Zero;
        await Client.WaitPost(() => confirmedEnd = CEntMan.GetComponent<InsertingMaterialStorageComponent>(CTarget!.Value).EndTime);
        var second = await PlaceInHands("SheetSteel", 10);
        var secondSource = ToServer(second);
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<Content.Client.Materials.MaterialStorageSystem>()
                .TryInsertMaterialEntity(CPlayer, ToClient(second), CTarget!.Value), Is.True);
            Assert.That(CEntMan.GetComponent<InsertingMaterialStorageComponent>(CTarget.Value).EndTime, Is.EqualTo(confirmedEnd),
                "A rapid local retry must not extend an earlier confirmed animation.");
        });
        await Server.WaitAssertion(() => Assert.That(Server.System<MaterialStorageSystem>()
            .TryInsertMaterialEntity(SPlayer, secondSource, owner), Is.True));
        await Server.WaitRunTicks(1);
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<InsertingMaterialStorageComponent>(CTarget!.Value).EndTime, Is.GreaterThan(confirmedEnd));
            AssertMachineLayerVisible(true);
        });

        var expiryTicks = 0;
        await Server.WaitPost(() => expiryTicks = (int)Math.Ceiling(
            (SEntMan.GetComponent<InsertingMaterialStorageComponent>(owner).EndTime -
                Server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(0.1)) /
            Server.ResolveDependency<IGameTiming>().TickPeriod));
        await RunTicks(expiryTicks);
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<InsertingMaterialStorageComponent>(CTarget!.Value), Is.False);
            AssertMachineLayerVisible(false);
        });
    }

    private void AssertMachineLayerVisible(bool visible)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(CTarget!.Value);
        Assert.That(Client.System<SpriteSystem>().LayerMapTryGet((CTarget.Value, sprite),
            Content.Client.Materials.MaterialStorageVisualLayers.Inserting, out var layer, false), Is.True);
        Assert.That(sprite[layer].Visible, Is.EqualTo(visible));
    }

    [TestCase("Protolathe", "SheetSteel", false, true)]
    [TestCase("CloningPod", "MaterialBiomass", false, true)]
    [TestCase("CloningPod", "SheetSteel", true, true)]
    [TestCase("Protolathe", "SheetSteel", false, false)]
    public async Task ConsumedMaterialsKeepTheirVisualAfterSourceDeletion(string receiver, string product, bool rejected, bool animations)
    {
        await SetTile(Plating, grid: MapData.Grid);
        var target = await SpawnTarget(receiver);
        await Server.WaitPost(() => Server.System<PowerReceiverSystem>().SetNeedsPower(STarget!.Value, false));
        var item = await PlaceInHands(product, 20);
        var source = ToServer(item);
        string? sourcePrototype = null;
        await Server.WaitPost(() => sourcePrototype = Meta(source).EntityPrototype?.ID);
        await RunUntilSynced();
        var expected = new List<(bool Visible, string? State, Color Color)>();
        await Client.WaitPost(() =>
        {
            var uid = ToClient(item);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            Client.System<AppearanceSystem>().OnChangeData(uid, sprite);
            expected.AddRange(sprite.AllLayers.Select(l => (l.Visible, l.RsiState.ToString(), l.Color)));
        });
        var messages = 0;
        var dummies = 0;
        void OnInitialized(Entity<MetaDataComponent> ent)
        {
            if (ent.Comp.EntityPrototype?.ID == sourcePrototype)
                dummies++;
        }
        var samples = new List<List<(bool Visible, string? State, Color Color)>>();
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is not ConsumedMaterialAnimationEvent ev || ev.Receiver != target)
                return;
            messages++;
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent, SpriteComponent>();
            while (query.MoveNext(out _, out _, out var sprite))
                samples.Add(sprite.AllLayers.Select(l => (l.Visible, l.RsiState.ToString(), l.Color)).ToList());
        }
        var accepted = false;
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var previous = true;
        await Client.WaitPost(() =>
        {
            previous = cfg.GetCVar(ArcaneCVars.ItemAnimations);
            cfg.SetCVar(ArcaneCVars.ItemAnimations, animations);
            network.ReceivedSystemMessage += OnMessage;
            CEntMan.EntityInitialized += OnInitialized;
        });
        try
        {
            // Server API consumes and queues deletion in one tick, without client prediction.
            await Server.WaitPost(() => accepted = Server.System<MaterialStorageSystem>().TryInsertMaterialEntity(SPlayer, source, STarget!.Value));
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(source), Is.EqualTo(!rejected)));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                network.ReceivedSystemMessage -= OnMessage;
                CEntMan.EntityInitialized -= OnInitialized;
                cfg.SetCVar(ArcaneCVars.ItemAnimations, previous);
            });
        }
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.EqualTo(!rejected));
            Assert.That(messages, Is.EqualTo(rejected ? 0 : 1));
            Assert.That(samples, Has.Count.EqualTo(rejected || !animations ? 0 : 1));
            Assert.That(dummies, Is.EqualTo(rejected || !animations ? 0 : 1));
            if (!rejected && animations && samples.Count == 1)
                Assert.That(samples[0], Is.EqualTo(expected), "The consumed stack must retain its complete visible layers.");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MasterSiloAndFeederPresentTheOriginalReceiverExactlyOnce(bool feeder)
    {
        await SetTile(Plating, grid: MapData.Grid);
        var target = await SpawnTarget(feeder ? "Protolathe" : "MachineMasterMaterialSilo");
        var master = feeder ? await Spawn("MachineMasterMaterialSilo", TargetCoords) : target;
        var destination = await Spawn("Protolathe", TargetCoords);
        await Server.WaitPost(() =>
        {
            var power = Server.System<PowerReceiverSystem>();
            foreach (var net in new[] { target, master, destination }.Distinct())
                power.SetNeedsPower(ToServer(net), false);
            SEntMan.EnsureComponent<MasterSiloClientComponent>(ToServer(destination));
            if (feeder)
                SEntMan.EnsureComponent<MasterSiloFeederComponent>(STarget!.Value);
        });
        await RunTicks(1);
        var item = await PlaceInHands("SheetSteel");
        var source = ToServer(item);
        await RunUntilSynced();
        var receivers = new List<NetEntity>();
        var clones = 0;
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is not ConsumedMaterialAnimationEvent ev)
                return;
            receivers.Add(ev.Receiver);
            var query = CEntMan.EntityQueryEnumerator<EntityPickupAnimationComponent>();
            while (query.MoveNext(out _, out _))
                clones++;
        }
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await Interact();
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }
        Assert.That(receivers, Is.EqualTo(new[] { target }), "A feeder must animate toward the clicked machine, not the remote silo.");
        Assert.That(clones, Is.EqualTo(1));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(source), Is.True);
            Assert.That(Server.System<MaterialStorageSystem>().GetMaterialAmount(ToServer(destination), "Steel"), Is.GreaterThan(0));
        });
    }
}
// Arcane-End
