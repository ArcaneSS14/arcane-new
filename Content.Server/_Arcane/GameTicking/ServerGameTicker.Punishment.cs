using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Player;
using static Content.Shared._Arcane.Administration.PunishmentRestrictionConstants;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    private bool TryPreparePunishmentSpawn(ICommonSession player, ref EntityUid station, ref string? jobId)
    {
        if (jobId != null || !_banManager.IsDClassBanned(player))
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
        var noJobs = new Events.NoJobsAvailableSpawningEvent(player);
        RaiseLocalEvent(noJobs);
        RejectPunishmentSpawn(player);
        return false;
    }

    private void RejectPunishmentSpawn(ICommonSession player)
    {
        if (LobbyEnabled)
            PlayerJoinLobby(player);
        else
            JoinAsObserver(player);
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
