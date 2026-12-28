using Content.Server._Arcane.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Player;
using static Content.Shared._Arcane.Administration.PunishmentRestrictionConstants;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    private bool TryPreparePunishmentSpawn(ICommonSession player, ref EntityUid station, ref string? jobId)
    {
        // A waiting observer explicitly requests D-class at any station with a free slot.
        if (jobId != null && (jobId != DClassJob.Id || station != EntityUid.Invalid) ||
            !_banManager.IsDClassBanned(player))
            return true;

        if (station != EntityUid.Invalid && HasDClassSlot(station))
        {
            jobId = DClassJob.Id;
            return true;
        }

        foreach (var candidate in GetSpawnableStations())
        {
            if (!HasDClassSlot(candidate))
                continue;

            station = candidate;
            jobId = DClassJob.Id;
            return true;
        }
        RejectPunishmentSpawn(player, raiseNoJobsEvent: true);
        return false;
    }

    private void RejectPunishmentSpawn(ICommonSession player, bool raiseNoJobsEvent = false)
    {
        // A manual retry with every slot still full must keep the original waiting ghost.
        if (!Mind.TryGetMind(player, out var mind, out _) ||
            !TryComp<UnplayedObserverMindComponent>(mind, out var observer) || !observer.DeferredJob)
        {
            if (raiseNoJobsEvent)
                RaiseLocalEvent(new Events.NoJobsAvailableSpawningEvent(player));

            if (LobbyEnabled)
                PlayerJoinLobby(player);
            else
                JoinAsObserver(player, deferredJob: true);
        }
        _chatManager.DispatchServerMessage(player, Loc.GetString("punishment-ban-no-dclass-slots"));
    }

    private bool HasDClassSlot(EntityUid station)
    {
        return TryComp<StationJobsComponent>(station, out var jobs) &&
            _stationJobs.TryGetJobSlot(station, DClassJob.Id, out var slots, jobs) && (slots == null || slots > 0);
    }

    private bool IsPunishmentJobAllowed(ICommonSession player, string? jobId)
    {
        if (_banManager.IsDClassBanned(player))
            return jobId == DClassJob.Id;

        return jobId == null || !ProtoMan.TryIndex<JobPrototype>(jobId, out var job) || !job.RestrictedDClassOnly;
    }
}
