using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Network;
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
        foreach (var (player, job) in requests)
        {
            if (!profiles.ContainsKey(player))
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
}
