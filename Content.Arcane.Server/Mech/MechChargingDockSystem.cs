using System.Diagnostics.CodeAnalysis;
using Content.Arcane.Shared.Mech;
using Content.Server.Mech.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared.Construction.Events;
using Content.Shared.Maps;
using Content.Shared.Mech.Components;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechChargingDockSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.25);
    private readonly HashSet<EntityUid> _tileEntities = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MechChargingDockComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<MechChargingDockComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<MechChargingDockComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MechChargingDockComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<MechChargingDockComponent, RefreshPartsEvent>(OnPartsRefresh);
    }

    private void OnAnchorChanged(Entity<MechChargingDockComponent> dock, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            Disable(dock, MechChargingDockStatus.Unanchored);
    }

    private void OnPowerChanged(Entity<MechChargingDockComponent> dock, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            Disable(dock, Transform(dock).Anchored ? MechChargingDockStatus.NoPower : MechChargingDockStatus.Unanchored);
    }

    private void OnShutdown(Entity<MechChargingDockComponent> dock, ref ComponentShutdown args)
        => ClearDock(dock.Comp);

    private void OnUiOpened(Entity<MechChargingDockComponent> dock, ref BoundUIOpenedEvent args)
        => SendUiState(dock);

    private void OnPartsRefresh(EntityUid uid, MechChargingDockComponent comp, RefreshPartsEvent args)
    {
        comp.ChargeMultiplier = RefreshPartsEvent.GetPositiveTierMultiplier(args.GetPartRating(comp.ChargePart));
        if (comp.Status == MechChargingDockStatus.Charging)
            _power.SetLoad(uid, comp.ChargePerSecond);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var docks = EntityQueryEnumerator<MechChargingDockComponent, TransformComponent>();
        while (docks.MoveNext(out var uid, out var dock, out var xform))
        {
            if (dock.NextUpdate > now)
                continue;

            dock.NextUpdate = now + UpdateInterval;
            UpdateDock((uid, dock), xform, now);
        }
    }

    private void UpdateDock(Entity<MechChargingDockComponent> dock, TransformComponent xform, TimeSpan now)
    {
        if (!xform.Anchored)
        {
            Disable(dock, MechChargingDockStatus.Unanchored);
            return;
        }

        if (!_power.IsPowered(dock))
        {
            Disable(dock, MechChargingDockStatus.NoPower);
            return;
        }

        var comp = dock.Comp;
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            Disable(dock, MechChargingDockStatus.NoFloor);
            return;
        }

        var index = _map.TileIndicesFor(gridUid, grid, xform.Coordinates)
            + xform.LocalRotation.GetCardinalDir().ToIntVec();
        if (!_map.TryGetTileRef(gridUid, grid, index, out var tile) || tile.Tile.IsEmpty)
        {
            Disable(dock, MechChargingDockStatus.NoFloor);
            return;
        }

        var position = _map.GridTileToLocal(gridUid, grid, index);
        if (comp.ChargePosition != position)
            ClearDock(comp);

        if (comp.Indicator is not { } indicator || TerminatingOrDeleted(indicator))
        {
            comp.Indicator = indicator = Spawn(comp.IndicatorPrototype, position);
            comp.ChargePosition = position;
        }

        if (comp.Occupant is not { } occupant || !TryGetCell(occupant, tile, grid, out var mech, out var cell))
        {
            comp.Occupant = FindOccupant(tile, grid);
            comp.LastChargeUpdate = null;
            if (comp.Occupant is not { } next || !TryGetCell(next, tile, grid, out mech, out cell))
            {
                _appearance.SetData(indicator, MechChargingDockVisuals.Status, MechChargingDockStatus.Ready);
                SetStatus(dock, MechChargingDockStatus.Ready, null);
                return;
            }

            occupant = next;
        }

        var (charge, capacity) = _battery.GetCharge(cell);
        if (charge < capacity && comp.LastChargeUpdate is { } previous)
        {
            var elapsed = (float) (now - previous).TotalSeconds;
            _mechs.TryChangeEnergy(occupant, comp.ChargePerSecond * elapsed, mech);
            (charge, capacity) = _battery.GetCharge(cell);
        }

        comp.LastChargeUpdate = now;
        var status = charge >= capacity ? MechChargingDockStatus.Charged : MechChargingDockStatus.Charging;
        _appearance.SetData(indicator, MechChargingDockVisuals.Status, status);
        if (!_ui.IsUiOpen(dock.Owner, MechChargingDockUiKey.Key))
        {
            SetStatus(dock, status, null);
            return;
        }

        var reading = new MechChargingDockReading(MetaData(occupant).EntityName,
            ToPercent(charge, capacity), ToPercent(mech.Integrity.Float(), mech.MaxIntegrity.Float()));
        SetStatus(dock, status, reading);
    }

    private EntityUid? FindOccupant(TileRef tile, MapGridComponent grid)
    {
        // A second mech cannot displace the current one. Search locally only when the dock is free.
        _tileEntities.Clear();
        _lookup.GetEntitiesInTile(tile, _tileEntities, LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries);
        EntityUid? selected = null;
        foreach (var candidate in _tileEntities)
        {
            if (TryGetCell(candidate, tile, grid, out _, out _)
                && (selected is null || candidate.Id < selected.Value.Id))
                selected = candidate;
        }

        return selected;
    }

    private bool TryGetCell(EntityUid uid, TileRef tile, MapGridComponent grid,
        [NotNullWhen(true)] out MechComponent? mech, out EntityUid cell)
    {
        cell = default;
        if (!TryComp(uid, out mech) || mech.Broken || TerminatingOrDeleted(uid) || _containers.IsEntityInContainer(uid))
            return false;

        var xform = Transform(uid);
        if (xform.GridUid != tile.GridUid
            || _map.TileIndicesFor(tile.GridUid, grid, xform.Coordinates) != tile.GridIndices
            || mech.BatterySlot?.ContainedEntity is not { } battery || TerminatingOrDeleted(battery)
            || !TryComp<BatteryComponent>(battery, out var component) || component.MaxCharge <= 0f)
            return false;

        cell = battery;
        return true;
    }

    private void Disable(Entity<MechChargingDockComponent> dock, MechChargingDockStatus status)
    {
        ClearDock(dock.Comp);
        SetStatus(dock, status, null);
    }

    private void SetStatus(Entity<MechChargingDockComponent> dock, MechChargingDockStatus status, MechChargingDockReading? reading)
    {
        if (dock.Comp.Status == status && dock.Comp.Reading == reading)
            return;

        if (dock.Comp.Status != status)
            _power.SetLoad(dock.Owner, status == MechChargingDockStatus.Charging ? dock.Comp.ChargePerSecond : dock.Comp.IdlePowerDraw);

        dock.Comp.Status = status;
        dock.Comp.Reading = reading;
        if (_ui.IsUiOpen(dock.Owner, MechChargingDockUiKey.Key))
            SendUiState(dock);
    }

    private void SendUiState(Entity<MechChargingDockComponent> dock)
        => _ui.SetUiState(dock.Owner, MechChargingDockUiKey.Key, new MechChargingDockUiState(dock.Comp.Status, dock.Comp.Reading));

    private static int ToPercent(float value, float max)
        => max <= 0f ? 0 : (int) Math.Clamp(value / max * 100f, 0f, 100f);

    private void ClearDock(MechChargingDockComponent dock)
    {
        dock.Occupant = null;
        dock.LastChargeUpdate = null;
        dock.ChargePosition = null;
        if (dock.Indicator is { } indicator)
            QueueDel(indicator);

        dock.Indicator = null;
    }
}
