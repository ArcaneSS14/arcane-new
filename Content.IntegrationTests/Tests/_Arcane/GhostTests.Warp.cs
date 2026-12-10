using System.Numerics;
using Content.Server.Ghost;
using Content.Shared.Follower.Components;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Minds;

public sealed partial class GhostTests
{
    [Test]
    public async Task TechleadGhostCanWarpToDescendantWithoutParentingToItself()
    {
        var map = await Pair.CreateTestMap();
        var previous = ServerSession!.AttachedEntity;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var ghost = SSpawnAtPosition("MobObserver", map.GridCoords);
                Server.PlayerMan.SetAttachedEntity(ServerSession, ghost);
                var ghosts = Server.System<GhostSystem>();
                var transform = Server.System<SharedTransformSystem>();
                var initial = SComp<TransformComponent>(ghost).Coordinates;
                ghosts.GhostWarpRequest(ServerSession, SEntMan.GetNetEntity(ghost));
                Assert.That(SComp<TransformComponent>(ghost).Coordinates, Is.EqualTo(initial));

                var descendant = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(ghost, Vector2.One));
                var expected = transform.GetWorldPosition(descendant);
                ghosts.GhostWarpRequest(ServerSession, SEntMan.GetNetEntity(descendant));
                Assert.That(SComp<TransformComponent>(ghost).ParentUid, Is.Not.EqualTo(ghost));
                Assert.That(SComp<TransformComponent>(ghost).MapUid, Is.EqualTo(map.MapUid));
                Assert.That(transform.GetWorldPosition(ghost), Is.EqualTo(expected));

                var person = SSpawnAtPosition("MobHuman", map.GridCoords);
                ghosts.GhostWarpRequest(ServerSession, SEntMan.GetNetEntity(person));
                Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(person));
                var location = SSpawnAtPosition(null, map.GridCoords.Offset(new Vector2(3, 0)));
                ghosts.GhostWarpRequest(ServerSession, SEntMan.GetNetEntity(location));
                Assert.That(transform.GetWorldPosition(ghost), Is.EqualTo(transform.GetWorldPosition(location)));
                Assert.That(SHasComp<FollowerComponent>(ghost), Is.False);
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previous));
        }
    }
}
