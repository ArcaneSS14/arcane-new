// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Blob;
using Content.Goobstation.Shared.Blob.Components;
using Content.Goobstation.Shared.GameTicking.Rules;
using Content.Server.Audio;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Antag;
using Content.Shared.Destructible;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Content.Trauma.Common.GameTicking;
using Robust.Shared.Player;

namespace Content.Goobstation.Server.Blob.GameTicking;

public sealed partial class BlobRuleSystem : GameRuleSystem<BlobRuleComponent>
{
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private EmergencyShuttleSystem _emergency = default!;
    [Dependency] private ServerGlobalSoundSystem _sound = default!;
    [Dependency] private CommonNewAntagOrEvacSystem _antagEvac = default!;

    private static readonly ProtoId<AlertLevelPrototype> StationAlertCritical = "DeltaBlob";
    private static readonly ProtoId<AlertLevelPrototype> StationAlertDetected = "Red";

    // Arcane-Edit-Start: Sample live capture cells only at the existing interval or a scheduled victory deadline.
    protected override void ActiveTick(EntityUid uid, BlobRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        var now = Timing.CurTime;
        if (_victoryCommitted || GameTicker.RunLevel != GameRunLevel.InRound ||
            now < _nextCaptureCheck && (_nextVictoryCheck is not { } deadline || now < deadline))
            return;

        _nextCaptureCheck = now + CaptureCheckInterval;
        _nextVictoryCheck = null;

        RefreshCaptureCounts();
        _sampleGrids.Clear();
        _sampleGrids.AddRange(_captureGrids.Values);
        foreach (var state in _sampleGrids)
        {
            if (!IsActiveGrid(state))
            {
                ResetCapture(state);
                continue;
            }

            if (state.Stage == BlobStage.TheEnd)
                continue;

            if (state.NeedsReset)
            {
                ResetCapture(state);
            }

            if (state.Cores.Count == 0)
            {
                ResetCapture(state);
                continue;
            }

            state.FirstCoreAt ??= now;
            if (CheckChangeStage(state, component, now))
            {
                CommitVictory(state, component);
                return;
            }

            if (state.Warning.Deadline is { } victory && (_nextVictoryCheck is not { } next || victory < next))
                _nextVictoryCheck = victory;

            if (!state.FixedThresholds && state.Stage == BlobStage.Default && state.FirstCoreAt is { } spawned)
            {
                var detection = spawned + component.DetectionDelay;
                if (detection < _nextCaptureCheck)
                    _nextCaptureCheck = detection;
            }
        }

        UpdateRuleStages(component);
    }
    // Arcane-Edit-End

    private bool CheckBlobInStation(EntityUid blobCore, TransformComponent? xform, out EntityUid stationUid)
    {
        if (_station.GetOwningStation(blobCore, xform) is not { } station)
        {
            _chatMan.SendAdminAlert(blobCore, Loc.GetString("blob-alert-out-off-station"));
            QueueDel(blobCore);
            stationUid = EntityUid.Invalid;
            return false;
        }

        stationUid = station;
        return true;
    }

    // Arcane-Edit-Start
    private bool CheckChangeStage(GridCapture state, BlobRuleComponent blobRuleComp, TimeSpan now)
    {
        var station = state.Station;
        var stationName = Name(station);
        var blobTilesCount = state.Cells.Count;
        var detected = blobTilesCount >= state.Detect ||
            !state.FixedThresholds && state.FirstCoreAt is { } spawned && now - spawned >= blobRuleComp.DetectionDelay;

        if ((detected || state.Stage != BlobStage.Default) && _roundEnd.ExpectedCountdownEnd != null)
        {
            if (!_emergency.EmergencyShuttleArrived)
            {
                _roundEnd.CancelRoundEndCountdown(forceRecall: true);
                _chat.DispatchStationAnnouncement(station,
                    Loc.GetString("blob-alert-recall-shuttle"),
                    Loc.GetString("Station"),
                    false,
                    null,
                    Color.Red);
            }
            else if (!state.ShuttleArrivedAnnounced)
            {
                state.ShuttleArrivedAnnounced = true;
                _chat.DispatchStationAnnouncement(station,
                    Loc.GetString("blob-alert-shuttle-arrived"),
                    Loc.GetString("Station"),
                    false,
                    null,
                    Color.OrangeRed);
            }
        }

        switch (state.Stage)
        {
            case BlobStage.Default when detected:
                state.Stage = BlobStage.Begin;

                _chat.DispatchGlobalAnnouncement(
                    Loc.GetString("blob-alert-detect"),
                    stationName,
                    true,
                    null,
                    Color.Red);

                return false;

            case BlobStage.Begin when blobTilesCount >= state.Critical:
                state.Stage = BlobStage.Critical;
                _chat.DispatchGlobalAnnouncement(
                    Loc.GetString("blob-alert-critical-cburn"),
                    stationName,
                    true,
                    blobRuleComp.CriticalAudio,
                    Color.Red);

                if (!blobRuleComp.BlobCBurnCalled)
                {
                    _ticker.StartGameRule(blobRuleComp.BlobCBurnEvent);
                    var rules = QueryActiveRules();
                    while (rules.MoveNext(out _, out var active, out _, out _))
                        active.BlobCBurnCalled = true;
                }

                return false;

            case BlobStage.Critical:
                if (state.Warning.Deadline != null)
                {
                    // Ordinary tile loss does not revoke critical mass, but losing the winning cohort can.
                    switch (state.Warning.Check(now, state.Cores, blobTilesCount >= state.Target))
                    {
                        case WarningResult.Waiting:
                            return false;
                        case WarningResult.Cancelled:
                            _chat.DispatchGlobalAnnouncement(
                                Loc.GetString("blob-alert-victory-averted"),
                                stationName,
                                true,
                                null,
                                Color.Red);
                            return false;
                    }
                }
                else
                {
                    if (blobTilesCount < state.Target)
                        return false;

                    if (!state.FixedThresholds)
                    {
                        state.Warning.Start(now, blobRuleComp.VictoryWarning, state.Cores);
                        _alertLevel.SetLevel(station, StationAlertCritical, true, true, true, true);
                        _chat.DispatchGlobalAnnouncement(
                            Loc.GetString("blob-alert-victory-warning", ("seconds", (int) Math.Ceiling(blobRuleComp.VictoryWarning.TotalSeconds))),
                            stationName,
                            true,
                            null,
                            Color.Red);
                        return false;
                    }
                }

                state.Stage = BlobStage.TheEnd;
                state.Warning.Reset();
                return true;
        }

        return false;
    }
    // Arcane-Edit-End

    public void MakeBlob(EntityUid player)
    {
        var comp = EnsureComp<BlobCarrierComponent>(player);
        comp.HasMind = HasComp<ActorComponent>(player);
        comp.TransformationDelay = 10 * 60; // 10min
    }

    [SubscribeLocalEvent]
    private void OnDestruction(Entity<BlobCoreComponent> ent, ref DestructionEventArgs args)
    {
        var query = EntityQueryEnumerator<BlobRuleComponent>();

        while (query.MoveNext(out var uid, out _))
        {
            _antagEvac.SpawnNewAntagIfBelowPercent(uid, TimeSpan.FromMinutes(5), true);
            break;
        }
    }

    [SubscribeLocalEvent]
    private void AfterAntagSelected(EntityUid uid, BlobRuleComponent component, AfterAntagEntitySelectedEvent args)
    {
        MakeBlob(args.EntityUid);
    }
}
