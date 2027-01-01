using Content.Shared.Access.Components;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.StationRecords.Systems;

public sealed partial class StationRecordsSystem
{
    /// <summary>
    /// Returns the recorded job that authorizes the card's official alternate title.
    /// A missing linked record or a title from a previous job cannot authorize the card.
    /// </summary>
    public ProtoId<JobPrototype>? GetOfficialAlternateTitleJob(Entity<IdCardComponent> card)
    {
        if (card.Comp.AlternateTitle is not { } title)
            return null;

        var jobId = card.Comp.JobPrototype;
        if (_keyStorageQuery.TryComp(card, out var storage) && storage.Key is { } key)
        {
            if (!_recordsQuery.TryComp(key.OriginStation, out var records) ||
                !TryGetRecord<GeneralStationRecord>(key, out var record, records))
                return null;

            jobId = record.JobPrototype;
        }

        if (jobId is { } jobProto && jobProto == card.Comp.AlternateTitleJob &&
            ProtoMan.TryIndex(jobProto, out var job) && job.AlternateTitles.Contains(title))
            return jobProto;

        return null;
    }
}
