// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.AlertLevel;
using Content.Shared.GameTicking.Components;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Shared.Areas;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Arcane.Server.Greenshift;

public sealed partial class GreenshiftSecurityRuleSystem : EntitySystem
{
    [Dependency] private AlertLevelSystem _alerts = default!;
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ServerStationSystem _stations = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundstartMapInitializedEvent>(OnRoundstartMapInitialized);
    }

    private void OnRoundstartMapInitialized(ref RoundstartMapInitializedEvent args)
    {
        var rules = EntityQueryEnumerator<GreenshiftSecurityRuleComponent, ActiveGameRuleComponent>();
        if (!rules.MoveNext(out _, out var rule, out _))
            return;

        var map = args.Map;
        var stations = _stations.GetStations();
        var targetStations = new HashSet<EntityUid>();
        foreach (var station in stations)
        {
            if (!station.Comp.Grids.Any(grid => Transform(grid).MapID == map))
                continue;

            targetStations.Add(station);
            _alerts.SetConsoleAlertLevels(station.Owner, rule.ConsoleAlertLevels);
        }

        if (targetStations.Count == 0)
            return;

        var changes = new Dictionary<EntityUid, LayoutChange>();
        var classifications = new Dictionary<EntProtoId, LayoutChange?>();
        Collect<ItemComponent>(map, rule, targetStations, classifications, changes);
        Collect<EntityStorageComponent>(map, rule, targetStations, classifications, changes);

        // Replacing a loaded weapon or safe also consumes the contents of its old containers.
        var roots = new List<EntityUid>(changes.Count);
        foreach (var uid in changes.Keys)
        {
            var current = uid;
            var replacedParent = false;
            while (_containers.TryGetContainingContainer(current, out var parent))
            {
                if (changes.ContainsKey(parent.Owner))
                {
                    replacedParent = true;
                    break;
                }

                current = parent.Owner;
            }

            if (!replacedParent)
                roots.Add(uid);
        }

        foreach (var uid in roots)
            Apply(uid, changes[uid]);
    }

    private void Collect<T>(
        MapId map,
        GreenshiftSecurityRuleComponent rule,
        HashSet<EntityUid> targetStations,
        Dictionary<EntProtoId, LayoutChange?> classifications,
        Dictionary<EntityUid, LayoutChange> changes) where T : IComponent
    {
        var candidates = EntityQueryEnumerator<T, MetaDataComponent, TransformComponent>();
        while (candidates.MoveNext(out var uid, out _, out var meta, out var transform))
        {
            if (transform.MapID != map || meta.EntityPrototype is not { } prototype)
                continue;

            var id = new EntProtoId(prototype.ID);
            if (!classifications.TryGetValue(id, out var change))
                classifications[id] = change = Classify(prototype, rule);

            if (change is not { } selected)
                continue;

            var root = uid;
            while (_containers.TryGetContainingContainer(root, out var parent))
                root = parent.Owner;

            if (_stations.GetOwningStation(root) is not { } owner ||
                !targetStations.Contains(owner) ||
                _areas.GetArea(root) is not { } area ||
                _areas.GetAreaDepartment(area) != rule.Department)
            {
                continue;
            }

            changes.TryAdd(uid, selected);
        }
    }

    private LayoutChange? Classify(EntityPrototype prototype, GreenshiftSecurityRuleComponent rule)
    {
        var id = new EntProtoId(prototype.ID);
        if (rule.TrainingReplacements.TryGetValue(id, out var training))
            return new LayoutChange(training);

        var restricted = false;
        foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID, includeSelf: true))
        {
            var parentId = new EntProtoId(parent);
            if (parentId == rule.SafeParent)
                return new LayoutChange(rule.EmptySafe, true);

            if (rule.PreservedParents.Contains(parentId))
                return null;

            restricted |= rule.RestrictedParents.Contains(parentId);
        }

        if (restricted ||
            prototype.HasComp<ItemComponent>(_factory) &&
            (prototype.HasComp<GunComponent>(_factory) ||
             prototype.HasComp<CartridgeAmmoComponent>(_factory) ||
             prototype.HasComp<BallisticAmmoProviderComponent>(_factory)))
        {
            return new LayoutChange(null);
        }

        return null;
    }

    private void Apply(EntityUid uid, LayoutChange change)
    {
        if (Deleted(uid))
            return;

        if (change.Safe && TryComp<EntityStorageComponent>(uid, out var safe))
        {
            foreach (var item in safe.Contents.ContainedEntities.ToArray())
                Del(item);

            // The mapped safe may already use the correct prototype.
            if (MetaData(uid).EntityPrototype?.ID == change.Replacement?.Id)
                return;
        }

        if (change.Replacement is not { } replacement)
        {
            Del(uid);
            return;
        }

        var transform = Transform(uid);
        var coordinates = transform.Coordinates;
        var rotation = transform.LocalRotation;
        var anchored = transform.Anchored;
        _containers.TryGetContainingContainer(uid, out var container);

        ComponentRegistry? overrides = null;
        if (change.Safe && TryComp<AccessReaderComponent>(uid, out var reader))
        {
            overrides = new ComponentRegistry
            {
                [_factory.GetComponentName<AccessReaderComponent>()] = new(reader),
            };
        }

        Del(uid);

        if (container != null)
        {
            if (TryComp<StorageComponent>(container.Owner, out var storage) && container.ID == StorageComponent.ContainerId)
            {
                var item = Spawn(replacement);
                if (!_storage.Insert(container.Owner, item, out _, storageComp: storage, playSound: false, playVisual: false))
                    Del(item);
            }
            else
            {
                TrySpawnInContainer(replacement, container.Owner, container.ID, out _, overrides: overrides);
            }

            return;
        }

        var spawned = SpawnAttachedTo(replacement, coordinates, overrides, rotation);
        if (change.Safe && Transform(spawned).Anchored != anchored)
        {
            if (anchored)
                _transform.AnchorEntity(spawned);
            else
                _transform.Unanchor(spawned);
        }
    }

    private readonly record struct LayoutChange(EntProtoId? Replacement, bool Safe = false);
}
