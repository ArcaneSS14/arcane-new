#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.CrewManifest;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.CriminalRecords;
using Content.Shared.Ghost.Components;
using Content.Shared.Station.Components;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Shared.Ghost;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ReinforcementRecordsTest : GameTest
{
    // Taking a ghost role replaces the session's mind and records a name for the round.
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    [EnsureCVar(Side.Server, typeof(TraumaCVars), nameof(TraumaCVars.SlowReinforcementDelay), 0f)]
    public async Task ReinforcementsRespectTheManifestAndRoundHistory()
    {
        var map = await Pair.CreateTestMap();
        var otherMap = await Pair.CreateTestMap();
        var session = ServerSession!;
        var user = session.UserId;
        var characters = Server.System<GhostCharacterSystem>();
        var records = Server.System<StationRecordsSystem>();
        var roles = Server.System<GhostRoleSystem>();
        EntityUid station = default, otherStation = default, first = default, next = default;
        await Server.WaitPost(() =>
        {
            station = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<StationDataComponent>(station);
            SEntMan.EnsureComponent<StationRecordsComponent>(station);
            otherStation = SSpawnAtPosition(null, otherMap.GridCoords);
            SEntMan.EnsureComponent<StationDataComponent>(otherStation);
            SEntMan.EnsureComponent<StationRecordsComponent>(otherStation);
            Server.System<ServerStationSystem>().AddGridToStation(otherStation, otherMap.GridCoords.EntityId);
            first = SSpawnAtPosition("ReinforcementBeaconChaplain", map.GridCoords);
            next = SSpawnAtPosition("ReinforcementBeaconChaplain", map.GridCoords);
        });
        await PoolManager.WaitUntil(Server, () =>
            SEntMan.HasComponent<GhostRoleComponent>(first) && SEntMan.HasComponent<GhostRoleComponent>(next));

        var prefs = Server.ResolveDependency<IServerPreferencesManager>().GetPreferences(user);
        var name = prefs.SelectedCharacter.Name;
        string jobId = null!;
        await Server.WaitAssertion(() =>
        {
            characters.SetGhostRoleSlot(user, prefs.SelectedCharacterIndex);
            var prior = session.AttachedEntity;
            var firstRole = SComp<GhostRoleComponent>(first);
            Assert.That(firstRole.JobProto, Is.Not.Null);
            jobId = firstRole.JobProto!.Value.Id;
            Assert.That(roles.Takeover(session, firstRole.Identifier), Is.False, "An unaffiliated grid must not use another station's manifest.");
            Server.System<ServerStationSystem>().AddGridToStation(station, map.GridCoords.EntityId);
            var foreign = records.AddRecordEntry(station, new GeneralStationRecord { Name = name, JobPrototype = jobId });
            records.Synchronize(foreign);
            Assert.That(characters.HasCharacterSpawned(user, name), Is.False);
            Assert.That(roles.Takeover(session, firstRole.Identifier), Is.False);
            Assert.That(session.AttachedEntity, Is.EqualTo(prior));
            Assert.That(characters.HasCharacterSpawned(user, name), Is.False);
            Assert.That(records.GetRecordByName(station, name), Is.EqualTo(foreign.Id));

            Assert.That(records.RemoveRecord(foreign), Is.True);
            var other = records.AddRecordEntry(otherStation, new GeneralStationRecord { Name = name, JobPrototype = jobId });
            Assert.That(roles.Takeover(session, firstRole.Identifier), Is.True);
            Assert.That(records.GetRecordByName(otherStation, name), Is.EqualTo(other.Id));
        });

        await PoolManager.WaitUntil(Server, () => session.AttachedEntity is { } mob && SComp<MetaDataComponent>(mob).EntityName == name);
        await Server.WaitAssertion(() =>
        {
            var mob = session.AttachedEntity!.Value;
            var manifest = Server.System<CrewManifestSystem>().GetCrewManifest(station).entries;
            Assert.That(manifest, Is.Not.Null);
            Assert.That(manifest!.Entries.Single(e => e.Name == name).JobPrototype, Is.EqualTo(jobId));
            var id = records.GetRecordByName(station, name);
            Assert.That(id, Is.Not.Null);
            var key = new StationRecordKey(id!.Value, station);
            Assert.That(records.TryGetRecord<CriminalRecord>(key, out _), Is.True);
            Assert.That(Server.System<SharedIdCardSystem>().TryFindIdCard(mob, out var card), Is.True);
            Assert.That(SComp<StationRecordKeyStorageComponent>(card).Key, Is.EqualTo(key));

            var pod = SSpawnAtPosition("CryogenicSleepUnit", map.GridCoords);
            var cryo = SComp<CryostorageComponent>(pod);
            cryo.GracePeriod = TimeSpan.Zero;
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.Insert(mob, containers.GetContainer(pod, cryo.ContainerId)), Is.True);
        });

        await PoolManager.WaitUntil(Server, () => records.GetRecordByName(station, name) is null &&
            session.AttachedEntity is { } ghost && SEntMan.HasComponent<GhostComponent>(ghost));
        await Server.WaitAssertion(() =>
        {
            var ghost = session.AttachedEntity;
            var role = SComp<GhostRoleComponent>(next);
            Assert.That(roles.Takeover(session, role.Identifier), Is.False);
            Assert.That(role.Taken, Is.False);
            Assert.That(session.AttachedEntity, Is.EqualTo(ghost));
            Assert.That(records.GetRecordByName(station, name), Is.Null);
        });
    }
}
