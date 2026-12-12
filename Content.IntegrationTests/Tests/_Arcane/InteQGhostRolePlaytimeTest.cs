#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.CCVar;
using Content.Shared.Ghost.Roles;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(GhostRoleSystem))]
public sealed class InteQGhostRolePlaytimeTest : GameTest
{
    [TestCase("Leader", 76000, "Captain", 18000)]
    [TestCase("Operative", 36000, "SecurityOfficer", 36000)]
    [TestCase("Soldier", 36000, "SecurityOfficer", 36000)]
    [TestCase("Medic", 36000, "Chemist", 18000)]
    public async Task RaffleRequiresBothTimers(string role, int overall, string job, int specialty)
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var session = ServerSession!;
            var previous = session.AttachedEntity;
            var config = Server.ResolveDependency<IConfigurationManager>();
            var previousRoleTimers = config.GetCVar(CCVars.GameRoleTimers);
            var tracking = Server.ResolveDependency<PlayTimeTrackingManager>();
            Assert.That(tracking.TryGetTrackerTimes(session, out var times), Is.True);
            var savedTimes = new Dictionary<string, TimeSpan>(times!);
            var roles = Server.System<GhostRoleSystem>();
            var tracker = SProtoMan.Index<JobPrototype>(job).PlayTimeTracker.Id;
            var ghost = SSpawnAtPosition("MobObserver", TestMap!.GridCoords);
            var spawner = SSpawnAtPosition($"SpawnPointInteQVanguard{role}Sizo37", TestMap.GridCoords);
            var ghostRole = SComp<GhostRoleComponent>(spawner);
            var identifier = ghostRole.Identifier;

            GhostRoleInfo RoleInfo() => roles.GetGhostRolesInfo(session).Single(info => info.Identifier == identifier);

            try
            {
                config.SetCVar(CCVars.GameRoleTimers, true);
                Server.PlayerMan.SetAttachedEntity(session, ghost);
                times!.Clear();

                Assert.That(RoleInfo().Requirements, Has.Count.EqualTo(2));
                times[PlayTimeTrackingShared.TrackerOverall] = TimeSpan.FromSeconds(overall - 1);
                times[tracker] = TimeSpan.FromSeconds(specialty);
                roles.Request(session, identifier);
                Assert.That(RoleInfo().Kind, Is.EqualTo(GhostRoleKind.RaffleReady), "Overall playtime is required.");

                times[PlayTimeTrackingShared.TrackerOverall] = TimeSpan.FromSeconds(overall);
                times[tracker] = TimeSpan.FromSeconds(specialty - 1);
                roles.Request(session, identifier);
                Assert.That(RoleInfo().Kind, Is.EqualTo(GhostRoleKind.RaffleReady), "Specialty playtime is required.");

                times[tracker] = TimeSpan.FromSeconds(specialty);
                roles.Request(session, identifier);
                Assert.That(RoleInfo().Kind, Is.EqualTo(GhostRoleKind.RaffleJoined), "Both thresholds are inclusive.");

                roles.LeaveRaffle(session, identifier);
                ghostRole.Requirements = [..ghostRole.Requirements!, new OverallPlaytimeRequirement
                {
                    Time = TimeSpan.FromSeconds(overall),
                    Inverted = true,
                }];
                roles.Request(session, identifier);
                Assert.That(RoleInfo().Kind, Is.EqualTo(GhostRoleKind.RaffleInProgress), "An upper cap is enforced by default.");

                ghostRole.IgnoreUpperPlaytimeLimits = true;
                Assert.That(RoleInfo().IgnoreUpperPlaytimeLimits, Is.True, "The same policy is advertised to the client.");
                times[tracker] = TimeSpan.FromSeconds(specialty - 1);
                roles.Request(session, identifier);
                Assert.That(RoleInfo().Kind, Is.EqualTo(GhostRoleKind.RaffleInProgress), "The exemption does not waive minimum playtime.");

                times[tracker] = TimeSpan.FromSeconds(specialty);
                roles.Request(session, identifier);
                Assert.That(RoleInfo().Kind, Is.EqualTo(GhostRoleKind.RaffleJoined), "The server also waives the upper cap.");
            }
            finally
            {
                times!.Clear();
                foreach (var (key, value) in savedTimes)
                    times[key] = value;
                config.SetCVar(CCVars.GameRoleTimers, previousRoleTimers);
                Server.PlayerMan.SetAttachedEntity(session, previous);
                SEntMan.DeleteEntity(ghost);
                SEntMan.DeleteEntity(spawner);
            }
        });
    }
}
