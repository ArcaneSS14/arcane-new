// Arcane-Start
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.ItemAnimations;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.ItemAnimations;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Trauma.Common.MartialArts;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class InteractionHandFeedbackTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private sealed record DeliveredCue(InteractionFeedbackKind Kind, EntityUid Effect, int Count,
        int Layers, float Elapsed, bool ActorVisible, bool TargetValid);

    private async Task<DeliveredCue> ObservePull(NetEntity target, GrabStage? stage, InteractionFeedbackKind expected)
    {
        var network = (IEntityNetworkManager)CEntMan;
        var deliveries = new List<DeliveredCue>();
        void OnMessage(object? sender, object message)
        {
            if (message is not InteractionFeedbackEvent cue || cue.User != Player)
                return;

            // The production network handler has already run on this same client thread.
            var effect = EntityUid.Invalid;
            var count = 0;
            var layers = 0;
            var elapsed = 0f;
            var query = CEntMan.EntityQueryEnumerator<PullHandVisualComponent, SpriteComponent>();
            while (query.MoveNext(out var uid, out var state, out var sprite))
            {
                if (state.User != CPlayer)
                    continue;
                count++;
                effect = uid;
                layers = sprite.AllLayers.Count();
                elapsed = state.Elapsed;
            }

            var visible = CEntMan.TryGetComponent<SpriteComponent>(CPlayer, out var actor) && actor.Visible;
            deliveries.Add(new(cue.Kind, effect, count, layers, elapsed, visible,
                CEntMan.GetCoordinates(cue.Target).IsValid(CEntMan)));
        }

        var started = false;
        var before = TimeSpan.Zero;
        var after = TimeSpan.Zero;
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await Server.WaitPost(() =>
            {
                if (SEntMan.TryGetComponent<InteractionFeedbackComponent>(SPlayer, out var feedback))
                    before = feedback.NextEffect;
                started = Server.System<PullingSystem>().TryStartPull(SPlayer, ToServer(target), grabStageOverride: stage);
            });

            // A plain Pull is published during Update. Sync against the server tick after that publication.
            await Server.WaitRunTicks(1);
            await Server.WaitPost(() =>
            {
                if (SEntMan.TryGetComponent<InteractionFeedbackComponent>(SPlayer, out var feedback))
                    after = feedback.NextEffect;
            });
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }

        Assert.That(started, Is.True, "The server refused to start the pull.");
        Assert.That(after, Is.GreaterThan(before), "The server did not accept a new feedback cue.");
        Assert.That(deliveries, Has.Count.EqualTo(1), "Expected one network cue after synchronization.");
        var delivered = deliveries[0];
        Assert.That(delivered.Kind, Is.EqualTo(expected));
        Assert.That(delivered.Count, Is.EqualTo(1),
            $"Expected one actor effect at delivery. Actor visible={delivered.ActorVisible}, target valid={delivered.TargetValid}.");
        Assert.That(delivered.Layers, Is.EqualTo(expected == InteractionFeedbackKind.Grab ? 2 : 1));
        Assert.That(delivered.Elapsed, Is.LessThan(0.3f));
        return delivered;
    }

    [TestCase(false, 0)]
    [TestCase(true, 0)]
    [TestCase(false, 90)]
    [TestCase(true, 90)]
    public async Task ConfirmedPullAndGrabHandsFollowTheMovingActor(bool grab, int gridRotation)
    {
        var target = await SpawnTarget("MobHuman");
        var cue = await ObservePull(target, grab ? GrabStage.Soft : null,
            grab ? InteractionFeedbackKind.Grab : InteractionFeedbackKind.Pull);

        var elapsed = float.PositiveInfinity;
        var noRotation = true;
        var mirror = false;
        var distanceAtArrival = float.PositiveInfinity;
        var distanceFromPrevious = 0f;
        var distanceDuringFade = float.PositiveInfinity;
        var leftTurn = double.NaN;
        var rightTurn = double.NaN;
        var middleTurn = double.NaN;
        var expectedMiddleTurn = double.NaN;
        var pointingTowardActor = 1f;
        var removedWhenDisabled = false;
        await Client.WaitPost(() =>
        {
            if (!CEntMan.TryGetComponent<PullHandVisualComponent>(cue.Effect, out var state) ||
                !CEntMan.TryGetComponent<SpriteComponent>(cue.Effect, out var sprite))
                return;
            elapsed = state.Elapsed;
            if (elapsed >= 0.3f)
                return;

            noRotation = sprite.NoRotation;
            var sprites = Client.System<SpriteSystem>();
            if (grab && sprites.TryGetLayer((cue.Effect, sprite), 0, out var left, false) &&
                sprites.TryGetLayer((cue.Effect, sprite), 1, out var right, false))
            {
                mirror = left.Offset.X < 0 && right.Offset.X > 0 && left.Scale.X < 0 && right.Scale.X > 0;
            }

            var transforms = Client.System<SharedTransformSystem>();
            var actor = CEntMan.GetComponent<TransformComponent>(CPlayer);
            transforms.SetLocalRotationNoLerp(actor.ParentUid, Angle.FromDegrees(gridRotation));
            var previous = transforms.GetMapCoordinates(CPlayer).Position;
            transforms.SetLocalPositionNoLerp(CPlayer, actor.LocalPosition + new Vector2(0.75f, 0));
            var visuals = Client.System<InteractionFeedbackVisualSystem>();
            visuals.FrameUpdate((0.3f - elapsed) / 2);
            middleTurn = sprite[0].Rotation.Degrees;
            expectedMiddleTurn = (grab ? 45 : -60) * (state.Elapsed / 0.3f);
            var end = transforms.ToCoordinates(state.Start.EntityId, transforms.GetMapCoordinates(CPlayer)).Position + new Vector2(0, 0.15f);
            var facing = CEntMan.GetComponent<TransformComponent>(cue.Effect).LocalRotation.RotateVec(-Vector2.UnitY);
            pointingTowardActor = Vector2.Dot(facing, Vector2.Normalize(end - state.Start.Position));
            visuals.FrameUpdate(0.3f - state.Elapsed);
            var handPosition = transforms.GetMapCoordinates(cue.Effect).Position;
            distanceAtArrival = Vector2.Distance(handPosition, transforms.GetMapCoordinates(CPlayer).Position);
            distanceFromPrevious = Vector2.Distance(handPosition, previous);
            leftTurn = sprite[0].Rotation.Degrees;
            if (grab)
                rightTurn = sprite[1].Rotation.Degrees;

            transforms.SetLocalPositionNoLerp(CPlayer, actor.LocalPosition + new Vector2(0, 0.5f));
            visuals.FrameUpdate(0.025f);
            distanceDuringFade = Vector2.Distance(transforms.GetMapCoordinates(cue.Effect).Position,
                transforms.GetMapCoordinates(CPlayer).Position);

            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var enabled = cfg.GetCVar(ArcaneCVars.InteractionFeedback);
            try
            {
                cfg.SetCVar(ArcaneCVars.InteractionFeedback, false);
                visuals.FrameUpdate(0);
                removedWhenDisabled = CEntMan.IsQueuedForDeletion(cue.Effect);
            }
            finally
            {
                cfg.SetCVar(ArcaneCVars.InteractionFeedback, enabled);
                CEntMan.DeleteEntity(cue.Effect);
            }
        });

        Assert.That(elapsed, Is.LessThan(0.3f), "The captured effect must still be moving when sampled.");
        Assert.That(noRotation, Is.False);
        if (grab)
        {
            Assert.That(mirror, Is.True, "The left and right thumbs must point inward.");
            Assert.That(rightTurn, Is.EqualTo(-45).Within(0.001));
        }
        Assert.That(pointingTowardActor, Is.LessThan(-0.99f), "The fists must face away from the pulling actor.");
        Assert.That(middleTurn, Is.EqualTo(expectedMiddleTurn).Within(0.001));
        Assert.That(Math.Abs(middleTurn), Is.InRange(0.001, (grab ? 45 : 60) - 0.001));
        Assert.That(leftTurn, Is.EqualTo(grab ? 45 : -60).Within(0.001));
        Assert.That(distanceAtArrival, Is.LessThan(0.21f));
        Assert.That(distanceFromPrevious, Is.GreaterThan(0.5f));
        Assert.That(distanceDuringFade, Is.LessThan(0.21f));
        Assert.That(removedWhenDisabled, Is.True);
    }

    [Test]
    public async Task SwitchingAnEnergySwordDoesNotPublishHandFeedback()
    {
        var sword = await PlaceInHands("EnergySword");
        var received = 0;
        var network = (IEntityNetworkManager)CEntMan;
        void OnMessage(object? sender, object message)
        {
            if (message is InteractionFeedbackEvent cue && cue.User == Player)
                received++;
        }

        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await Server.WaitAssertion(() => Assert.That(
                Server.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>().TryActivate(ToServer(sword), SPlayer), Is.True));
            await RunSeconds(0.13f);
            await Server.WaitAssertion(() => Assert.That(
                Server.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>().TryDeactivate(ToServer(sword), SPlayer), Is.True));
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
            Assert.That(received, Is.Zero, "Switching held items must not publish any pull/grab hand cue.");
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PullAndGrabRetainTheSameTotalDuration(bool grab)
    {
        var target = await SpawnTarget("MobHuman");
        var cue = await ObservePull(target, grab ? GrabStage.Soft : null,
            grab ? InteractionFeedbackKind.Grab : InteractionFeedbackKind.Pull);
        await Client.WaitAssertion(() =>
        {
            var state = CEntMan.GetComponent<PullHandVisualComponent>(cue.Effect);
            var sprite = CEntMan.GetComponent<SpriteComponent>(cue.Effect);
            var visuals = Client.System<InteractionFeedbackVisualSystem>();
            try
            {
                visuals.FrameUpdate(0.25f - state.Elapsed);
                Assert.That(sprite.Color.A, Is.EqualTo(0.7f).Within(0.0001f), "Fading begins 0.05s before arrival.");
                Assert.That(sprite[0].Rotation.Degrees, Is.EqualTo(grab ? 37.5 : -50).Within(0.001),
                    "The wrist is still turning when fading begins.");
                visuals.FrameUpdate(0.05f);
                Assert.That(sprite.Color.A, Is.EqualTo(0.35f).Within(0.0001f));
                Assert.That(sprite[0].Rotation.Degrees, Is.EqualTo(grab ? 45 : -60).Within(0.001),
                    "The hands arrive halfway through the fade.");
                visuals.FrameUpdate(0.049f);
                Assert.That(CEntMan.IsQueuedForDeletion(cue.Effect), Is.False, "The cue must last until 0.35s.");
                visuals.FrameUpdate(0.002f);
                Assert.That(CEntMan.IsQueuedForDeletion(cue.Effect), Is.True, "The longer flight must not extend total lifetime.");
            }
            finally
            {
                CEntMan.DeleteEntity(cue.Effect);
            }
        });
    }

    [Test]
    public async Task FailedGrabStillShowsOnlyTheConfirmedPull()
    {
        await PlaceInHands("Wrench");
        var target = await SpawnTarget("MobHuman");
        await ObservePull(target, GrabStage.Suffocate, InteractionFeedbackKind.Pull);
    }

    [Test]
    public async Task SwitchingTargetsPrefersTheNewGrabOverReleaseFeedback()
    {
        var first = await Spawn("MobHuman");
        var second = await SpawnTarget("MobHuman");
        var old = await ObservePull(first, null, InteractionFeedbackKind.Pull);
        // Let the first action's 0.12 s cooldown expire before starting the distinct switch action.
        await RunSeconds(0.13f);
        await Client.WaitPost(() =>
        {
            if (CEntMan.EntityExists(old.Effect))
                CEntMan.DeleteEntity(old.Effect);
        });
        await ObservePull(second, GrabStage.Soft, InteractionFeedbackKind.Grab);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StoppingPullDoesNotPublishAnotherCue(bool stopBeforeUpdate)
    {
        var target = await SpawnTarget("MobHuman");
        if (!stopBeforeUpdate)
            await ObservePull(target, null, InteractionFeedbackKind.Pull);

        var network = (IEntityNetworkManager) CEntMan;
        var received = 0;
        void OnMessage(object? sender, object message)
        {
            if (message is InteractionFeedbackEvent cue && cue.User == Player)
                received++;
        }
        var stopped = false;
        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await Server.WaitPost(() =>
            {
                var pulling = Server.System<PullingSystem>();
                var uid = ToServer(target);
                if (stopBeforeUpdate)
                    pulling.TryStartPull(SPlayer, uid);
                stopped = pulling.TryStopPull(uid, SEntMan.GetComponent<PullableComponent>(uid), SPlayer, ignoreGrab: true);
            });
            await Server.WaitRunTicks(1);
            await RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }
        Assert.That(stopped, Is.True);
        Assert.That(received, Is.Zero, "Releasing a pull must not look like a new pull in the opposite direction.");
    }
}
// Arcane-End
