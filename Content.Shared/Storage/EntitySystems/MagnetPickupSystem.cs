// <Trauma>
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
// </Trauma>
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;
using Content.Shared.Stealth.Components; // Arcane

namespace Content.Shared.Storage.EntitySystems;

/// <summary>
/// <see cref="MagnetPickupComponent"/>
/// </summary>
public sealed partial class MagnetPickupSystem : EntitySystem
{
    // <Trauma>
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private EntityQuery<ItemToggleComponent> _toggleQuery = default!;
    // </Trauma>
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private static readonly TimeSpan ScanDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Reused list of nearby pickup candidates so we can sort them deterministically without allocating every scan.
    /// </summary>
    private readonly List<EntityUid> _nearby = [];


    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MagnetPickupComponent, ItemToggledEvent>(OnItemToggled); // White Dream
        SubscribeLocalEvent<MagnetPickupComponent, ExaminedEvent>(OnExamined); // WD EDIT
        SubscribeLocalEvent<MagnetPickupComponent, MapInitEvent>(OnMagnetMapInit);
    }
    //WD EDIT start
    private void OnExamined(Entity<MagnetPickupComponent> entity, ref ExaminedEvent args)
    {
        // TODO: theres already a component for this
        var onMsg = _toggle.IsActivated(entity.Owner)
            ? Loc.GetString("comp-magnet-pickup-examined-on")
            : Loc.GetString("comp-magnet-pickup-examined-off");
        args.PushMarkup(onMsg);
    }

    private void OnItemToggled(Entity<MagnetPickupComponent> entity, ref ItemToggledEvent args)
    {
        // TODO: bruh this has no reason to be here
        _item.SetHeldPrefix(entity.Owner, args.Activated ? "on" : "off");
    }
    //WD EDIT end
    private void OnMagnetMapInit(EntityUid uid, MagnetPickupComponent component, MapInitEvent args)
    {
        component.NextScan = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<MagnetPickupComponent, StorageComponent, TransformComponent, MetaDataComponent>();
        var currentTime = _timing.CurTime;

        while (query.MoveNext(out var uid, out var comp, out var storage, out var xform, out var meta))
        {
            // <Trauma>
            if (_toggleQuery.TryComp(uid, out var toggle) && !toggle.Activated)
                continue;
            // </Trauma>

            if (comp.NextScan > currentTime)
                continue;

            comp.NextScan += ScanDelay;
            Dirty(uid, comp);

            var parentUid = xform.ParentUid;

            /* Trauma - let ore bags work when enabled regardless of being held/equipped
            if (comp.RequireActiveHand && (!_hands.TryGetActiveItem(parentUid, out var activeItem) || activeItem != uid))
                continue;

            if (comp.SlotFlags != null)
            {
                if (!_inventory.TryGetContainingSlot((uid, xform, meta), out var slotDef))
                    continue;

                if ((slotDef.SlotFlags & comp.SlotFlags) == 0x0)
                    continue;
            }
            */

            // No space
            if (!_storage.HasSpace((uid, storage)))
                continue;

            var playedSound = false;
            var animate = _storage.CanAnimateInsertion(uid, parentUid); // Arcane
            var finalCoords = xform.Coordinates;
            var moverCoords = _transform.GetMoverCoordinates(uid, xform);
            _nearby.Clear();
            _nearby.AddRange(_lookup.GetEntitiesInRange(uid, comp.Range, LookupFlags.Dynamic | LookupFlags.Sundries));
            _nearby.Sort((a, b) => GetNetEntity(a).CompareTo(GetNetEntity(b)));

            foreach (var near in _nearby)
            {
                if (_whitelistSystem.IsWhitelistFail(storage.Whitelist, near))
                    continue;

                if (!_physicsQuery.TryGetComponent(near, out var physics) || physics.BodyStatus != BodyStatus.OnGround)
                    continue;

                if (near == parentUid)
                    continue;

                var nearXform = Transform(near);
                var animateItem = animate && !(TryComp<StealthComponent>(near, out var stealth) && stealth.Enabled); // Arcane
                // Arcane-Edit-Start: avoid computing a flight origin when the bag suppresses the effect.
                var nearCoords = animateItem
                    ? _transform.ToCoordinates(moverCoords.EntityId, _transform.GetMapCoordinates(near, xform: nearXform))
                    : default;
                // Arcane-Edit-End
                var initialRotation = animateItem ? _storage.GetInsertionRotation(near, nearCoords) : default; // Arcane-Edit: item-local rotation > rotation relative to origin
                var countBefore = animateItem ? _storage.GetInsertionStackCount(near) : null; // Arcane

                if (!_storage.Insert(uid, near, out var stacked, user: parentUid, storageComp: storage, playSound: !playedSound, playVisual: false)) // Arcane-Edit: per-item feedback > batch feedback
                    continue;

                // Arcane-Edit-Start
                // A merge can consume the donor, so animate the surviving stack.
                if (animateItem)
                    _storage.PlayPickupAnimation(stacked ?? near, nearCoords, finalCoords, initialRotation, parentUid,
                        visualStackCount: _storage.GetInsertedStackCount(storage, near, countBefore));
                // Arcane-Edit-End

                playedSound = true;
            }
            // Arcane-Start
            if (playedSound)
                _storage.NotifyStorageVisuals(uid, parentUid);
            // Arcane-End
        }
    }
}
