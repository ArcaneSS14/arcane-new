// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Arcane.Shared.Power;
using Content.Arcane.Shared.Power.Consoles;
using Content.Goobstation.Shared.Supermatter.Components;
using Robust.Server.GameObjects;

namespace Content.Arcane.Server.Power.Consoles;

public sealed partial class SupermatterConsoleSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SupermatterMonitorSystem _monitor = default!;

    private readonly Dictionary<EntityUid, SupermatterConsoleEntry[]> _entriesByGrid = new();
    private float _untilRefresh;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SupermatterConsoleComponent, SupermatterConsoleFocusChangeMessage>(OnFocusChanged);
        SubscribeLocalEvent<SupermatterConsoleComponent, BoundUIOpenedEvent>(OnOpened);
    }

    private void OnOpened(Entity<SupermatterConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey.Equals(SupermatterConsoleUiKey.Key) && Transform(ent).GridUid is { } grid)
            Refresh(ent, grid, GetEntries(grid));
    }

    private void OnFocusChanged(Entity<SupermatterConsoleComponent> ent, ref SupermatterConsoleFocusChangeMessage args)
    {
        if (!_ui.IsUiOpen(ent.Owner, SupermatterConsoleUiKey.Key, args.Actor) ||
            Transform(ent).GridUid is not { } grid)
            return;

        if (args.FocusSupermatter is { } net)
        {
            if (!TryGetEntity(net, out var uid) || uid is not { Valid: true } crystal ||
                TerminatingOrDeleted(crystal) || EntityManager.IsQueuedForDeletion(crystal) ||
                !HasComp<SupermatterComponent>(crystal) ||
                Transform(crystal) is not { Anchored: true } xform || xform.GridUid != grid)
                return;
        }

        ent.Comp.FocusSupermatter = args.FocusSupermatter;
        Refresh(ent, grid, GetEntries(grid));
    }

    public override void Update(float frameTime)
    {
        _untilRefresh -= frameTime;
        if (_untilRefresh > 0)
            return;
        _untilRefresh = 1f;

        var query = EntityQueryEnumerator<SupermatterConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var console, out var transform))
        {
            if (TerminatingOrDeleted(uid) || transform.GridUid is not { } grid)
                continue;
            if (!_entriesByGrid.TryGetValue(grid, out var entries))
                _entriesByGrid[grid] = entries = GetEntries(grid);

            var status = entries.Length == 0 ? SupermatterStatusType.Inactive : entries.Max(e => e.EntityStatus);
            _appearance.SetData(uid, SupermatterConsoleVisuals.ComputerLayerScreen, (int) status);
            if (_ui.IsUiOpen(uid, SupermatterConsoleUiKey.Key))
                Refresh((uid, console), grid, entries);
        }
        _entriesByGrid.Clear();
    }

    private SupermatterConsoleEntry[] GetEntries(EntityUid grid)
    {
        return _monitor.GetEntries(grid, false).Select(e => new SupermatterConsoleEntry(
            e.Crystal, e.Name, e.Status switch
            {
                SupermatterMonitorStatus.Normal => SupermatterStatusType.Normal,
                SupermatterMonitorStatus.Warning => SupermatterStatusType.Warning,
                SupermatterMonitorStatus.Emergency => SupermatterStatusType.Emergency,
                SupermatterMonitorStatus.Delaminating => SupermatterStatusType.Delaminating,
                _ => SupermatterStatusType.Inactive,
            })).ToArray();
    }

    private void Refresh(Entity<SupermatterConsoleComponent> ent, EntityUid grid, SupermatterConsoleEntry[] entries)
    {
        SupermatterFocusData? focus = null;
        if (ent.Comp.FocusSupermatter is { } net && TryGetEntity(net, out var uid) &&
            uid is { Valid: true } crystal && !TerminatingOrDeleted(crystal) &&
            !EntityManager.IsQueuedForDeletion(crystal) && HasComp<SupermatterComponent>(crystal) &&
            Transform(crystal) is { Anchored: true } transform && transform.GridUid == grid)
        {
            var r = _monitor.GetReading(crystal, net);
            focus = new SupermatterFocusData(r.Crystal, r.Integrity, r.Power, r.Radiation,
                r.Moles, r.Temperature, r.TemperatureLimit, r.Waste, r.Absorption,
                r.Gases.ToDictionary(g => g.Gas, g => g.Proportion * r.Moles));
        }
        else
        {
            ent.Comp.FocusSupermatter = null;
        }
        _ui.SetUiState(ent.Owner, SupermatterConsoleUiKey.Key,
            new SupermatterConsoleBoundInterfaceState(entries, focus));
    }
}
