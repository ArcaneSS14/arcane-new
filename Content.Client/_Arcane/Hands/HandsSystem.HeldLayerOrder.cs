using Content.Shared.Hands.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;

namespace Content.Client.Hands.Systems;

public sealed partial class HandsSystem
{
    [Dependency] private IEyeManager _handEye = default!;
    private Angle _previousHandViewRotation;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var viewRotation = _handEye.CurrentEye.Rotation;
        if (_previousHandViewRotation == viewRotation)
            return;

        _previousHandViewRotation = viewRotation;
        var query = EntityQueryEnumerator<HandsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var hands, out var sprite))
        {
            if (!sprite.EnableDirectionOverride)
                RefreshHeldLayerOrder((uid, hands), sprite);
        }
    }

    private HandLocation GetNearHandForProfile(EntityUid uid, SpriteComponent sprite)
    {
        var angle = sprite.EnableDirectionOverride
            ? sprite.DirectionOverride.ToAngle()
            : (TransformSystem.GetWorldRotation(uid) + _handEye.CurrentEye.Rotation).Reduced().FlipPositive();

        return SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle) switch
        {
            RsiDirection.East => HandLocation.Right,
            RsiDirection.West => HandLocation.Left,
            _ => HandLocation.Middle,
        };
    }

    private bool TryGetHandLayerRange(Entity<SpriteComponent> sprite, HandsComponent hands, HandLocation location,
        out int first, out int last)
    {
        first = int.MaxValue;
        last = -1;
        if (!hands.RevealedLayers.TryGetValue(location, out var keys))
            return false;

        foreach (var key in keys)
        {
            if (!_sprite.LayerMapTryGet(sprite.AsNullable(), key, out var index, false))
                continue;

            first = Math.Min(first, index);
            last = Math.Max(last, index);
        }
        return last >= 0;
    }

    private int ReserveHeldLayer(Entity<SpriteComponent> sprite, HandsComponent hands, HandLocation location, string key)
    {
        var near = GetNearHandForProfile(sprite.Owner, sprite.Comp);
        if (near != HandLocation.Middle && location != HandLocation.Middle && location != near
            && TryGetHandLayerRange(sprite, hands, near, out var first, out _)
            && !_sprite.LayerMapTryGet(sprite.AsNullable(), key, out _, false))
        {
            _sprite.AddBlankLayer(sprite, first);
            _sprite.LayerMapSet(sprite.AsNullable(), key, first);
            return first;
        }
        return _sprite.LayerMapReserve(sprite.AsNullable(), key);
    }

    private void OnHeldLayerFacingChanged(Entity<HandsComponent> ent, ref MoveEvent args)
    {
        if ((args.ParentChanged || args.OldRotation != args.NewRotation) && TryComp<SpriteComponent>(ent, out var sprite))
            RefreshHeldLayerOrder(ent, sprite);
    }

    private void RefreshHeldLayerOrder(Entity<HandsComponent> ent, SpriteComponent sprite)
    {
        if (!ent.Comp.ShowInHands || !ent.Comp.RevealedLayers.ContainsKey(HandLocation.Left) ||
            !ent.Comp.RevealedLayers.ContainsKey(HandLocation.Right))
            return;

        var near = GetNearHandForProfile(ent, sprite);
        if (near == HandLocation.Middle)
            return;

        var far = near == HandLocation.Right ? HandLocation.Left : HandLocation.Right;
        if (!TryGetHandLayerRange((ent, sprite), ent.Comp, near, out var firstNear, out _)
            || !TryGetHandLayerRange((ent, sprite), ent.Comp, far, out _, out var lastFar)
            || lastFar < firstNear)
            return;

        // Recreate just the far hand through the normal visual path so its map keys and displacement stay intact.
        foreach (var (id, hand) in ent.Comp.Hands)
        {
            if (hand.Location != far || !TryGetHeldItem(ent.AsNullable(), id, out var held))
                continue;

            UpdateHandVisuals((ent, ent.Comp, sprite), held.Value, id);
            break;
        }
    }
}
