using System.Linq;
using Content.Server.Cloning;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(StationRecordsSystem))]
public sealed class AlternateTitleCloneTest : GameTest
{
    [Test]
    public async Task ClonedPdaKeepsOnlyAValidOfficialTitleJob()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var pda = SSpawnAtPosition("PassengerPDA", map.GridCoords);
            var originalId = SComp<PdaComponent>(pda).ContainedId!.Value;
            var original = SComp<IdCardComponent>(originalId);
            var ids = SEntMan.System<SharedIdCardSystem>();
            var records = SEntMan.System<StationRecordsSystem>();
            var cloning = SEntMan.System<CloningSystem>();
            var jobs = SProtoMan.EnumeratePrototypes<JobPrototype>().ToArray();
            var allowedJob = jobs.First(job => job.AlternateTitles.Count != 0);
            ProtoId<JobPrototype> job = allowedJob.ID;
            var alternate = allowedJob.AlternateTitles.First();
            var otherJob = jobs.First(candidate => candidate.ID != job.Id && !candidate.AlternateTitles.Contains(alternate));
            ids.TryChangeJobPrototype(originalId, job, original);
            ids.TryChangeJobTitle(originalId, SProtoMan.Index(alternate).LocalizedName(null),
                original, alternateTitle: alternate, alternateTitleJob: job);

            var station = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<StationRecordsComponent>(station);
            var record = new GeneralStationRecord { Name = "Alternate title test", JobPrototype = job };
            var key = records.AddRecordEntry(station, record);
            records.SetIdKey(originalId, key);

            Entity<IdCardComponent> CloneCard()
            {
                var clonePda = cloning.CopyItem(pda, map.GridCoords)!.Value;
                var cardId = SComp<PdaComponent>(clonePda).ContainedId!.Value;
                Assert.That(!SEntMan.TryGetComponent<StationRecordKeyStorageComponent>(cardId, out var storage) ||
                            storage.Key == null, Is.True);
                return (cardId, SComp<IdCardComponent>(cardId));
            }

            var valid = CloneCard();
            Assert.That(records.GetOfficialAlternateTitleJob(valid), Is.EqualTo(job));
            Assert.That(valid.Comp.AlternateTitle, Is.EqualTo(alternate));

            // A linked record overrides a stale card prototype and title selection.
            record.JobPrototype = otherJob.ID;
            var stale = CloneCard();
            Assert.That(records.GetOfficialAlternateTitleJob(stale), Is.Null);
            Assert.That(stale.Comp.AlternateTitle, Is.Null);
        });
    }
}
