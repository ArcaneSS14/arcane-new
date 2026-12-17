using System.Linq;
using Content.Arcane.Shared.EnvironmentThemes;
using Content.Shared.Doors.Components;
using Robust.Client.Animations;
using Robust.Shared.Graphics.RSI;

namespace Content.Arcane.Client.EnvironmentThemes;

public sealed partial class EnvironmentThemeSystem
{
    private void ApplyFacadeAlignment(Entity<SpriteComponent> entity, EnvironmentThemeBaselineComponent baseline,
        AirlockThemeRule? rule, RSI? body, RSI? effects)
    {
        if (rule?.SnapCardinals is not { } snap)
        {
            foreach (var (layer, strategy) in baseline.OriginalLayerStrategies)
            {
                if (entity.Comp.AllLayers.Any(existing => ReferenceEquals(existing, layer)))
                    _sprite.LayerSetRenderingStrategy(layer, strategy);
            }
            baseline.OriginalLayerStrategies.Clear();
            if (baseline.OriginalGranularLayersRendering is { } original)
                _sprite.SetGranularLayersRendering(entity.AsNullable(), original);
            baseline.OriginalGranularLayersRendering = null;
            return;
        }

        baseline.OriginalGranularLayersRendering ??= entity.Comp.GranularLayersRendering;
        _sprite.SetGranularLayersRendering(entity.AsNullable(), true);
        var count = entity.Comp.AllLayers.Count();
        for (var i = 0; i < count; i++)
        {
            if (!_sprite.TryGetLayer(entity.AsNullable(), i, out var layer, false))
                continue;

            // Native directional welds, docking clamps and unrelated overlays retain their own strategy.
            var actual = layer.ActualRsi;
            var themed = actual != null && (actual == body || actual == effects)
                && actual.TryGetState(layer.State, out var state) && state.RsiDirections == RsiDirectionType.Dir1;
            if (!themed)
            {
                if (baseline.OriginalLayerStrategies.Remove(layer, out var original))
                    _sprite.LayerSetRenderingStrategy(layer, original);
                continue;
            }

            baseline.OriginalLayerStrategies.TryAdd(layer, layer.RenderingStrategy);
            var target = snap ? LayerRenderingStrategy.SnapToCardinals : LayerRenderingStrategy.Default;
            if (layer.RenderingStrategy != target)
                _sprite.LayerSetRenderingStrategy(layer, target);
        }
    }

    private void ApplyDoorAnimations(EntityUid uid, EnvironmentThemeBaselineComponent baseline, bool themed, RSI? body)
    {
        if (!themed)
        {
            RestoreDoorAnimations(baseline);
            return;
        }
        if (!TryComp<DoorComponent>(uid, out var door))
            return;

        Wrap(door.OpeningAnimation as Animation, DoorComponent.OpenKey, door.OpeningSpriteState);
        Wrap(door.ClosingAnimation as Animation, DoorComponent.CloseKey, door.ClosingSpriteState);
        Wrap(door.DenyingAnimation as Animation, DoorComponent.DenyKey);
        Wrap(door.EmaggingAnimation as Animation, DoorComponent.EmagKey);
        return;

        void Wrap(Animation? animation, string key, string? bodyState = null)
        {
            if (animation == null || animation.Length <= TimeSpan.Zero)
                return;
            if (!baseline.NativeDoorAnimationLengths.TryGetValue(animation, out var nativeLength))
                baseline.NativeDoorAnimationLengths.Add(animation, nativeLength = animation.Length);

            // Old airlocks have a 0.6s clip, whereas the modern controller defaults to 0.8s. Do not slow
            // those clips down. Longer clips still fit the native window without cutting off their end.
            var length = nativeLength;
            if (body != baseline.NativeBaseRsi && bodyState != null && body != null
                && body.TryGetState(bodyState, out var state) && state.IsAnimated && state.AnimationLength > 0)
                length = TimeSpan.FromSeconds(Math.Min(nativeLength.TotalSeconds, state.AnimationLength));
            animation.Length = length;

            for (var i = 0; i < animation.AnimationTracks.Count; i++)
            {
                if (animation.AnimationTracks[i] is not AnimationTrackSpriteFlick source
                    || source.KeyFrames.Count != 1 || source.KeyFrames[0].KeyTime != 0f)
                    continue;

                // Preserve the animation object and track indices: live engine playback retains its unscaled clock.
                var replacement = new ThemedDoorFlickTrack(_sprite, animation, key, i, source);
                animation.AnimationTracks[i] = replacement;
                baseline.DoorAnimationTracks.Add(replacement);
            }
        }
    }

    private static void RestoreDoorAnimations(EnvironmentThemeBaselineComponent baseline)
    {
        foreach (var track in baseline.DoorAnimationTracks)
            track.Restore();
        baseline.DoorAnimationTracks.Clear();
        foreach (var (animation, length) in baseline.NativeDoorAnimationLengths)
            animation.Length = length;
        baseline.NativeDoorAnimationLengths.Clear();
    }

    private void OnDoorAnimationStarted(Entity<EnvironmentThemeBaselineComponent> entity, ref AnimationStartedEvent args)
    {
        // AnimationPlayer seeds its sealed SpriteFlick type itself; seed our normalized tracks in the same frame.
        foreach (var track in entity.Comp.DoorAnimationTracks)
        {
            if (track.Key == args.Key)
                track.AdvancePlayback(entity.Owner, 0, 0f, 0f);
        }
    }
}
