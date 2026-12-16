using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.Sprites;

/// <summary>
/// Changes visual atlases without restarting inherited flick animations.
/// </summary>
public static class SpritePlaybackHelpers
{
    /// <summary>
    /// Restores elapsed playback against the destination atlas after the engine refreshes inherited layers.
    /// </summary>
    public static void SetBaseRsi(SpriteSystem sprites, Entity<SpriteComponent> entity, RSI? target)
    {
        if (entity.Comp.BaseRSI == target)
            return;
        List<(SpriteComponent.Layer Layer, float Time)>? playback = null;
        foreach (var layer in entity.Comp.LayerData)
        {
            if (layer.RSI == null && layer.State.IsValid && layer.AnimationTime > 0)
                (playback ??= []).Add((layer, layer.AnimationTime));
        }
        sprites.SetBaseRsi(entity.AsNullable(), target);
        if (playback == null)
            return;
        foreach (var (layer, time) in playback)
        {
            sprites.LayerSetAnimationTime(layer, time);
        }
    }
}
