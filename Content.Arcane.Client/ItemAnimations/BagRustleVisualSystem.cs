using Content.Arcane.Shared.ItemAnimations;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Inventory.Events;
using Robust.Client.ComponentTrees;
using Robust.Shared.Timing;
using Content.Arcane.Common.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Animates a bag's sprite while it opens or while items move in or out.
/// </summary>
public sealed partial class BagRustleVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ItemPlacementVisualSystem _placement = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const float SquashDuration = 0.15f;
    private const float ReturnDuration = 0.2f;
    private const float Duration = SquashDuration + ReturnDuration;
    private const float OpeningTurnDuration = 0.2f;
    private const float OpeningReturnDuration = 0.8f;
    private const float OpeningDuration = OpeningTurnDuration + OpeningReturnDuration;
    private static readonly Vector2 SquashScale = new(1.1f, 0.9f);

    private readonly HashSet<EntityUid> _active = [];
    private readonly List<EntityUid> _finished = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeAllEvent<BagRustledEvent>(OnRustled);
        SubscribeLocalEvent<BagRustleComponent, HeldVisualsUpdatedEvent>(OnHeldVisuals);
        SubscribeLocalEvent<BagRustleComponent, EquipmentVisualsUpdatedEvent>(OnEquipmentVisuals);
        SubscribeLocalEvent<BagRustleComponent, GotUnequippedHandEvent>(OnUnequippedHand);
        SubscribeLocalEvent<BagRustleComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<BagRustleComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BagRustleComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
    }

    private void OnRustled(BagRustledEvent args)
    {
        if (!_cfg.GetCVar(ArcaneCVars.ItemAnimations) || !_timing.IsFirstTimePredicted ||
            !TryGetEntity(args.Storage, out var uid) ||
            !HasComp<BagRustleComponent>(uid) || TerminatingOrDeleted(uid))
            return;
        var state = EnsureComp<BagRustleVisualComponent>(uid.Value);
        if (args.Opening)
        {
            _placement.Cancel(uid.Value);
            state.OpeningElapsed = 0;
            state.OpeningStart = state.OpeningRotation;
            state.OpeningTarget = Angle.FromDegrees(_random.Next(2) == 0 ? -25 : 25);
            _active.Add(uid.Value);
        }
        else
            Start(uid.Value, state, args.Removing);
    }

    private void Start(EntityUid uid, BagRustleVisualComponent state, bool removing)
    {
        state.Elapsed = 0;
        _placement.Cancel(uid);
        state.StartScale = state.Scale;
        state.Removing = removing;
        _active.Add(uid);
    }

    private void OnHeldVisuals(Entity<BagRustleComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        Bind(ent, args.User, args.RevealedLayers);
    }

    private void OnEquipmentVisuals(Entity<BagRustleComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        Bind(ent, args.Equipee, args.RevealedLayers);
    }

    private void Bind(EntityUid uid, EntityUid owner, HashSet<string> keys)
    {
        var state = EnsureComp<BagRustleVisualComponent>(uid);
        if (state.LayerOwner != owner)
            StopOpening(uid, state);
        RestoreLayers(state);
        state.LayerOwner = owner;
        if (!TryComp<SpriteComponent>(owner, out var sprite))
            return;

        foreach (var key in keys)
        {
            if (!_sprites.LayerMapTryGet((owner, sprite), key, out var index, false) ||
                sprite[index] is not SpriteComponent.Layer layer)
                continue;

            state.Layers.Add((key, layer));
            _sprites.LayerSetScale(layer, layer.Scale * state.Scale);
        }
    }

    private void OnUnequippedHand(Entity<BagRustleComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (TryComp<BagRustleVisualComponent>(ent, out var state))
        {
            StopOpening(ent, state);
            RestoreLayers(state);
        }
    }

    private void OnUnequipped(Entity<BagRustleComponent> ent, ref GotUnequippedEvent args)
    {
        if (TryComp<BagRustleVisualComponent>(ent, out var state))
        {
            StopOpening(ent, state);
            RestoreLayers(state);
        }
    }

    private void OnInserted(Entity<BagRustleComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (_timing.IsFirstTimePredicted && TryComp<BagRustleVisualComponent>(ent, out var state))
            StopOpening(ent, state);
    }

    private void StopOpening(EntityUid uid, BagRustleVisualComponent state)
    {
        var rotated = state.OpeningRotation != Angle.Zero;
        ApplyOpeningRotation(uid, state, Angle.Zero);
        state.OpeningElapsed = OpeningDuration;
        if (state.Elapsed < Duration)
            return;

        _active.Remove(uid);
        if (rotated)
            RefreshBounds(uid);
    }

    private void ApplyOpeningRotation(EntityUid uid, BagRustleVisualComponent state, Angle rotation)
    {
        if (rotation == state.OpeningRotation)
            return;
        // Opening owns only the item's own sprite; held/equipped layers never receive its rotation.
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprites.SetRotation((uid, sprite), sprite.Rotation + rotation - state.OpeningRotation);
        state.OpeningRotation = rotation;
    }

    private void ApplyScale(EntityUid uid, BagRustleVisualComponent state, Vector2 scale)
    {
        if (scale == state.Scale)
            return;
        var ratio = scale / state.Scale;
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprites.SetScale((uid, sprite), sprite.Scale * ratio);
        ApplyLayers(state, ratio);
        state.Scale = scale;
    }

    private void RestoreLayers(BagRustleVisualComponent state)
    {
        ApplyLayers(state, Vector2.One / state.Scale);
        state.Layers.Clear();
        state.LayerOwner = null;
    }

    private void ApplyLayers(BagRustleVisualComponent state, Vector2 ratio)
    {
        if (state.LayerOwner is not { } owner || !TryComp<SpriteComponent>(owner, out var sprite))
            return;

        foreach (var (key, layer) in state.Layers)
        {
            // Rebuilds may remove/reuse a key before its notification reaches us.
            if (_sprites.LayerMapTryGet((owner, sprite), key, out var index, false) &&
                ReferenceEquals(sprite[index], layer))
                _sprites.LayerSetScale(layer, layer.Scale * ratio);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_active.Count == 0)
            return;
        var enabled = _cfg.GetCVar(ArcaneCVars.ItemAnimations);
        _finished.Clear();
        foreach (var uid in _active)
        {
            if (!TryComp<BagRustleVisualComponent>(uid, out var state) || TerminatingOrDeleted(uid))
            {
                _finished.Add(uid);
                continue;
            }

            if (!enabled)
            {
                ApplyScale(uid, state, Vector2.One);
                ApplyOpeningRotation(uid, state, Angle.Zero);
                state.Elapsed = Duration;
                state.OpeningElapsed = OpeningDuration;
            }
            else
            {
                if (state.Elapsed < Duration)
                {
                    state.Elapsed = Math.Min(Duration, state.Elapsed + frameTime);
                    ApplyScale(uid, state, GetScale(state.Elapsed, state.StartScale, state.Removing));
                }
                if (state.OpeningElapsed < OpeningDuration)
                {
                    state.OpeningElapsed = Math.Min(OpeningDuration, state.OpeningElapsed + frameTime);
                    ApplyOpeningRotation(uid, state,
                        GetOpeningRotation(state.OpeningElapsed, state.OpeningStart, state.OpeningTarget));
                }
            }

            if (state.Elapsed >= Duration && state.OpeningElapsed >= OpeningDuration)
            {
                RefreshBounds(uid);
                _finished.Add(uid);
            }
        }

        foreach (var uid in _finished)
            _active.Remove(uid);
    }

    private void RefreshBounds(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid) && TryComp<SpriteComponent>(uid, out var sprite))
            _spriteTree.QueueTreeUpdate((uid, sprite));
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);

    /// <summary>
    /// Builds the BlueMoon opening jiggle: a 25-degree turn over 0.2 seconds and an elastic return over 0.8 seconds.
    /// </summary>
    public static Angle GetOpeningRotation(float elapsed, Angle start, Angle target)
    {
        elapsed = Math.Clamp(elapsed, 0, OpeningDuration);
        return elapsed < OpeningTurnDuration
            ? start + (target - start) * Easings.InBack(elapsed / OpeningTurnDuration)
            : target * (1 - Easings.OutElastic((elapsed - OpeningTurnDuration) / OpeningReturnDuration));
    }

    /// <summary>
    /// Calculates the current bag scale, starting from the previous effect's last scale when interrupted.
    /// </summary>
    public static Vector2 GetScale(float elapsed, Vector2 startScale, bool removing = false)
    {
        elapsed = Math.Clamp(elapsed, 0, Duration);
        var target = removing ? new Vector2(SquashScale.Y, SquashScale.X) : SquashScale;
        return elapsed < SquashDuration
            ? Vector2.Lerp(startScale, target, Smooth(elapsed / SquashDuration))
            : Vector2.Lerp(target, Vector2.One, Smooth((elapsed - SquashDuration) / ReturnDuration));
    }

    private void OnShutdown(Entity<BagRustleComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<BagRustleVisualComponent>(ent, out var state))
        {
            StopOpening(ent, state);
            RestoreLayers(state);
            if (state.Scale != Vector2.One && TryComp<SpriteComponent>(ent, out var sprite))
            {
                _sprites.SetScale((ent.Owner, sprite), sprite.Scale / state.Scale);
                RefreshBounds(ent);
            }
            if (!TerminatingOrDeleted(ent))
                RemCompDeferred<BagRustleVisualComponent>(ent);
        }
        _active.Remove(ent);
    }
}
