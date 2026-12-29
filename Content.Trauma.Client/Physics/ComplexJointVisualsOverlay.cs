// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Physics.ComplexJoint;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
// Arcane-Start
using Robust.Client.Timing;
using Robust.Shared.Map;
// Arcane-End

namespace Content.Trauma.Client.Physics;

public sealed class ComplexJointVisualsOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    private readonly IEntityManager _entManager;

    private readonly SpriteSystem _sprite;
    private readonly TransformSystem _transform;
    private readonly IGameTiming _timing;

    private readonly ShaderInstance _unshadedShader;

    public static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";

    public ComplexJointVisualsOverlay(IEntityManager entManager, IPrototypeManager prototype, IGameTiming timing)
    {
        ZIndex = 5;

        _entManager = entManager;

        _timing = timing;

        _sprite = entManager.System<SpriteSystem>();
        _transform = entManager.System<TransformSystem>();

        _unshadedShader = prototype.Index(Unshaded).Instance();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;

        var xformQuery = _entManager.GetEntityQuery<TransformComponent>();
        var query = _entManager.EntityQueryEnumerator<ComplexJointVisualsComponent, TransformComponent>();
        handle.UseShader(_unshadedShader);
        var curTime = _timing.CurTime;
        while (query.MoveNext(out var uid, out var beam, out var xform))
        {
            var coords = _transform.GetMapCoordinates(uid, xform);

            foreach (var (netTarget, data) in beam.Data)
            {
                if (!_entManager.TryGetEntity(netTarget, out var target) ||
                    !xformQuery.TryComp(target.Value, out var targetXform))
                    continue;

                var targetCoords = _transform.GetMapCoordinates(target.Value, targetXform);

                if (targetCoords.MapId != coords.MapId)
                    continue;

                var ourPos = coords.Position;
                var targetPos = targetCoords.Position;

                // Arcane-Start: Animate a fixed endpoint back to its live origin using the beam's native lifetime.
                var visualTime = curTime;
                if (data.RetractFrom is { } retractFrom)
                {
                    if (data.CreationTime is not { } startTime || data.Duration is not { } duration ||
                        duration <= TimeSpan.Zero || !_entManager.TryGetEntity(retractFrom.NetEntity, out var anchor) ||
                        !xformQuery.HasComp(anchor.Value))
                        continue;

                    var retractCoordinates = _transform.ToMapCoordinates(new EntityCoordinates(anchor.Value, retractFrom.Position));
                    if (retractCoordinates.MapId != coords.MapId)
                        continue;

                    if (_timing is IClientGameTiming clientTiming && clientTiming.LastProcessedTick < _timing.CurTick)
                    {
                        // Replicated beams follow the received state timeline, not locally predicted time.
                        var predictedTicks = (long) _timing.CurTick.Value - clientTiming.LastProcessedTick.Value;
                        visualTime -= TimeSpan.FromTicks(_timing.TickPeriod.Ticks * predictedTicks);
                    }

                    var progress = (float) Math.Clamp((visualTime - startTime) / duration, 0.0, 1.0);
                    if (progress >= 1f)
                        continue;

                    targetPos = Vector2.Lerp(retractCoordinates.Position, ourPos, progress);
                    var offset = targetPos - ourPos;
                    if (data.MaxRange is { } retractRange && offset.LengthSquared() > retractRange * retractRange)
                        targetPos = ourPos + Vector2.Normalize(offset) * retractRange;
                }
                // Arcane-End

                if (data.ReverseBeam)
                    (ourPos, targetPos) = (targetPos, ourPos);

                var dir = targetPos - ourPos;
                var dirLength = dir.Length();
                // Arcane-Start: Keep opted-in leads visible at their range boundary until authoritative replacement.
                if (data.ClipToMaxRange && data.RetractFrom == null &&
                    data.MaxRange is { } maxRange && dirLength > maxRange)
                {
                    if (maxRange <= 0f || !float.IsFinite(dirLength))
                        continue;

                    dir *= maxRange / dirLength;
                    dirLength = maxRange;
                    if (data.ReverseBeam)
                        ourPos = targetPos - dir;
                    else
                        targetPos = ourPos + dir;
                }
                // Arcane-End
                var length = dirLength / data.Scale.Y;
                if (length <= 0.01f)
                    continue;

                var time = visualTime - (data.CreationTime ?? TimeSpan.Zero); // Arcane-Edit: curTime > visualTime
                if (time < TimeSpan.Zero)
                    time = TimeSpan.Zero;

                var texture = _sprite.GetFrame(data.Sprite, time);
                var textureSize = (Vector2) texture.Size;
                var realY = textureSize.Y / EyeManager.PixelsPerMeter;
                var realX = textureSize.X / EyeManager.PixelsPerMeter;

                var segments = (int) MathF.Ceiling(length / realY);

                if (segments == 0)
                    continue;

                var trueLength = segments * realY;
                if (GetStartOrEndRealY(data.StartSprite) is { } realStartY)
                    trueLength += realStartY - realY;
                if ((data.StartSprite == null || segments > 1) &&
                    GetStartOrEndRealY(data.EndSprite) is { } realEndY)
                    trueLength += realEndY - realY;

                if (trueLength <= 0.01f)
                    continue;

                segments = (int) MathF.Ceiling(trueLength / realY);

                var ratio = length / trueLength;
                var normalized = dir / dirLength;
                var angle = normalized.ToWorldAngle() + Angle.FromDegrees(180);
                var modifiedY = realY * ratio;
                var size = new Vector2(realX, modifiedY);
                var extraLen = 0f;

                var scaleMatrix = Matrix3Helpers.CreateScale(data.Scale);
                var worldMatrix = Matrix3Helpers.CreateTranslation(ourPos);
                var scaledWorld = Matrix3x2.Multiply(scaleMatrix, worldMatrix);
                handle.SetTransform(scaledWorld);
                for (var i = 0; i < segments; i++)
                {
                    Texture? tex = null;

                    if (i == 0 && data.StartSprite is { } start)
                        tex = _sprite.GetFrame(start, time);
                    else if (i == segments - 1 && data.EndSprite is { } end)
                        tex = _sprite.GetFrame(end, time);

                    (extraLen, var drawSize, var pos) =
                        GetData(tex, extraLen, realX, realY, i, size, normalized);

                    var quad = Box2.CenteredAround(pos, drawSize);
                    var quadRotated = new Box2Rotated(quad, angle, pos);
                    handle.DrawTextureRect(tex ?? texture, quadRotated, data.Color);
                }

                // Arcane-Start: Keep the returning endpoint visible without a physical projectile entity.
                if (data.RetractFrom != null && data.RetractTip is { } tip)
                {
                    handle.SetTransform(Matrix3x2.Identity);
                    var tipTexture = _sprite.GetFrame(tip, time);
                    var tipSize = (Vector2) tipTexture.Size / EyeManager.PixelsPerMeter;
                    handle.DrawTextureRect(tipTexture, Box2.CenteredAround(targetPos, tipSize), data.RetractTipColor);
                }
                // Arcane-End
            }
        }

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private float? GetStartOrEndRealY(SpriteSpecifier? sprite)
    {
        if (sprite == null)
            return null;

        return (float) _sprite.Frame0(sprite).Size.Y / EyeManager.PixelsPerMeter;
    }

    private (float extraLen, Vector2 drawSize, Vector2 bottomLeft) GetData(Texture? tex,
        float extraLen,
        float realX,
        float realY,
        int i,
        Vector2 size,
        Vector2 normalized)
    {
        var x = realX;
        var y = realY;
        var newSize = size;

        if (tex != null)
        {
            var s = (Vector2) tex.Size;
            x = s.X / EyeManager.PixelsPerMeter;
            y = s.Y / EyeManager.PixelsPerMeter;
            newSize *= new Vector2(x / realX, y / realY);
        }

        var pos = normalized * (newSize.Y * (0.5f + i) + extraLen);
        return (extraLen + (newSize - size).Y, newSize, pos);
    }
}
