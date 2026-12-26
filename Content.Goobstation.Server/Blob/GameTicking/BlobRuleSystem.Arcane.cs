using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Arcane.Common.Blob;
using Content.Goobstation.Server.Blob.NPC.BlobPod;
using Content.Goobstation.Shared.Blob.Components;
using Content.Goobstation.Shared.GameTicking.Rules;
using Content.Server.Station.Events;
using Content.Shared.AlertLevel;
using Content.Shared.Audio;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Goobstation.Server.Blob.GameTicking;

public sealed partial class BlobRuleSystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ServerBlobPodSystem _blobPods = default!;
    private static readonly ProtoId<AlertLevelPrototype> StationAlertCleared = "Green";
    private static readonly TimeSpan CaptureCheckInterval = TimeSpan.FromSeconds(10);

    private const int CapturePercent = 4;
    private const int MinimumCaptureTiles = 200;
    private const int MaximumCaptureTiles = 1000;

    private readonly Dictionary<EntityUid, GridCapture> _captureGrids = new();
    private readonly List<GridCapture> _sampleGrids = new();
    private readonly Dictionary<EntityUid, BlobStage> _stationStages = new();
    private readonly Dictionary<EntityUid, BlobStage> _highestStages = new();
    private readonly Dictionary<EntityUid, int> _winningTargets = new();
    private Func<EntityUid, EntityCoordinates, bool>? _stationAreaCheck;
    private TimeSpan _nextCaptureCheck;
    private TimeSpan? _nextVictoryCheck;
    private bool _victoryCommitted;
    private bool _hasRemainingCore;

    private sealed class GridCapture(EntityUid station, EntityUid grid, int detect, int critical, int target, bool fixedThresholds)
    {
        public readonly EntityUid Station = station;
        public readonly EntityUid Grid = grid;
        public readonly int Detect = detect;
        public readonly int Critical = critical;
        public readonly int Target = target;
        public readonly bool FixedThresholds = fixedThresholds;
        public readonly HashSet<Vector2i> Cells = new();
        public readonly HashSet<EntityUid> Cores = new();
        public readonly CaptureWarning Warning = new();
        public BlobStage Stage;
        public TimeSpan? FirstCoreAt;
        public bool ShuttleArrivedAnnounced;
        public bool NeedsReset;
    }

    /// <summary>
    /// Tracks the final warning and the cohort that earned it without wall-clock timers.
    /// </summary>
    public sealed class CaptureWarning
    {
        private readonly HashSet<EntityUid> _cores = new();
        public TimeSpan? Deadline { get; private set; }

        public void Start(TimeSpan now, TimeSpan duration, IReadOnlySet<EntityUid> cores)
        {
            Deadline = now + duration;
            _cores.Clear();
            _cores.UnionWith(cores);
        }

        public WarningResult Check(TimeSpan now, IReadOnlySet<EntityUid> liveCores, bool criticalMass)
        {
            if (Deadline is not { } deadline)
                return WarningResult.Cancelled;

            if (!_cores.IsSubsetOf(liveCores))
            {
                if (!_cores.Overlaps(liveCores) || !criticalMass)
                {
                    Reset();
                    return WarningResult.Cancelled;
                }

                _cores.Clear();
                _cores.UnionWith(liveCores);
            }

            return now >= deadline ? WarningResult.Ready : WarningResult.Waiting;
        }

        public void Reset()
        {
            Deadline = null;
            _cores.Clear();
        }
    }

    public enum WarningResult : byte
    {
        Waiting,
        Cancelled,
        Ready,
    }

    [SubscribeLocalEvent]
    private void OnStationPostInit(ref StationPostInitEvent ev)
    {
        var config = CompOrNull<StationBlobConfigComponent>(ev.Station);
        var fixedThresholds = config?.UseFixedThresholds == true;
        if (_stationAreaCheck == null)
        {
            var areaQuery = new BlobStationAreaQueryEvent();
            RaiseLocalEvent(ref areaQuery);
            _stationAreaCheck = areaQuery.IsStationArea;
        }

        if (!fixedThresholds && _stationAreaCheck == null)
            return;

        var oldTarget = config?.StageTheEnd ?? StationBlobConfigComponent.DefaultStageEnd;
        var oldCritical = config?.StageCritical ?? StationBlobConfigComponent.DefaultStageCritical;
        var oldTargetForRatio = Math.Max(1, oldTarget);
        var criticalForRatio = Math.Clamp(oldCritical, 0, oldTargetForRatio);

        foreach (var grid in ev.Station.Comp.OwnedGrids)
        {
            if (_captureGrids.ContainsKey(grid) || !TryComp<MapGridComponent>(grid, out var mapGrid))
                continue;

            var count = 0;
            foreach (var tile in _map.GetAllTiles(grid, mapGrid))
            {
                if (!IsEligibleCaptureCell(grid, mapGrid, tile.GridIndices, tile.Tile, fixedThresholds))
                    continue;

                count++;
            }

            if (count == 0)
                continue;

            var target = fixedThresholds
                ? oldTarget
                : Math.Clamp((int) (((long) count * CapturePercent + 99) / 100), MinimumCaptureTiles, MaximumCaptureTiles);
            var detect = fixedThresholds
                ? config!.StageBegin
                : (target * 3 + 15) / 16; // /tg/: 75 of 400
            var critical = fixedThresholds
                ? oldCritical
                : Math.Clamp((int) (((long) target * criticalForRatio + oldTargetForRatio - 1) / oldTargetForRatio), detect + 1, target - 1);

            if (target <= 0 || detect <= 0 || critical < detect || target < critical)
                continue;

            _captureGrids.Add(grid, new GridCapture(ev.Station, grid, detect, critical, target, fixedThresholds));
        }
    }

    [SubscribeLocalEvent]
    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _captureGrids.Clear();
        _sampleGrids.Clear();
        _stationStages.Clear();
        _highestStages.Clear();
        _winningTargets.Clear();
        _stationAreaCheck = null;
        _nextCaptureCheck = TimeSpan.Zero;
        _nextVictoryCheck = null;
        _victoryCommitted = false;
        _hasRemainingCore = false;
    }

    [SubscribeLocalEvent]
    private void OnStationShutdown(Entity<StationDataComponent> station, ref ComponentShutdown args)
    {
        _stationStages.Remove(station.Owner);
        foreach (var grid in _captureGrids.Keys.ToArray())
        {
            if (_captureGrids[grid].Station == station.Owner)
                _captureGrids.Remove(grid);
        }
    }

    [SubscribeLocalEvent]
    private void OnCoreMapInit(Entity<BlobCoreComponent> core, ref MapInitEvent args)
    {
        if (GameTicker.RunLevel == GameRunLevel.InRound && TryGetCaptureGrid(core.Owner, out var state))
            state.FirstCoreAt ??= Timing.CurTime;
    }

    private bool IsStationArea(EntityUid grid, EntityCoordinates coordinates)
        => _stationAreaCheck?.Invoke(grid, coordinates) == true;

    private bool IsEligibleCaptureCell(EntityUid grid, MapGridComponent mapGrid, Vector2i indices, Tile tile, bool fixedThresholds)
        => !tile.IsEmpty && (fixedThresholds || IsStationArea(grid, _map.GridTileToLocal(grid, mapGrid, indices)));

    private bool IsEligibleStationCell(EntityUid grid, EntityCoordinates coordinates)
    {
        if (!_captureGrids.TryGetValue(grid, out var state) || !IsActiveGrid(state) ||
            !TryComp<MapGridComponent>(grid, out var mapGrid))
            return false;

        var indices = _map.TileIndicesFor((grid, mapGrid), coordinates);
        return _map.TryGetTile(mapGrid, indices, out var tile) &&
               IsEligibleCaptureCell(grid, mapGrid, indices, tile, fixedThresholds: false);
    }

    private bool IsActiveGrid(GridCapture state)
        => !TerminatingOrDeleted(state.Grid) && !TerminatingOrDeleted(state.Station) &&
           TryComp<StationMemberComponent>(state.Grid, out var member) && member.Station == state.Station &&
           TryComp<StationDataComponent>(state.Station, out var data) && data.OwnedGrids.Contains(state.Grid);

    private bool TryGetCaptureGrid(EntityUid? core, [NotNullWhen(true)] out GridCapture? state)
    {
        state = null;
        return core is { } uid && TryComp<BlobCoreComponent>(uid, out _) &&
               !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) &&
               TryComp<TransformComponent>(uid, out var xform) && xform.GridUid is { } grid &&
               _captureGrids.TryGetValue(grid, out state) && IsActiveGrid(state);
    }

    /// <summary>
    /// Gets the fixed, round-start capture target for this core's station grid.
    /// </summary>
    public bool TryGetCaptureTarget(EntityUid? core, out EntityUid grid, out int target)
    {
        if (TryGetCaptureGrid(core, out var state))
        {
            grid = state.Grid;
            target = state.Target;
            return true;
        }

        grid = EntityUid.Invalid;
        target = 0;
        return false;
    }

    private void AddCoreCells(GridCapture state, EntityUid core, BlobCoreComponent component)
    {
        if (!TryComp<MapGridComponent>(state.Grid, out var grid))
            return;

        state.Cores.Add(core);
        foreach (var tile in component.BlobTiles)
        {
            if (TerminatingOrDeleted(tile) || EntityManager.IsQueuedForDeletion(tile) ||
                !TryComp<BlobTileComponent>(tile, out var blobTile) || blobTile.Core != core ||
                !TryComp<TransformComponent>(tile, out var xform) || !xform.Anchored || xform.GridUid != state.Grid)
                continue;

            var indices = _map.TileIndicesFor((state.Grid, grid), xform.Coordinates);
            if (!_map.TryGetTile(grid, indices, out var occupied) || !IsEligibleCaptureCell(state.Grid, grid, indices, occupied, state.FixedThresholds))
                continue;

            state.Cells.Add(indices);
        }
    }

    /// <summary>
    /// Samples all live cores once for the scheduled rule check.
    /// </summary>
    public void RefreshCaptureCounts()
    {
        _hasRemainingCore = false;
        foreach (var state in _captureGrids.Values)
        {
            state.Cells.Clear();
            state.Cores.Clear();
        }

        var blobCoreQuery = EntityQueryEnumerator<BlobCoreComponent, MetaDataComponent, TransformComponent>();
        while (blobCoreQuery.MoveNext(out var ent, out var core, out var md, out var xform))
        {
            if (TerminatingOrDeleted(ent, md))
                continue;

            // The aggregate stage is historical until the last core has actually shut down,
            // including cores already queued for deletion or outside eligible station territory.
            _hasRemainingCore = true;
            if (EntityManager.IsQueuedForDeletion(ent) || !CheckBlobInStation(ent, xform, out _))
                continue;
            if (xform.GridUid is { } grid && _captureGrids.TryGetValue(grid, out var state) && IsActiveGrid(state))
                AddCoreCells(state, ent, core);
        }

    }

    /// <summary>
    /// Returns the last shared capture sample without walking entities again.
    /// </summary>
    public int GetCapturedTileCount(EntityUid grid)
        => _captureGrids.TryGetValue(grid, out var state) ? state.Cells.Count : 0;

    /// <summary>
    /// Reports shared capture progress without awarding a win before the warning has finished.
    /// </summary>
    public float GetCaptureProgress(EntityUid? core, out int target)
    {
        target = 0;
        if (core is not { } uid)
            return 0f;

        if (_winningTargets.TryGetValue(uid, out target))
            return 1f;

        if (!TryGetCaptureGrid(uid, out var state))
            return 0f;

        target = state.Target;
        // SharedObjectivesSystem considers 0.999 complete.
        return Math.Min((float) state.Cells.Count / target, MathF.BitDecrement(0.999f));
    }

    /// <summary>
    /// Cancels an abandoned grid's warning and defers the stage reset until after shutdown events.
    /// </summary>
    public void OnCoreShuttingDown(EntityUid core)
    {
        _nextCaptureCheck = TimeSpan.Zero;
        if (_victoryCommitted || GameTicker.RunLevel != GameRunLevel.InRound ||
            !TryComp<TransformComponent>(core, out var xform) || xform.GridUid is not { } grid ||
            !_captureGrids.TryGetValue(grid, out var state) || state.Stage == BlobStage.TheEnd)
            return;

        var cores = EntityQueryEnumerator<BlobCoreComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out _, out var other))
        {
            if (uid != core && other.GridUid == grid && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
                return;
        }

        // The last-core achievement still needs to see the critical stage during shutdown.
        state.NeedsReset = true;
        state.FirstCoreAt = null;
        state.Warning.Reset();
    }

    private void ResetCapture(GridCapture state)
    {
        state.Stage = BlobStage.Default;
        state.NeedsReset = false;
        state.FirstCoreAt = null;
        state.Warning.Reset();
        state.ShuttleArrivedAnnounced = false;
    }

    /// <summary>
    /// Preserves the highest outbreak stage until every core has shut down, for last-core achievements.
    /// </summary>
    public static BlobStage GetContinuousStage(BlobStage previous, BlobStage current, bool hasCore)
        => hasCore && previous > current ? previous : current;

    private void UpdateRuleStages(BlobRuleComponent audio)
    {
        _highestStages.Clear();
        var stage = BlobStage.Default;
        foreach (var state in _captureGrids.Values)
        {
            var current = _highestStages.GetValueOrDefault(state.Station);
            _highestStages[state.Station] = state.Stage > current ? state.Stage : current;
            if (state.Stage > stage)
                stage = state.Stage;
        }

        var rules = QueryActiveRules();
        var cleared = false;
        while (rules.MoveNext(out _, out var rule, out _, out _))
        {
            cleared |= !_hasRemainingCore && rule.Stage is not (BlobStage.Default or BlobStage.TheEnd);
            rule.Stage = GetContinuousStage(rule.Stage, stage, _hasRemainingCore);
        }

        if (cleared)
            _roundEnd.CancelRoundEndCountdown(forceRecall: false);

        foreach (var (station, highest) in _highestStages)
        {
            if (TerminatingOrDeleted(station) || _stationStages.GetValueOrDefault(station) == highest)
                continue;

            _stationStages[station] = highest;
            _sound.StopStationEventMusic(station, StationEventMusicType.Blob);
            switch (highest)
            {
                case BlobStage.Default:
                    _alertLevel.SetLevel(station, StationAlertCleared, force: true);
                    break;
                case BlobStage.Begin:
                    _alertLevel.SetLevel(station, StationAlertDetected, force: true);
                    if (audio.DetectedAudio is { } detected)
                        _sound.DispatchStationEventMusic(station, detected, StationEventMusicType.Blob, detected.Params);
                    break;
                case BlobStage.Critical:
                    _alertLevel.SetLevel(station, StationAlertCritical, true, true, true, true);
                    if (audio.CriticalAudio is { } critical)
                        _sound.DispatchStationEventMusic(station, critical, StationEventMusicType.Blob, critical.Params);
                    break;
            }
        }
    }

    private void CommitVictory(GridCapture state, BlobRuleComponent component)
    {
        // Commit before any presentation or gameplay side effects can re-enter the rule.
        _victoryCommitted = true;
        try
        {
            var winners = new HashSet<EntityUid>(state.Cores);
            foreach (var core in winners)
                _winningTargets.TryAdd(core, state.Target);

            try
            {
                UpdateRuleStages(component);
                if (!state.FixedThresholds && _blobPods.FindWinningCore(state.Grid, winners) is { } representative &&
                    TryComp<BlobTileComponent>(representative.Owner, out var tile))
                {
                    var capture = new BlobVictoryCaptureEvent(tile.Color);
                    RaiseLocalEvent(state.Grid, ref capture);
                }
            }
            finally
            {
                if (!state.FixedThresholds)
                    _blobPods.ConvertStationOccupants(state.Grid, winners, coords => IsEligibleStationCell(state.Grid, coords));
            }
        }
        finally
        {
            _roundEnd.EndRound();
        }
    }

    protected override void Ended(Entity<BlobRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);
        var rules = QueryActiveRules();
        if (_victoryCommitted || GameTicker.RunLevel != GameRunLevel.InRound || rules.MoveNext(out _, out _, out _, out _))
            return;

        foreach (var state in _captureGrids.Values.ToArray())
            ResetCapture(state);

        UpdateRuleStages(rule.Comp);
        _nextCaptureCheck = TimeSpan.Zero;
        _nextVictoryCheck = null;
    }
}
