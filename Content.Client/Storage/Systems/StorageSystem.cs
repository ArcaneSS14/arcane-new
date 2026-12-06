using System.Linq;
using System.Numerics;
using Content.Client.Animations;
using Content.Shared.Hands;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.Player;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client.Storage.Systems;

public sealed partial class StorageSystem : SharedStorageSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private EntityPickupAnimationSystem _entityPickupAnimation = default!;

    private Dictionary<EntityUid, ItemStorageLocation> _oldStoredItems = new();

    private List<(StorageBoundUserInterface Bui, bool Value)> _queuedBuis = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StorageComponent, ComponentHandleState>(OnStorageHandleState);
        SubscribeNetworkEvent<PickupAnimationEvent>(HandlePickupAnimation);
        SubscribeAllEvent<AnimateInsertingEntitiesEvent>(HandleAnimatingInsertingEntities);
    }

    private void OnStorageHandleState(EntityUid uid, StorageComponent component, ref ComponentHandleState args)
    {
        if (args.Current is not StorageComponentState state)
            return;

        component.Grid.Clear();
        component.Grid.AddRange(state.Grid);
        component.MaxItemSize = state.MaxItemSize;
        component.Whitelist = state.Whitelist;
        component.Blacklist = state.Blacklist;
        component.StorageInsertSound = state.StorageInsertSound;
        component.StorageRemoveSound = state.StorageRemoveSound;
        component.StorageOpenSound = state.StorageOpenSound;
        component.StorageCloseSound = state.StorageCloseSound;
        component.DefaultStorageOrientation = state.DefaultStorageOrientation;

        _oldStoredItems.Clear();

        foreach (var item in component.StoredItems)
        {
            _oldStoredItems.Add(item.Key, item.Value);
        }

        component.StoredItems.Clear();

        foreach (var (nent, location) in state.StoredItems)
        {
            var ent = EnsureEntity<StorageComponent>(nent, uid);
            component.StoredItems[ent] = location;
        }

        component.SavedLocations.Clear();

        foreach (var loc in state.SavedLocations)
        {
            component.SavedLocations[loc.Key] = new(loc.Value);
        }

        UpdateOccupied((uid, component));

        var uiDirty = !component.StoredItems.SequenceEqual(_oldStoredItems);

        if (uiDirty && UI.TryGetOpenUi<StorageBoundUserInterface>(uid, StorageComponent.StorageUiKey.Key, out var storageBui))
        {
            storageBui.Refresh();
            // Make sure nesting still updated.
            var player = _player.LocalEntity;

            if (NestedStorage && player != null && TryGetContainingStorage(uid, out var parentStorage) &&
                UI.TryGetOpenUi<StorageBoundUserInterface>(parentStorage.Value.Owner, StorageComponent.StorageUiKey.Key, out var containerBui))
            {
                _queuedBuis.Add((containerBui, false));
            }
        }
    }

    public override void UpdateUI(Entity<StorageComponent?> entity)
    {
        if (UI.TryGetOpenUi<StorageBoundUserInterface>(entity.Owner, StorageComponent.StorageUiKey.Key, out var sBui))
        {
            sBui.Refresh();
        }
    }

    protected override void HideStorageWindow(EntityUid uid, EntityUid actor)
    {
        if (UI.TryGetOpenUi<StorageBoundUserInterface>(uid, StorageComponent.StorageUiKey.Key, out var storageBui))
        {
            _queuedBuis.Add((storageBui, false));
        }
    }

    protected override void ShowStorageWindow(EntityUid uid, EntityUid actor)
    {
        if (UI.TryGetOpenUi<StorageBoundUserInterface>(uid, StorageComponent.StorageUiKey.Key, out var storageBui))
        {
            _queuedBuis.Add((storageBui, true));
        }
    }

    /// <inheritdoc />
    public override void PlayPickupAnimation(EntityUid uid, EntityCoordinates initialCoordinates, EntityCoordinates finalCoordinates,
        Angle initialRotation, EntityUid? user = null, EntityUid? storage = null, bool fromInventory = false, int? visualStackCount = null) // Arcane-Edit: pickup contract > source context and transferred stack count
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        PickupAnimation(uid, initialCoordinates, finalCoordinates, initialRotation, storage, fromInventory, visualStackCount); // Arcane-Edit: pickup arguments > source context and transferred stack count
    }

    private void HandlePickupAnimation(PickupAnimationEvent msg)
    {
        PickupAnimation(GetEntity(msg.ItemUid), GetCoordinates(msg.InitialPosition), GetCoordinates(msg.FinalPosition), msg.InitialAngle, GetEntity(msg.Storage), msg.FromInventory, msg.VisualStackCount); // Arcane-Edit: pickup arguments > source context and transferred stack count
    }

    public void PickupAnimation(EntityUid item, EntityCoordinates initialCoords, EntityCoordinates finalCoords, Angle initialAngle, EntityUid? storage = null, bool fromInventory = false, int? visualStackCount = null) // Arcane-Edit: pickup contract > source context and transferred stack count
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (!Exists(initialCoords.EntityId) || !Exists(finalCoords.EntityId)) // Arcane-Edit: reject same-cell flights > let the animation profile decide
        {
            return;
        }

        var finalMapPos = TransformSystem.ToMapCoordinates(finalCoords).Position;
        var finalPos = Vector2.Transform(finalMapPos, TransformSystem.GetInvWorldMatrix(initialCoords.EntityId));

        _entityPickupAnimation.AnimateEntityPickup(item, initialCoords, finalPos, initialAngle, storage, fromInventory: fromInventory, visualStackCount: visualStackCount); // Arcane-Edit: pickup arguments > source context and transferred stack count
    }

    /// <summary>
    /// Animate the newly stored entities in <paramref name="msg"/> flying towards this storage's position
    /// </summary>
    /// <param name="msg"></param>
    public void HandleAnimatingInsertingEntities(AnimateInsertingEntitiesEvent msg)
    {
        // Arcane-Start
        if (!_timing.IsFirstTimePredicted)
            return;
        // Arcane-End
        // Arcane-Edit-Start
        if (!TryGetEntity(msg.Storage, out var storage) || !TryComp(storage, out TransformComponent? transformComp))
            return;
        var final = TransformSystem.GetMapCoordinates(storage.Value, transformComp);
        // Arcane-Edit-End

        foreach (var visual in msg.Items) // Arcane-Edit: parallel lists > item visuals
        {
            // Arcane-Edit-Start
            if (!TryGetEntity(visual.Item, out var entity))
                continue;
            var initial = GetCoordinates(visual.Origin);
            if (!initial.IsValid(EntityManager) || TransformSystem.ToMapCoordinates(initial).MapId != final.MapId)
                continue;
            var end = Vector2.Transform(final.Position, TransformSystem.GetInvWorldMatrix(initial.EntityId));
            _entityPickupAnimation.AnimateEntityPickup(entity.Value, initial, end, visual.Rotation, storage,
                inserting: true, visualStackCount: visual.StackCount);
            // Arcane-Edit-End
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
        {
            return;
        }

        // This update loop exists just to synchronize with UISystem and avoid 1-tick delays.
        // If deferred opens / closes ever get removed you can dump this.
        foreach (var (bui, open) in _queuedBuis)
        {
            if (open)
            {
                bui.Show();
            }
            else
            {
                bui.Hide();
            }
        }

        _queuedBuis.Clear();
    }
}
