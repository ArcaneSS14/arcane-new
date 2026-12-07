using System.Numerics;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.Map;
using static Robust.Client.Animations.AnimationTrackProperty;

// Arcane-Start
using Content.Client.Graphics;
using Content.Shared.Stacks;
using Robust.Shared.Utility;
// Arcane-End

namespace Content.Client.Animations;

/// <summary>
///     System that handles animating an entity that a player has picked up.
/// </summary>
public sealed partial class EntityPickupAnimationSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private Content.Client.Stack.StackSystem _stacks = default!; // Arcane
    // Arcane-Start
    private readonly List<EntityUid> _completed = new();
    private readonly List<EntityUid> _readyToDelete = new();
    // Arcane-End

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(AnimationPlayerSystem)); // Arcane

        SubscribeLocalEvent<EntityPickupAnimationComponent, AnimationCompletedEvent>(OnEntityPickupAnimationCompleted);
    }

    private void OnEntityPickupAnimationCompleted(EntityUid uid, EntityPickupAnimationComponent component, AnimationCompletedEvent args)
    {
        // Arcane-Edit-Start
        if (component.Completed)
            return;
        component.Completed = true;
        _sprite.SetVisible(uid, false);
        _completed.Add(uid);
        // Arcane-Edit-End
    }

    // Arcane-Start
    public override void FrameUpdate(float frameTime)
    {
        // AnimationPlayer drops its finished entry on the following render frame. Deleting
        // metadata sooner leaves the component in its active list. A simulation-tick expiry
        // is also unsafe when rendering stalls, so completion owns the clone's lifetime.
        for (var i = _readyToDelete.Count - 1; i >= 0; i--)
        {
            var uid = _readyToDelete[i];
            var deleted = TerminatingOrDeleted(uid);
            if (!deleted && IsPaused(uid))
                continue;
            if (!deleted)
                Del(uid);
            _readyToDelete.RemoveSwap(i);
        }
        _readyToDelete.AddRange(_completed);
        _completed.Clear();
    }
    // Arcane-End

    /// <summary>
    ///     Animates a clone of an entity moving from one point to another before
    ///     being deleted.
    ///     Used when the player picks up an entity.
    /// </summary>
    public void AnimateEntityPickup(EntityUid uid, EntityCoordinates initial, Vector2 final, Angle initialAngle, EntityUid? storage = null, bool inserting = false, bool fromInventory = false, int? visualStackCount = null) // Arcane-Edit: pickup arguments > storage, direction, source context and transferred count
    {
        if (Deleted(uid) || !initial.IsValid(EntityManager))
            return;

        var metadata = MetaData(uid);

        if (IsPaused(uid, metadata))
            return;

        // Arcane-Edit-Start
        // Validate before allocating; otherwise sprite-less items leak a clone.
        if (!TryComp(uid, out SpriteComponent? sprite0))
            return;

        var profile = new PickupAnimationProfileEvent(initial, final, storage, inserting, fromInventory);
        RaiseLocalEvent(uid, ref profile);
        var animation = profile.Animation;
        if (profile.Suppress || animation == null)
            return;

        var animatableClone = Spawn("clientsideclone", profile.Initial);
        EnsureComp<EntityPickupAnimationComponent>(animatableClone);
        _metaData.SetEntityName(animatableClone, metadata.EntityName);
        // Arcane-Edit-End

        var sprite = Comp<SpriteComponent>(animatableClone);
        _sprite.CopySprite((uid, sprite0), (animatableClone, sprite));
        // Arcane-Start
        if (visualStackCount is { } count && TryComp<StackComponent>(uid, out var stack))
            _stacks.ApplyPickupAppearance((uid, stack), animatableClone, sprite, count);
        if (profile.Upright)
            sprite.NoRotation = true;
        if (profile.DrawDepth is { } drawDepth)
            _sprite.SetDrawDepth((animatableClone, sprite), drawDepth);
        // Arcane-End
        _sprite.SetVisible((animatableClone, sprite), true);
        _sprite.RemovePostShader((animatableClone, sprite), ContentPostShaderIds.InteractionOutline); // Arcane

        var animations = Comp<AnimationPlayerComponent>(animatableClone);

        // Arcane-Edit: tick-based TimedDespawn > render-frame completion and release above.
        _transform.SetLocalRotationNoLerp(animatableClone, initialAngle);

        // Arcane-Edit-Start: replace the inline legacy track with the selected item animation.
        _animations.Play(new Entity<AnimationPlayerComponent>(animatableClone, animations), animation, "fancy_pickup_anim");
        // Arcane-Edit-End
    }

    // Arcane-Start
    /// <summary>
    /// Builds the pickup tracks without allocating a visual entity.
    /// </summary>
    /// <param name="movementDuration">Flight duration in seconds.</param>
    public static Animation CreateAnimation(Vector2 start, Vector2 end, Vector2 scale, Angle rotation, Color color, float side,
        bool fadeOnArrival = false, float turnDegrees = 30f, bool settleGrowth = true, double movementDuration = 0.3)
    {
        var movementTime = (float) movementDuration;
        var animation = new Animation
        {
            Length = TimeSpan.FromSeconds(fadeOnArrival ? movementDuration : movementDuration + 0.1),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(TransformComponent),
                    Property = nameof(TransformComponent.LocalPosition),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(start, 0),
                        new KeyFrame(end, movementTime, Easings.InOutCubic)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Scale),
                    KeyFrames =
                    {
                        new KeyFrame(scale, 0),
                        new KeyFrame(scale * 0.4875f, movementTime, Easings.InOutCubic)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Rotation),
                    KeyFrames =
                    {
                        new KeyFrame(rotation, 0),
                        new KeyFrame(rotation + Angle.FromDegrees(side * turnDegrees), movementTime, Easings.InOutCubic)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    KeyFrames =
                    {
                        new KeyFrame(color, 0),
                        new KeyFrame(color.WithAlpha(fadeOnArrival ? 0 : color.A * 175f / 255f), movementTime, Easings.InOutCubic)
                    }
                }
            }
        };

        // Only a local hop keeps a settling phase after reaching its destination.
        if (!fadeOnArrival)
        {
            ((AnimationTrackComponentProperty) animation.AnimationTracks[0]).KeyFrames.Add(new KeyFrame(end, 0.1f));
            ((AnimationTrackComponentProperty) animation.AnimationTracks[1]).KeyFrames.Add(new KeyFrame(scale * (settleGrowth ? 0.7f : 0.4875f), 0.1f));
            ((AnimationTrackComponentProperty) animation.AnimationTracks[2]).KeyFrames.Add(new KeyFrame(rotation, 0.1f));
            ((AnimationTrackComponentProperty) animation.AnimationTracks[3]).KeyFrames.Add(new KeyFrame(color.WithAlpha(0), 0.1f));
        }
        return animation;
    }
    // Arcane-End
}
