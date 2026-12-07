using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.ItemAnimations;
using Content.Client.Animations;
using Content.Shared.Throwing;
using Robust.Client.Animations;
using Robust.Client.ComponentTrees;
using Robust.Client.Graphics;
using Robust.Shared.Animations;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using static Robust.Client.Animations.AnimationTrackProperty;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Animates the placed sprite, leaving physics and the real position untouched.
/// </summary>
public sealed partial class ItemPlacementVisualSystem : EntitySystem
{
    private const string AnimationKey = "arcane-item-placement";

    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<ItemPlacementAnimationEvent>(OnPlaced);
        SubscribeLocalEvent<ItemPlacementVisualComponent, AnimationCompletedEvent>(OnCompleted);
        SubscribeLocalEvent<ItemPlacementVisualComponent, AnimationStartedEvent>(OnStarted);
        SubscribeLocalEvent<ItemPlacementVisualComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<ItemPlacementVisualComponent, PickupAnimationProfileEvent>(OnPickup,
            before: new[] { typeof(ItemPickupProfileSystem) });
        SubscribeLocalEvent<ItemPlacementVisualComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ThrownItemComponent, ComponentStartup>(OnThrown);
        Subs.CVar(_cfg, ArcaneCVars.ItemAnimations, OnAnimationsChanged);
    }

    private void OnAnimationsChanged(bool enabled)
    {
        if (enabled)
            return;

        var query = AllEntityQuery<ItemPlacementVisualComponent>();
        while (query.MoveNext(out var uid, out _))
            Cancel(uid);
    }

    private void OnPlaced(ItemPlacementAnimationEvent args)
    {
        if (!_timing.IsFirstTimePredicted || !_cfg.GetCVar(ArcaneCVars.ItemAnimations) ||
            !TryGetEntity(args.Item, out var item) || TerminatingOrDeleted(item) ||
            !TryComp<SpriteComponent>(item, out var sprite) || !sprite.Visible ||
            sprite.GranularLayersRendering || HasComp<ThrownItemComponent>(item) ||
            _containers.IsEntityInContainer(item.Value))
            return;

        var initial = GetCoordinates(args.Initial);
        if (!initial.IsValid(EntityManager))
            return;
        var start = _transform.ToMapCoordinates(initial);
        var end = _transform.GetMapCoordinates(item.Value);
        if (start.MapId != end.MapId || Vector2.DistanceSquared(start.Position, end.Position) > 4f)
            return;

        Cancel(item.Value);
        // Avoid competing with an existing visual owner (e.g. floating or rustling).
        var player = EnsureComp<AnimationPlayerComponent>(item.Value);
        if (player.PlayingAnimationCount != 0 ||
            (TryComp<BagRustleVisualComponent>(item, out var rustle) && rustle.Scale != Vector2.One))
            return;

        var state = EnsureComp<ItemPlacementVisualComponent>(item.Value);
        state.Offset = sprite.Offset;
        state.Scale = sprite.Scale;
        state.Rotation = sprite.Rotation;
        state.Color = sprite.Color;
        state.Active = true;

        var side = _random.Next(2) == 0 ? -1f : 1f;
        var offset = start.Position - end.Position;
        if (offset.LengthSquared() < 0.01f)
            offset = (-_eye.CurrentEye.Rotation).RotateVec(new Vector2((_random.Next(2) == 0 ? -1f : 1f) * 6f / 32f, 10f / 32f));

        // Offset is expressed in the sprite's rendering basis, including rotated grids/cameras.
        var rotation = _transform.GetWorldRotation(item.Value);
        var basis = sprite.NoRotation ? -_eye.CurrentEye.Rotation : rotation;
        if (!sprite.NoRotation && sprite.SnapCardinals)
            basis -= (rotation + _eye.CurrentEye.Rotation).RoundToCardinalAngle();
        offset = (-basis).RotateVec(offset);

        _sprites.SetOffset((item.Value, sprite), state.Offset + offset);
        _sprites.SetScale((item.Value, sprite), state.Scale * 0.7f);
        _sprites.SetRotation((item.Value, sprite), state.Rotation + Angle.FromDegrees(side * 30));
        _sprites.SetColor((item.Value, sprite), state.Color.WithAlpha(0));
        _animations.Play((item.Value, player), CreateAnimation(state, offset, side), AnimationKey);
    }

    private static Animation CreateAnimation(ItemPlacementVisualComponent state, Vector2 offset, float side)
    {
        return new Animation
        {
            Length = TimeSpan.FromSeconds(0.3),
            AnimationTracks =
            {
                Track(nameof(SpriteComponent.Offset), state.Offset + offset, state.Offset),
                Track(nameof(SpriteComponent.Scale), state.Scale * 0.7f, state.Scale),
                Track(nameof(SpriteComponent.Rotation), state.Rotation + Angle.FromDegrees(side * 30), state.Rotation),
                Track(nameof(SpriteComponent.Color), state.Color.WithAlpha(0), state.Color)
            }
        };
    }

    private static AnimationTrackComponentProperty Track(string property, object start, object end)
    {
        return new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = property,
            InterpolationMode = AnimationInterpolationMode.Linear,
            KeyFrames = { new KeyFrame(start, 0), new KeyFrame(end, 0.3f, Easings.InOutCubic) }
        };
    }

    /// <summary>
    /// Restore before another effect or a pickup takes ownership of the sprite.
    /// </summary>
    public void Cancel(EntityUid uid)
    {
        if (!TryComp<ItemPlacementVisualComponent>(uid, out var state) || !state.Active)
            return;
        Restore(uid, state);
        _animations.Stop(uid, AnimationKey);
    }

    private void Restore(EntityUid uid, ItemPlacementVisualComponent state)
    {
        state.Active = false;
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        _sprites.SetOffset((uid, sprite), state.Offset);
        _sprites.SetScale((uid, sprite), state.Scale);
        _sprites.SetRotation((uid, sprite), state.Rotation);
        _sprites.SetColor((uid, sprite), state.Color);
        if (TerminatingOrDeleted(uid))
            return;

        // A position update can index the sprite while it is still shifted and scaled.
        _spriteTree.QueueTreeUpdate((uid, sprite));
        if (state.LifeStage == ComponentLifeStage.Running)
            RemCompDeferred<ItemPlacementVisualComponent>(uid);
    }

    private void OnCompleted(Entity<ItemPlacementVisualComponent> ent, ref AnimationCompletedEvent args)
    {
        if (args.Key == AnimationKey && ent.Comp.Active)
            Restore(ent, ent.Comp);
    }

    private void OnStarted(Entity<ItemPlacementVisualComponent> ent, ref AnimationStartedEvent args)
    {
        if (args.Key != AnimationKey)
            Cancel(ent);
    }

    private void OnInserted(Entity<ItemPlacementVisualComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        // State rollback temporarily returns a dropped item to its hand before replaying the drop.
        // A real insertion hides the sprite; completion still restores it if only a server state reaches us.
        if (_timing.IsFirstTimePredicted)
            Cancel(ent);
    }
    private void OnPickup(Entity<ItemPlacementVisualComponent> ent, ref PickupAnimationProfileEvent args) => Cancel(ent);
    private void OnShutdown(Entity<ItemPlacementVisualComponent> ent, ref ComponentShutdown args) => Cancel(ent);
    private void OnThrown(Entity<ThrownItemComponent> ent, ref ComponentStartup args) => Cancel(ent);
}
