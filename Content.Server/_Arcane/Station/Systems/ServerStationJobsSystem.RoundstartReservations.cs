using Content.Server.Station.Events;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Station.Systems;

public sealed partial class ServerStationJobsSystem
{
    /// <summary>
    /// Plans assignments against actual station slots before any pre-spawn rule consumes a player.
    /// Does not mutate slot counts or character preferences.
    /// </summary>
    internal Dictionary<NetUserId, (ProtoId<JobPrototype> Job, EntityUid Station)>? PlanRoundstartReservations(
        IReadOnlyDictionary<NetUserId, HumanoidCharacterProfile> profiles,
        IReadOnlyList<EntityUid> stations,
        IReadOnlyDictionary<NetUserId, ProtoId<JobPrototype>> requests)
    {
        if (requests.Count == 0)
            return null;

        var result = new Dictionary<NetUserId, (ProtoId<JobPrototype>, EntityUid)>();
        var used = new Dictionary<(EntityUid, ProtoId<JobPrototype>), int>();
        var antags = _antag.GetAntagJobs();
        foreach (var (player, job) in requests)
        {
            if (!profiles.ContainsKey(player) || !IsEligibleForJobIgnoringPreferences(player, job, antags))
                continue;

            foreach (var station in stations)
            {
                if (!TryGetJobSlot(station, job.Id, out var slots))
                    continue;

                var key = (station, job);
                var assigned = used.GetValueOrDefault(key);
                if (slots is { } limit && assigned >= limit)
                    continue;

                result.Add(player, (job, station));
                used[key] = assigned + 1;
                break;
            }
        }

        return result;
    }

    /// <summary>
    /// Checks the native round-start restrictions without requiring the job in the player's preferences.
    /// </summary>
    private bool IsEligibleForJobIgnoringPreferences(
        NetUserId player,
        ProtoId<JobPrototype> job,
        IReadOnlyDictionary<ICommonSession, (HashSet<ProtoId<JobPrototype>>? Whitelist, HashSet<ProtoId<JobPrototype>>? Blacklist)> antags)
    {
        if (!ProtoMan.HasIndex(job) || !_player.TryGetSessionById(player, out var session))
            return false;

        if (ProtoMan.Index(job).RestrictedDClassOnly && !_banManager.IsDClassBanned(session))
            return false;

        var (whitelist, blacklist) = antags.GetValueOrDefault(session);
        if ((whitelist != null && !whitelist.Contains(job))
            || blacklist?.Contains(job) == true
            || _banManager.GetJobBans(player)?.Contains(job) == true)
            return false;

        var jobs = new List<ProtoId<JobPrototype>> { job };
        var ev = new StationJobsGetCandidatesEvent(player, jobs);
        RaiseLocalEvent(ref ev);
        return jobs.Contains(job);
    }
}
