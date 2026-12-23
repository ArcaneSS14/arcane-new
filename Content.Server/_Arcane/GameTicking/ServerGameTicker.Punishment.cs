using Content.Shared.Roles;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    private static readonly ProtoId<JobPrototype> DClassJob = "DClass";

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
        return false;
    }

    private bool HasDClassSlot(EntityUid station)
    {
        return _stationJobs.TryGetJobSlot(station, DClassJob.Id, out var slots) && (slots == null || slots > 0);
    }

    private bool IsPunishmentJobAllowed(ICommonSession player, string? jobId)
    {
        if (_banManager.IsDClassBanned(player))
            return jobId == DClassJob.Id;

        return jobId == null || !ProtoMan.TryIndex<JobPrototype>(jobId, out var job) || !job.RestrictedDClassOnly;
    }
}
