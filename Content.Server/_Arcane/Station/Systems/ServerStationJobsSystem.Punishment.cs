using System.Linq;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.Station.Systems;

public sealed partial class ServerStationJobsSystem
{
    private static readonly ProtoId<JobPrototype> DClassJob = "DClass";

    private void AssignPunishmentJobs(
        Dictionary<NetUserId, HumanoidCharacterProfile> profiles,
        IReadOnlyList<EntityUid> stations,
        Dictionary<NetUserId, (ProtoId<JobPrototype>?, EntityUid)> assigned)
    {
        foreach (var player in profiles.Keys.ToArray())
        {
            if (!_banManager.IsDClassBanned(player))
                continue;

            // These sessions never enter ordinary preference or minimum-role allocation.
            profiles.Remove(player);
            assigned[player] = (null, EntityUid.Invalid);
            foreach (var station in stations)
            {
                if (!TryComp<StationJobsComponent>(station, out var jobs) ||
                    !jobs.SetupAvailableJobs.ContainsKey(DClassJob) && !jobs.JobList.ContainsKey(DClassJob))
                    continue;

                assigned[player] = (DClassJob, station);
                break;
            }
        }
    }
}
