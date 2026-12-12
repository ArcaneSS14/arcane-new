#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.CCVar;
using Content.Shared.Ghost.Roles;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(GhostRoleSystem))]
public sealed class InteQGhostRolePlaytimeTest : GameTest
{
    [TestCase("Leader", 76000, "Captain", 18000)]
    [TestCase("Operative", 36000, "SecurityOfficer", 36000)]
    [TestCase("Soldier", 36000, "SecurityOfficer", 36000)]
    [TestCase("Medic", 36000, "Chemist", 18000)]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GameRoleTimers), true)]
    public async Task RaffleRequiresBothTimers(string role, int overall, string job, int specialty)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var session = ServerSession!;
            var previous = session.AttachedEntity;
            var tracking = Server.Resolve<PlayTimeTrackingManager>();
            Assert.That(tracking.TryGetTrackerTimes(session, out var times), Is.True);
            var savedTimes = new Dictionary<string, TimeSpan>(times!);
            var tracker = SProtoMan.Index<JobPrototype>(job).PlayTimeTracker.Id;
            var ghost = SSpawnAtPosition("MobObserver", map.GridCoords);
            var spawner = SSpawnAtPosition($"SpawnPointInteQVanguard{role}Sizo37", map.GridCoords);
            var identifier = SComp<GhostRoleComponent>(spawner).Identifier;
            var roles = Server.System<GhostRoleSystem>();

            try
            {
                Server.PlayerMan.SetAttachedEntity(session, ghost);
                times!.Clear();

                Assert.That(Request(overall - 1, specialty), Is.EqualTo(GhostRoleKind.RaffleReady), "Overall time is required.");
                Assert.That(Request(overall, specialty - 1), Is.EqualTo(GhostRoleKind.RaffleReady), "Specialty time is required.");
                Assert.That(Request(overall, specialty), Is.EqualTo(GhostRoleKind.RaffleJoined), "Both thresholds are inclusive.");
            }
            finally
            {
                times!.Clear();
                foreach (var (key, value) in savedTimes)
                    times[key] = value;
                Server.PlayerMan.SetAttachedEntity(session, previous);
                SEntMan.DeleteEntity(ghost);
                SEntMan.DeleteEntity(spawner);
            }

            GhostRoleKind Request(int trackedOverall, int trackedSpecialty)
            {
                times![PlayTimeTrackingShared.TrackerOverall] = TimeSpan.FromSeconds(trackedOverall);
                times[tracker] = TimeSpan.FromSeconds(trackedSpecialty);
                roles.Request(session, identifier);
                return roles.GetGhostRolesInfo(session).Single(info => info.Identifier == identifier).Kind;
            }
        });
    }
}
