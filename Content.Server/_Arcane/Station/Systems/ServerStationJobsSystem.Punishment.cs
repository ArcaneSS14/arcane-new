using System.Linq;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using static Content.Shared._Arcane.Administration.PunishmentRestrictionConstants;

namespace Content.Server.Station.Systems;

public sealed partial class ServerStationJobsSystem
{
    private void AssignPunishmentJobs(
        Dictionary<NetUserId, HumanoidCharacterProfile> profiles,
        IReadOnlyList<EntityUid> stations,
        Dictionary<NetUserId, (ProtoId<JobPrototype>?, EntityUid)> assigned)
    {
        var reservations = new Dictionary<EntityUid, int>();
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
                    !TryGetJobSlot(station, DClassJob.Id, out var slots, jobs) ||
                    slots is { } remaining && remaining <= reservations.GetValueOrDefault(station))
                    continue;

                assigned[player] = (DClassJob, station);
                reservations[station] = reservations.GetValueOrDefault(station) + 1;
                break;
            }
        }
    }
}
