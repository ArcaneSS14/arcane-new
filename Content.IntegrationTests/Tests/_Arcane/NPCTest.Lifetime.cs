using System.Numerics;
using System.Threading;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators;
using Content.Server.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.NPC;

public sealed partial class NPCTest
{
    [Test]
    public async Task TechleadMovePlanRejectsDeletedAndNullspaceTargetsAndCanRecover()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<PhysicsComponent>(owner);
            var target = SSpawnAtPosition(null, map.GridCoords);
            var op = new MoveToOperator { PathfindInPlanning = false };
            op.Initialize(SEntMan.EntitySysManager);
            var board = new NPCBlackboard();
            board.SetValue(NPCBlackboard.Owner, owner);
            board.SetValue(op.TargetKey, new EntityCoordinates(target, Vector2.Zero));
            Assert.That(op.Plan(board, CancellationToken.None).GetAwaiter().GetResult().Valid, Is.True);
            Server.System<NPCSteeringSystem>().Register(owner, map.GridCoords);
            SEntMan.DeleteEntity(target);
            op.Startup(board);
            Assert.That(op.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Failed));
            Assert.That(board.TryGetValue<EntityCoordinates>(op.TargetKey, out _, SEntMan), Is.False);

            var nowhere = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            board.SetValue(op.TargetKey, new EntityCoordinates(nowhere, Vector2.Zero));
            Assert.That(op.Plan(board, CancellationToken.None).GetAwaiter().GetResult().Valid, Is.False);
            op.Startup(board);
            Assert.That(SHasComp<NPCSteeringComponent>(owner), Is.False);

            // Zero local coordinates on a live map are a valid destination.
            board.SetValue(op.TargetKey, new EntityCoordinates(map.GridCoords.EntityId, Vector2.Zero));
            Assert.That(op.Plan(board, CancellationToken.None).GetAwaiter().GetResult().Valid, Is.True);
            op.Startup(board);
            Assert.That(SHasComp<NPCSteeringComponent>(owner), Is.True);
            op.ConditionalShutdown(board);
        });
    }
}
