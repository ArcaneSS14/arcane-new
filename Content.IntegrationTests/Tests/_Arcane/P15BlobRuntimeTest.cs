// Arcane-Start
#nullable enable
using System.Linq;
using Content.Arcane.Common.Blob;
using Content.Arcane.Server.Blob;
using Content.Goobstation.Server.Blob;
using Content.Goobstation.Shared.Blob;
using Content.Goobstation.Shared.Blob.Components;
using Content.Goobstation.Shared.GameTicking.Rules;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Targeting;
using Content.Server.Station.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Station;
using Content.Shared.Trigger.Components.Effects;
using Content.Trauma.Common.Interaction;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class P15BlobRuntimeTest : InteractionTest
{
    private static readonly EntProtoId CorePrototype = "CoreBlobTile";
    private static readonly EntProtoId Observer = "MobObserverBlob";
    private static readonly EntProtoId HallwayArea = "AreaHallway";
    private static readonly EntProtoId TestStationPrototype = "TestStation";
    private static readonly ProtoId<BlobTilePrototype> FactoryTile = "Factory";
    private static readonly ProtoId<BlobTilePrototype> Node = "Node";
    private static readonly ProtoId<BlobChemPrototype> Chain = "ChainCoating";
    private static readonly ProtoId<BlobChemPrototype> Sinewy = "SinewyTendons";
    private static readonly ProtoId<BlobChemPrototype> Corrosive = "CorrosiveSlime";
    private static readonly ProtoId<BlobChemPrototype> Cryogenic = "CryogenicPoison";
    private static readonly ProtoId<BlobChemPrototype> Explosive = "ExplosiveLattice";
    private static readonly ProtoId<DamageModifierSetPrototype> ChainTile = "ChainCoatingBlob";
    private static readonly ProtoId<DamageModifierSetPrototype> ChainNaut = "BlobBlobbernautChainCoating";
    private static readonly ProtoId<DamageModifierSetPrototype> DefaultNaut = "BlobBlobbernaut";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    private EntityCoordinates Center => MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));

    [Test]
    public async Task VictoryConvertsOnlyEligibleOccupantsAndPreservesMinds()
    {
        var east = Center.Offset(Vector2.UnitX);
        await SetTile(Plating, SEntMan.GetNetCoordinates(east), MapData.Grid);
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var transforms = SEntMan.System<SharedTransformSystem>();
            var otherGrid = maps.CreateGridEntity(MapData.MapId);
            transforms.SetCoordinates(otherGrid, new EntityCoordinates(MapData.MapUid, new Vector2(30f, 0f)));
            maps.SetTile(otherGrid, Vector2i.Zero, new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            var otherTile = new EntityCoordinates(otherGrid, new Vector2(0.5f, 0.5f));
            SSpawnAtPosition(HallwayArea, Center);
            SSpawnAtPosition(HallwayArea, otherTile);

            var stations = SEntMan.System<ServerStationSystem>();
            var station = stations.InitializeNewStation(new StationConfig
            {
                StationPrototype = TestStationPrototype,
                StationComponentOverrides = new(),
            }, new[] { MapData.Grid.Owner });
            stations.AddGridToStation(station, otherGrid);

            var core = CreateCore();
            SEntMan.System<BlobCoreSystem>().ChangeChem(core.AsNullable(), Sinewy);

            EntProtoId human = "MobHuman";
            EntProtoId helmetPrototype = "ClothingHeadHelmetBasic";
            var target = SEntMan.SpawnAttachedTo(human, Center);
            var unmarked = SEntMan.SpawnAttachedTo(human, east);
            var ally = SEntMan.SpawnAttachedTo(human, Center);
            var corpse = SEntMan.SpawnAttachedTo(human, Center);
            var foreign = SEntMan.SpawnAttachedTo(human, otherTile);
            SEntMan.System<NpcFactionSystem>().AddFaction(ally, ServerZombieBlobSystem.BlobFaction);
            SEntMan.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);

            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "blob victory target");
            minds.TransferTo(mind, target, createGhost: false);

            var inventory = SEntMan.System<InventorySystem>();
            var helmet = SEntMan.SpawnAttachedTo(helmetPrototype, Center);
            Assert.That(inventory.TryEquip(target, helmet, "head", force: true), Is.True);

            var capture = SEntMan.System<BlobVictoryCaptureSystem>();
            var countBefore = SEntMan.EntityQuery<BlobPodComponent>().Count();
            capture.ConvertStationOccupants(MapData.Grid, core);

            Assert.That(inventory.TryGetSlotEntity(target, "head", out var equipped), Is.True);
            Assert.That(equipped, Is.Not.EqualTo(helmet));
            var pod = equipped!.Value;
            Assert.That(SEntMan.GetComponent<BlobPodComponent>(pod).Core, Is.EqualTo(core.Owner));
            Assert.That(SEntMan.GetComponent<BlobPodComponent>(pod).ZombifiedEntityUid, Is.EqualTo(target));
            Assert.That(SEntMan.GetComponent<ZombieBlobComponent>(target).BlobPodUid, Is.EqualTo(pod));
            Assert.That(minds.TryGetMind(target, out var currentMind, out _) && currentMind == mind.Owner, Is.True);
            Assert.That(SEntMan.GetComponent<SmokeOnTriggerComponent>(pod).Solution.GetTotalPrototypeQuantity("Ipecac"),
                Is.EqualTo(Content.Shared.FixedPoint.FixedPoint2.New(15)));
            foreach (var excluded in new[] { unmarked, ally, corpse, foreign })
                Assert.That(SEntMan.HasComponent<ZombieBlobComponent>(excluded), Is.False);
            Assert.That(SEntMan.EntityQuery<BlobPodComponent>().Count(), Is.EqualTo(countBefore + 1));

            capture.ConvertStationOccupants(MapData.Grid, core);
            Assert.That(inventory.TryGetSlotEntity(target, "head", out var equippedAgain) && equippedAgain == pod, Is.True);
            Assert.That(SEntMan.EntityQuery<BlobPodComponent>().Count(), Is.EqualTo(countBefore + 1));
        });
    }

    [Test]
    public async Task FactoryAppliesNewChemistryToBlobbernautAndRespectsPodLimitAcrossSwitches()
    {
        var east = Center.Offset(Vector2.UnitX);
        await SetTile(Plating, SEntMan.GetNetCoordinates(east), MapData.Grid);
        await Server.WaitAssertion(() =>
        {
            var core = CreateCore();
            var system = SEntMan.System<BlobCoreSystem>();
            var node = SEntMan.GetComponent<BlobNodeComponent>(core);
            system.ChangeChem(core.AsNullable(), Chain);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(core).DamageModifierSetId, Is.EqualTo(ChainTile));
            Assert.That(node.NextPulse, Is.EqualTo(Server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(6)));

            var id = system.TransformBlobTile(null, core.AsNullable(), (core.Owner, node), FactoryTile, east, doEffects: false);
            Assert.That(id, Is.Not.Null);
            var factory = SEntMan.GetComponent<BlobFactoryComponent>(id!.Value);
            Assert.That(SEntMan.System<BlobFactorySystem>().ProduceBlobbernaut((id.Value, factory)), Is.True);
            var naut = SEntMan.GetComponent<DamageableComponent>(factory.Blobbernaut!.Value);
            Assert.That(naut.DamageModifierSetId, Is.EqualTo(ChainNaut));

            system.ChangeChem(core.AsNullable(), Sinewy);
            Assert.That(naut.DamageModifierSetId, Is.EqualTo(DefaultNaut));
            Assert.That(node.NextPulse, Is.EqualTo(Server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(2.5)));
            var nodes = SEntMan.System<BlobNodeSystem>();
            var pulsesPastLimit = (factory.AccumulateToSpawn + 1) * 6;
            for (var i = 0; i < pulsesPastLimit; i++)
                nodes.PulseNode((core.Owner, node), core, SProtoMan.Index(Sinewy));

            Assert.That(factory.BlobPods, Has.Count.EqualTo(5));
            var smoke = SEntMan.GetComponent<SmokeOnTriggerComponent>(factory.BlobPods[0]).Solution;
            Assert.That(smoke.GetTotalPrototypeQuantity("Ipecac"), Is.EqualTo(Content.Shared.FixedPoint.FixedPoint2.New(15)));
            Assert.That(smoke.GetTotalPrototypeQuantity("Profanol"), Is.EqualTo(Content.Shared.FixedPoint.FixedPoint2.New(15)));
            system.ChangeChem(core.AsNullable(), Corrosive);
            Assert.That(system.GetTileCost(core.Comp, Node), Is.EqualTo(100));
            SEntMan.DeleteEntity(factory.BlobPods[^1]);
            for (var i = 0; i <= factory.AccumulateToSpawn; i++)
                nodes.PulseNode((core.Owner, node), core, SProtoMan.Index(Corrosive));
            Assert.That(factory.BlobPods, Has.Count.EqualTo(4));

            system.ChangeChem(core.AsNullable(), Chain);
            Assert.That(naut.DamageModifierSetId, Is.EqualTo(ChainNaut));
            var nativeResistance = SEntMan.GetComponent<ExplosionResistanceComponent>(core).DamageCoefficient;
            system.ChangeChem(core.AsNullable(), Explosive);
            Assert.That(SEntMan.GetComponent<ExplosionResistanceComponent>(core).DamageCoefficient, Is.Zero);
            system.ChangeChem(core.AsNullable(), Chain);
            Assert.That(SEntMan.GetComponent<ExplosionResistanceComponent>(core).DamageCoefficient, Is.EqualTo(nativeResistance));
            system.ChangeChem(core.AsNullable(), Cryogenic);
            Assert.That(naut.DamageModifierSetId, Is.EqualTo(SProtoMan.Index(Cryogenic).DamageModifiers));
        });
    }

    [Test]
    public async Task CaptureUsesSharedUniqueStationCellsAndExcludesOtherGrids()
    {
        Assert.That(BlobVictoryCaptureSystem.GetContinuousStage(BlobStage.Critical, BlobStage.Begin, hasCore: true), Is.EqualTo(BlobStage.Critical));
        Assert.That(BlobVictoryCaptureSystem.GetContinuousStage(BlobStage.Critical, BlobStage.Default, hasCore: false), Is.EqualTo(BlobStage.Default));

        var warning = new BlobVictoryCaptureSystem.CaptureWarning();
        var firstUid = new EntityUid(1);
        var secondUid = new EntityUid(2);
        var defeat = new BlobVictoryCaptureSystem.OutbreakDefeatState();
        defeat.BindRule(firstUid);
        Assert.That(defeat.Sample(hasLiveCore: false), Is.Null, "A waiting carrier is not a defeated outbreak.");
        Assert.That(defeat.Rule, Is.EqualTo(firstUid));
        defeat.ObserveCore();
        defeat.MarkDestroyed();
        Assert.That(defeat.Sample(hasLiveCore: true), Is.Null, "Another live core, including an offgrid core, prevents defeat.");
        defeat.MarkDestroyed();
        Assert.That(defeat.Sample(hasLiveCore: false), Is.EqualTo(firstUid));
        Assert.That(defeat.Sample(hasLiveCore: false), Is.Null, "Defeat must be requested only once.");
        defeat.BindRule(secondUid);
        defeat.ObserveCore();
        Assert.That(defeat.Sample(hasLiveCore: false), Is.Null, "Administrative deletion alone is not destruction.");
        defeat.BindRule(secondUid);
        defeat.ObserveCore();
        defeat.MarkDestroyed();
        defeat.BindRule(firstUid);
        Assert.That(defeat.Sample(hasLiveCore: false), Is.EqualTo(secondUid), "A new coordinator must not inherit the old defeat request.");

        var originalCores = new HashSet<EntityUid> { firstUid, secondUid };
        var remainingCore = new HashSet<EntityUid> { secondUid };
        var duration = TimeSpan.FromSeconds(45);

        warning.Start(TimeSpan.Zero, duration, originalCores);
        Assert.That(warning.Check(TimeSpan.FromSeconds(44), originalCores, criticalMass: false), Is.EqualTo(BlobVictoryCaptureSystem.WarningResult.Waiting));
        Assert.That(warning.Check(duration, originalCores, criticalMass: false), Is.EqualTo(BlobVictoryCaptureSystem.WarningResult.Ready));

        warning.Start(TimeSpan.Zero, duration, originalCores);
        Assert.That(warning.Check(TimeSpan.FromSeconds(44), remainingCore, criticalMass: false), Is.EqualTo(BlobVictoryCaptureSystem.WarningResult.Cancelled));
        Assert.That(warning.Deadline, Is.Null);
        warning.Start(TimeSpan.Zero, duration, originalCores);
        Assert.That(warning.Check(duration, remainingCore, criticalMass: true), Is.EqualTo(BlobVictoryCaptureSystem.WarningResult.Ready));
        warning.Start(TimeSpan.Zero, duration, originalCores);
        Assert.That(warning.Check(duration, new HashSet<EntityUid> { new EntityUid(3) }, criticalMass: true), Is.EqualTo(BlobVictoryCaptureSystem.WarningResult.Cancelled));
        Assert.That(warning.Deadline, Is.Null);

        var east = Center.Offset(Vector2.UnitX);
        var north = Center.Offset(Vector2.UnitY);
        var west = Center.Offset(-Vector2.UnitX);
        await SetTile(Plating, SEntMan.GetNetCoordinates(east), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(north), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(west), MapData.Grid);

        await Server.WaitAssertion(() =>
        {
            SSpawnAtPosition(HallwayArea, Center);
            SSpawnAtPosition(HallwayArea, east);
            SSpawnAtPosition(HallwayArea, west);
            var maps = SEntMan.System<SharedMapSystem>();
            var transforms = SEntMan.System<SharedTransformSystem>();
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var secondary = maps.CreateGridEntity(MapData.MapId);
            transforms.SetCoordinates(secondary, new EntityCoordinates(MapData.MapUid, new Vector2(20f, 0f)));
            maps.SetTile(secondary, Vector2i.Zero, plating);
            var secondaryTile = new EntityCoordinates(secondary, new Vector2(0.5f, 0.5f));
            SSpawnAtPosition(HallwayArea, secondaryTile);

            var stationSystem = SEntMan.System<ServerStationSystem>();
            var station = stationSystem.InitializeNewStation(new StationConfig
            {
                StationPrototype = TestStationPrototype,
                StationComponentOverrides = new(),
            }, new[] { MapData.Grid.Owner, secondary.Owner });

            var first = CreateCore();
            var second = CreateCore(east);
            var rules = SEntMan.System<BlobVictoryCaptureSystem>();
            var system = SEntMan.System<BlobCoreSystem>();
            Assert.That(rules.TryGetCaptureTarget(first, out var grid, out var target), Is.True);
            Assert.That(grid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(target, Is.EqualTo(200));
            Assert.That(rules.TryGetCaptureTarget(second, out var secondGrid, out var secondTarget), Is.True);
            Assert.That(secondGrid, Is.EqualTo(grid));
            Assert.That(secondTarget, Is.EqualTo(target));

            var extra = system.TransformBlobTile(null, first.AsNullable(), null, BlobCoreActionSystem.GrowthTile, west, doEffects: false);
            var duplicate = system.TransformBlobTile(null, second.AsNullable(), null, BlobCoreActionSystem.GrowthTile, west, doEffects: false);
            var unmarked = system.TransformBlobTile(null, second.AsNullable(), null, BlobCoreActionSystem.GrowthTile, north, doEffects: false);
            Assert.That(extra, Is.Not.Null);
            Assert.That(duplicate, Is.Not.Null);
            Assert.That(unmarked, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<TransformComponent>(extra!.Value).Anchored, Is.True);
            Assert.That(SEntMan.GetComponent<TransformComponent>(duplicate!.Value).Anchored, Is.True);
            rules.RefreshCaptureCounts();
            Assert.That(rules.GetCapturedTileCount(grid), Is.EqualTo(3));

            // Membership alone is not enough: a docked auxiliary grid is not capturable.
            var auxiliary = maps.CreateGridEntity(MapData.MapId);
            transforms.SetCoordinates(auxiliary, new EntityCoordinates(MapData.MapUid, new Vector2(30f, 0f)));
            maps.SetTile(auxiliary, Vector2i.Zero, plating);
            stationSystem.AddGridToStation(station, auxiliary);
            var auxiliaryTile = new EntityCoordinates(auxiliary, new Vector2(0.5f, 0.5f));
            SSpawnAtPosition(HallwayArea, auxiliaryTile);
            var auxiliaryCore = CreateCore(auxiliaryTile);
            Assert.That(rules.TryGetCaptureTarget(auxiliaryCore, out _, out _), Is.False);
            Assert.That(rules.GetCaptureProgress(auxiliaryCore, out var pendingTarget), Is.Zero);
            Assert.That(pendingTarget, Is.Zero);
            var auxiliaryEast = auxiliaryTile.Offset(Vector2.UnitX);
            maps.SetTile(auxiliary, new Vector2i(1, 0), plating);
            SSpawnAtPosition(HallwayArea, auxiliaryEast);
            var offGrid = system.TransformBlobTile(null, first.AsNullable(), null, BlobCoreActionSystem.GrowthTile, auxiliaryEast, doEffects: false);
            Assert.That(offGrid, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<TransformComponent>(offGrid!.Value).GridUid, Is.EqualTo(auxiliary.Owner));
            rules.RefreshCaptureCounts();
            Assert.That(rules.GetCapturedTileCount(grid), Is.EqualTo(3));
            Assert.That(rules.GetCaptureProgress(first, out var firstGoal), Is.EqualTo(3f / target));
            Assert.That(firstGoal, Is.EqualTo(target));
            var objective = new BlobCaptureProgressQueryEvent(second.Owner);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref objective);
            Assert.That(objective.Target, Is.EqualTo(target));
            Assert.That(objective.Progress, Is.EqualTo(3f / target));

            // Objective requests use the cached count, then the next sample excludes queued replacement/death.
            SEntMan.QueueDeleteEntity(extra!.Value);
            SEntMan.QueueDeleteEntity(duplicate!.Value);
            Assert.That(rules.GetCaptureProgress(second, out _), Is.EqualTo(3f / target));
            rules.RefreshCaptureCounts();
            Assert.That(rules.GetCapturedTileCount(grid), Is.EqualTo(2));
            SEntMan.QueueDeleteEntity(first);
            rules.RefreshCaptureCounts();
            Assert.That(rules.GetCapturedTileCount(grid), Is.EqualTo(1));

            // Relocating a core to a second owned grid moves its objective rather than combining the grids.
            transforms.SetCoordinates(second, secondaryTile);
            if (!SEntMan.GetComponent<TransformComponent>(second).Anchored)
                transforms.AnchorEntity(second);
            Assert.That(rules.TryGetCaptureTarget(second, out var movedGrid, out var movedTarget), Is.True);
            Assert.That(movedGrid, Is.EqualTo(secondary.Owner));
            rules.RefreshCaptureCounts();
            Assert.That(rules.GetCapturedTileCount(grid), Is.Zero);
            Assert.That(rules.GetCapturedTileCount(movedGrid), Is.EqualTo(1));
            Assert.That(rules.GetCaptureProgress(second, out var movedGoal), Is.EqualTo(1f / movedTarget));
            Assert.That(movedGoal, Is.EqualTo(movedTarget));

            SEntMan.QueueDeleteEntity(secondary.Owner);
            Assert.That(rules.TryGetCaptureTarget(second, out _, out _), Is.False);
            Assert.That(rules.GetCaptureProgress(second, out var deletedGridTarget), Is.Zero);
            Assert.That(deletedGridTarget, Is.Zero);
        });
    }

    private Entity<BlobCoreComponent> CreateCore(EntityCoordinates? coords = null)
    {
        var position = coords ?? Center;
        var uid = SEntMan.SpawnAttachedTo(CorePrototype, position);
        var core = SEntMan.GetComponent<BlobCoreComponent>(uid);
        var observer = SEntMan.SpawnAttachedTo(Observer, position);
        core.Observer = observer;
        SEntMan.GetComponent<BlobObserverComponent>(observer).Core = uid;
        return (uid, core);
    }

    private void Interact(Entity<BlobCoreComponent> core, EntityCoordinates target, EntityUid? entity = null)
    {
        core.Comp.NextAction = TimeSpan.Zero;
        var observer = core.Comp.Observer!.Value;
        var attempt = new UserInteractAttemptEvent(observer, entity, target, CanReach: true);
        SEntMan.EventBus.RaiseLocalEvent(observer, ref attempt);
    }
}
// Arcane-End
