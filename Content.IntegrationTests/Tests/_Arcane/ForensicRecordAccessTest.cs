using System.Linq;
using Content.Arcane.Server.Forensics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Shared._Arcane.Forensics;
using Content.Shared.Inventory;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ForensicRecordAccessTest : InteractionTest
{
    [Test]
    public async Task PartialFingerprintCandidatesRequireCurrentDetectiveAccessOnTheSameStation()
    {
        await Server.WaitAssertion(() =>
        {
            var position = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var station = SEntMan.SpawnAttachedTo(new EntProtoId("TestStation"), position);
            var stations = SEntMan.System<ServerStationSystem>();
            stations.AddGridToStation(station, MapData.Grid);
            var scanner = SEntMan.SpawnAttachedTo(new EntProtoId("ForensicScanner"), position);
            var detective = SEntMan.SpawnAttachedTo(new EntProtoId("MobHuman"), position);
            var visitor = SEntMan.SpawnAttachedTo(new EntProtoId("MobHuman"), position);
            var card = SEntMan.SpawnAttachedTo(new EntProtoId("DetectiveIDCard"), position);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(detective, card, "id", force: true), Is.True);
            Assert.That(stations.GetOwningStation(detective), Is.EqualTo(station));
            Assert.That(stations.GetOwningStation(visitor), Is.EqualTo(station));
            Assert.That(stations.GetOwningStation(scanner), Is.EqualTo(station));

            var fixtureIdentities = Enumerable.Range(1, 32).Select(value => $"{value:X32}").ToArray();
            var colliding = fixtureIdentities.GroupBy(identity => HandFingerprint.OrganicCode(identity, "left")[0])
                .First(group => group.Count() >= 2).Take(2).ToArray();
            var pattern = HandFingerprint.Mask(HandFingerprint.OrganicCode(colliding[0], "left"), 1);
            var unrelated = fixtureIdentities.First(identity =>
                !HandFingerprint.Matches(pattern, HandFingerprint.OrganicCode(identity, "left")) &&
                !HandFingerprint.Matches(pattern, HandFingerprint.OrganicCode(identity, "right")));
            var records = SEntMan.System<StationRecordsSystem>();
            records.AddRecordEntry(station, new GeneralStationRecord { Name = "Matching A", Fingerprint = colliding[0] });
            records.AddRecordEntry(station, new GeneralStationRecord { Name = "Matching B", Fingerprint = colliding[1] });
            records.AddRecordEntry(station, new GeneralStationRecord { Name = "Non-matching", Fingerprint = unrelated });

            var fingerprints = SEntMan.System<ArcaneForensicFingerprintSystem>();
            Assert.That(fingerprints.FindCandidates(visitor, scanner, pattern), Is.Empty);
            Assert.That(fingerprints.FindCandidates(detective, scanner, pattern), Is.EquivalentTo(new[] { "Matching A", "Matching B" }));
            Assert.That(inventory.TryUnequip(detective, "id", force: true), Is.True);
            Assert.That(fingerprints.FindCandidates(detective, scanner, pattern), Is.Empty);
        });
    }
}
