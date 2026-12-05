using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.ItemAnimations;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;
using Content.Shared.Stealth.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Spawners;
using Robust.Shared.Containers;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Directional hand cues for confirmed pulls and grabs.
/// </summary>
public sealed partial class InteractionFeedbackVisualSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    private const float PullDuration = 0.35f;
    private const float PullMovementTime = 0.3f;
    private const float PullFadeTime = 0.1f;
    private const float PullFadeStart = PullDuration - PullFadeTime;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<InteractionFeedbackEvent>(OnFeedback);
    }

    private void OnFeedback(InteractionFeedbackEvent args)
    {
        if (args.Kind is not (InteractionFeedbackKind.Pull or InteractionFeedbackKind.Grab) ||
            !_cfg.GetCVar(ArcaneCVars.InteractionFeedback) ||
            !TryGetEntity(args.User, out var user) ||
            !TryComp<SpriteComponent>(user, out var userSprite) || !userSprite.Visible ||
            (TryComp<StealthComponent>(user, out var stealth) && stealth.Enabled))
            return;

        var target = GetCoordinates(args.Target);
        if (!target.IsValid(EntityManager))
            return;
        var startMap = _transform.GetMapCoordinates(user.Value);
        var endMap = _transform.ToMapCoordinates(target);
        if (startMap.MapId != endMap.MapId || Vector2.DistanceSquared(startMap.Position, endMap.Position) > 4f)
            return;

        CreatePullHands(user.Value, target, args.Kind == InteractionFeedbackKind.Grab);
    }

    private void CreatePullHands(EntityUid user, EntityCoordinates target, bool pair)
    {
        var start = target.Offset(new Vector2(0, 0.15f));
        var effect = Spawn("clientsideclone", start);
        var state = EnsureComp<PullHandVisualComponent>(effect);
        state.User = user;
        state.Start = start;
        state.Paired = pair;
        EnsureComp<TimedDespawnComponent>(effect).Lifetime = 0.5f;
        var sprite = Comp<SpriteComponent>(effect);
        var fist = new SpriteSpecifier.Rsi(new ResPath("Effects/arcs.rsi"), "fist");
        var left = _sprites.AddLayer((effect, sprite), fist);
        if (pair)
        {
            var right = _sprites.AddLayer((effect, sprite), fist);
            _sprites.LayerSetOffset((effect, sprite), left, new Vector2(-0.12f, 0));
            _sprites.LayerSetOffset((effect, sprite), right, new Vector2(0.12f, 0));
            // The source fist's thumb is on its left: mirror the left hand to face inward.
            _sprites.LayerSetScale((effect, sprite), left, new Vector2(-1, 1));
        }
        _sprites.SetDrawDepth((effect, sprite), (int) DrawDepth.Effects);
        _sprites.SetScale((effect, sprite), new Vector2(0.8f));
        _sprites.SetColor((effect, sprite), Color.White.WithAlpha(0.7f));
        sprite.NoRotation = false;
        // Coincident positions have no direction: invert the actor's facing, then retain the last valid angle.
        _transform.SetWorldRotationNoLerp(effect, _transform.GetWorldRotation(user) + Angle.FromDegrees(180));
        UpdatePullHands(effect, state, sprite);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<PullHandVisualComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var state, out var sprite))
        {
            state.Elapsed += frameTime;
            UpdatePullHands(uid, state, sprite);
        }
    }

    private void UpdatePullHands(EntityUid uid, PullHandVisualComponent state, SpriteComponent sprite)
    {
        if (state.Elapsed >= PullDuration || !_cfg.GetCVar(ArcaneCVars.InteractionFeedback) ||
            !state.Start.IsValid(EntityManager) || TerminatingOrDeleted(state.User) ||
            !TryComp(state.Start.EntityId, out TransformComponent? startTransform) ||
            !TryComp<SpriteComponent>(state.User, out var userSprite) || !userSprite.Visible ||
            _containers.IsEntityInContainer(state.User) ||
            (TryComp<StealthComponent>(state.User, out var stealth) && stealth.Enabled))
        {
            QueueDel(uid);
            return;
        }

        var actor = _transform.GetMapCoordinates(state.User);
        if (startTransform.MapID != actor.MapId)
        {
            QueueDel(uid);
            return;
        }

        var end = _transform.ToCoordinates((state.Start.EntityId, startTransform), actor).Position + new Vector2(0, 0.15f);
        var remaining = 1f - Math.Clamp(state.Elapsed / PullMovementTime, 0, 1);
        var progress = 1f - remaining * remaining * remaining;
        var position = Vector2.Lerp(state.Start.Position, end, progress);
        _transform.SetLocalPositionNoLerp(uid, position);
        var direction = end - state.Start.Position;
        if (direction.LengthSquared() > 0.0001f)
            _transform.SetLocalRotationNoLerp(uid, direction.ToAngle() - Angle.FromDegrees(90));

        // Turn evenly throughout movement; position easing must not rush the wrist turn.
        var turnProgress = Math.Clamp(state.Elapsed / PullMovementTime, 0, 1);
        _sprites.LayerSetRotation((uid, sprite), 0, Angle.FromDegrees((state.Paired ? 45 : -60) * turnProgress));
        if (state.Paired)
            _sprites.LayerSetRotation((uid, sprite), 1, Angle.FromDegrees(-45 * turnProgress));

        var alpha = 0.7f * (1f - Math.Clamp((state.Elapsed - PullFadeStart) / PullFadeTime, 0, 1));
        _sprites.SetColor((uid, sprite), Color.White.WithAlpha(alpha));
    }
}
