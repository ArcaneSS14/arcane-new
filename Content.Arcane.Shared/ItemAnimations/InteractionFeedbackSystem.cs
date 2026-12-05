using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Stealth.Components;
using Content.Shared.Strip;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Content.Trauma.Common.MartialArts;

namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>Cosmetic feedback from confirmed state changes, never from an attempted click.</summary>
public sealed partial class InteractionFeedbackSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThievingSystem _thieving = default!;

    private readonly Dictionary<EntityUid, EntityUid> _pendingPullFeedback = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PullerComponent, PullStartedMessage>(OnPullStarted);
        SubscribeLocalEvent<PullerComponent, PullStoppedMessage>(OnPullStopped);
        SubscribeLocalEvent<PullerComponent, ComboAttackPerformedEvent>(OnGrab);
    }

    private void OnPullStarted(Entity<PullerComponent> ent, ref PullStartedMessage args)
    {
        // PullStarted is raised before TryStartPull attempts a combat grab.
        // Wait until that operation finishes so one confirmed action produces one cue.
        if (_net.IsServer && ent.Owner == args.PullerUid)
            _pendingPullFeedback[ent] = args.PulledUid;
    }

    private void OnGrab(Entity<PullerComponent> ent, ref ComboAttackPerformedEvent args)
    {
        if (!_net.IsServer || args.Type != ComboAttackType.Grab || args.Performer != ent.Owner ||
            ent.Comp.GrabStage == GrabStage.No || ent.Comp.Pulling != args.Target)
            return;

        _pendingPullFeedback.Remove(ent);
        Send(ent, args.Target, InteractionFeedbackKind.Grab);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pendingPullFeedback.Count == 0)
            return;

        foreach (var (user, target) in _pendingPullFeedback)
        {
            if (TryComp<PullerComponent>(user, out var puller) && puller.Pulling == target)
                Send(user, target, InteractionFeedbackKind.Pull);
        }
        _pendingPullFeedback.Clear();
    }

    public override void Shutdown()
    {
        _pendingPullFeedback.Clear();
        base.Shutdown();
    }

    private void OnPullStopped(Entity<PullerComponent> ent, ref PullStoppedMessage args)
    {
        // Cancelling before Update must also cancel the pending start cue. Release has no visual effect.
        if (_net.IsServer && ent.Owner == args.PullerUid)
            _pendingPullFeedback.Remove(ent);
    }

    private void Send(EntityUid user, EntityUid target, InteractionFeedbackKind kind)
    {
        // Server confirmation avoids replayed particles and effects on rejected predictions.
        if (!_net.IsServer || kind is not (InteractionFeedbackKind.Pull or InteractionFeedbackKind.Grab) ||
            TerminatingOrDeleted(user) || TerminatingOrDeleted(target) ||
            _thieving.IsStealthy(user) ||
            (TryComp<StealthComponent>(user, out var stealth) && stealth.Enabled) ||
            (TryComp<StealthComponent>(target, out var targetStealth) && targetStealth.Enabled) ||
            MetaData(user).VisibilityMask != MetaData(target).VisibilityMask ||
            _containers.IsEntityInContainer(user) ||
            (_containers.IsEntityInContainer(target) && !_hands.IsHolding(user, target)))
            return;

        var start = _transform.GetMapCoordinates(user);
        var end = _transform.GetMapCoordinates(target);
        if (start.MapId != end.MapId || Vector2.DistanceSquared(start.Position, end.Position) > 4f)
            return;

        var state = EnsureComp<InteractionFeedbackComponent>(user);
        if (_timing.CurTime < state.NextEffect)
            return;
        state.NextEffect = _timing.CurTime + TimeSpan.FromSeconds(0.12);

        // Keep coordinates on the map/grid, not parented to a hidden held item.
        var xform = Transform(user);
        var coords = _transform.ToCoordinates(xform.ParentUid.IsValid() ? xform.ParentUid : user, end);
        RaiseNetworkEvent(new InteractionFeedbackEvent(GetNetEntity(user), GetNetCoordinates(coords), kind), Filter.Pvs(user));
    }
}
