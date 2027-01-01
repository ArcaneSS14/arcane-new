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

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(GhostRoleSystem))]
public sealed class InteQGhostRolePlaytimeTest : GameTest
{
    private const string RoleTracker = "TestArcaneRaffleRoleTracker";
    private const string DeptTracker = "TestArcaneRaffleDeptTracker";

    [TestPrototypes]
    private const string Prototypes = """
- type: playTimeTracker
  id: TestArcaneRaffleRoleTracker

- type: playTimeTracker
  id: TestArcaneRaffleDeptTracker

- type: job
  id: TestArcaneRaffleRoleJob
  name: job-name-passenger
  setPreference: false
  playTimeTracker: TestArcaneRaffleRoleTracker

- type: job
  id: TestArcaneRaffleDeptJob
  name: job-name-passenger
  setPreference: false
  playTimeTracker: TestArcaneRaffleDeptTracker

- type: department
  id: TestArcaneRaffleDepartment
  name: generic-unknown-title
  description: generic-unknown-title
  color: "#FFFFFF"
  primary: false
  editorHidden: true
  roles: [TestArcaneRaffleRoleJob, TestArcaneRaffleDeptJob]

- type: entity
  id: TestArcaneRaffleRole
  components:
  - type: GhostRole
    name: generic-unknown-title
    description: generic-unknown-title
    raffle:
      settings: default
    requirements:
    - !type:OverallPlaytimeRequirement
      time: 60
    - !type:RoleTimeRequirement
      role: TestArcaneRaffleRoleTracker
      time: 20
  - type: MindContainer
  - type: GhostTakeoverAvailable
  - type: MobState

- type: entity
  id: TestArcaneRaffleDepartmentRole
  components:
  - type: GhostRole
    name: generic-unknown-title
    description: generic-unknown-title
    raffle:
      settings: default
    requirements:
    - !type:OverallPlaytimeRequirement
      time: 60
    - !type:DepartmentTimeRequirement
      department: TestArcaneRaffleDepartment
      time: 20
  - type: MindContainer
  - type: GhostTakeoverAvailable
  - type: MobState
""";
    [TestCase("TestArcaneRaffleRole", false)]
    [TestCase("TestArcaneRaffleDepartmentRole", true)]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GameRoleTimers), true)]
    public async Task RaffleRequiresBothTimers(string prototype, bool department)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var session = ServerSession!;
            var previous = session.AttachedEntity;
            var tracking = Server.Resolve<PlayTimeTrackingManager>();
            Assert.That(tracking.TryGetTrackerTimes(session, out var times), Is.True);
            var savedTimes = new Dictionary<string, TimeSpan>(times!);
            var ghost = SSpawnAtPosition("MobObserver", map.GridCoords);
            var spawner = SSpawnAtPosition(prototype, map.GridCoords);
            const int overall = 60;
            const int specialty = 20;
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
                times[RoleTracker] = TimeSpan.FromSeconds(department ? trackedSpecialty / 2 : trackedSpecialty);
                times[DeptTracker] = TimeSpan.FromSeconds(department ? trackedSpecialty - trackedSpecialty / 2 : 0);
                roles.Request(session, identifier);
                return roles.GetGhostRolesInfo(session).Single(info => info.Identifier == identifier).Kind;
            }
        });
    }
}
