using Content.Arcane.Shared.Mech;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Arcane.Mech;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class SavannahStrikeSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ExplosionSystem _explosions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SavannahStrikeComponent, EntInsertedIntoContainerMessage>(OnGunnerInserted);
        SubscribeLocalEvent<SavannahStrikeComponent, EntRemovedFromContainerMessage>(OnGunnerRemoved);
        SubscribeLocalEvent<SavannahStrikeComponent, SavannahStrikeActionEvent>(OnStrike);
        SubscribeLocalEvent<SavannahStrikeComponent, MechEnergyChangedEvent>(OnEnergyChanged);
    }

    private void OnGunnerInserted(Entity<SavannahStrikeComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<MechCrewComponent>(ent, out var crew) || args.Container != crew.GunnerSlot)
            return;

        _actions.AddAction(args.Entity, ref ent.Comp.Action, ent.Comp.ActionPrototype, ent.Owner);
        ShowCooldown(ent.Comp);
    }

    private void OnGunnerRemoved(Entity<SavannahStrikeComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TryComp<MechCrewComponent>(ent, out var crew) && args.Container == crew.GunnerSlot)
            EndVolley(ent.Comp);
    }

    private void OnEnergyChanged(Entity<SavannahStrikeComponent> ent, ref MechEnergyChangedEvent args)
    {
        if (args.Energy <= 0)
            EndVolley(ent.Comp);
    }

    private void OnStrike(Entity<SavannahStrikeComponent> ent, ref SavannahStrikeActionEvent args)
    {
        if (args.Handled || !TryComp<MechCrewComponent>(ent, out var crew) ||
            crew.EquipmentSuspended || crew.GunnerSlot?.ContainedEntity != args.Performer ||
            !TryComp<MechComponent>(ent, out var mech) || mech.Broken || mech.Integrity <= 0 || mech.Energy <= 0 ||
            !_blocker.CanConsciouslyPerformAction(args.Performer) || !args.Target.IsValid(EntityManager))
            return;

        var strike = ent.Comp;
        var now = _timing.CurTime;
        if (strike.VolleyGrid != null && now >= strike.VolleyEndsAt)
            EndVolley(strike);

        if (strike.VolleyGrid == null && now < strike.ReadyAt)
            return;

        var target = _transform.ToMapCoordinates(args.Target);
        var source = Transform(ent);
        if (target.MapId != source.MapID || source.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid) ||
            Transform(args.Target.EntityId).GridUid is { } targetGrid && targetGrid != gridUid ||
            strike.VolleyGrid is { } current && current != gridUid ||
            !_map.TryGetTileRef(gridUid, grid, target.Position, out var tile) || tile.Tile.IsEmpty ||
            strike.Marks.Contains(tile.GridIndices))
            return;

        var center = _map.GridTileToLocal(gridUid, grid, tile.GridIndices);
        // The supporting floor is not an obstacle, but impassable entities on it still are.
        if (!_interaction.InRangeUnobstructed(ent.Owner, center, strike.Range, predicate: other => other == gridUid))
            return;

        var uid = SpawnAttachedTo(strike.MarkerPrototype, center);
        var marker = Comp<SavannahStrikeMarkerComponent>(uid);
        marker.Grid = gridUid;
        marker.Tile = tile.GridIndices;
        marker.Launcher = ent.Owner;
        marker.ImpactAt = now + marker.Warning;

        if (strike.VolleyGrid == null)
        {
            strike.VolleyGrid = gridUid;
            strike.VolleyEndsAt = now + strike.VolleyWindow;
            strike.ReadyAt = now + strike.Cooldown;
        }

        strike.Marks.Add(tile.GridIndices);
        args.Handled = true;
        if (strike.Marks.Count >= strike.MaxMarks)
            EndVolley(strike);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var strikes = EntityQueryEnumerator<SavannahStrikeComponent>();
        while (strikes.MoveNext(out _, out var strike))
        {
            if (strike.VolleyGrid != null && now >= strike.VolleyEndsAt)
                EndVolley(strike);
        }

        var impacts = EntityQueryEnumerator<SavannahStrikeMarkerComponent>();
        while (impacts.MoveNext(out var uid, out var marker))
        {
            if (now < marker.ImpactAt)
                continue;

            QueueDel(uid);
            // The impact follows a moving grid, but can't remain armed if its tile has disappeared.
            if (!TryComp<MapGridComponent>(marker.Grid, out var grid) ||
                !_map.TryGetTileRef(marker.Grid, grid, marker.Tile, out var tile) || tile.Tile.IsEmpty ||
                Transform(uid).GridUid != marker.Grid)
                continue;

            var cause = marker.Launcher is { } launcher && Exists(launcher) && !TerminatingOrDeleted(launcher)
                ? marker.Launcher
                : null;
            _explosions.QueueExplosion(_transform.GetMapCoordinates(uid), marker.ExplosionType.Id,
                marker.Intensity, 3, 6, cause, maxTileBreak: 0, canCreateVacuum: false);
        }
    }

    private void EndVolley(SavannahStrikeComponent strike)
    {
        if (strike.VolleyGrid == null)
            return;

        strike.VolleyGrid = null;
        strike.Marks.Clear();
        ShowCooldown(strike);
    }

    private void ShowCooldown(SavannahStrikeComponent strike)
    {
        if (strike.ReadyAt > _timing.CurTime)
            _actions.SetCooldown(strike.Action, _timing.CurTime, strike.ReadyAt);
    }
}
