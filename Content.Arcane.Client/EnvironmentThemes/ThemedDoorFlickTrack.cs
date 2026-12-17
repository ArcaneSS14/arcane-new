using Robust.Client.Animations;

namespace Content.Arcane.Client.EnvironmentThemes;

/// <summary>
/// Fits a complete themed RSI clip into the existing door visual window, without changing door timing.
/// The returned playback clock remains in controller seconds, including across live theme changes.
/// </summary>
internal sealed class ThemedDoorFlickTrack(
    SpriteSystem sprites,
    Animation animation,
    string key,
    int index,
    AnimationTrackSpriteFlick source) : AnimationTrack
{
    public string Key { get; } = key;

    public override (int KeyFrameIndex, float FramePlayingTime) InitPlayback() => source.InitPlayback();

    public override (int KeyFrameIndex, float FramePlayingTime) AdvancePlayback(
        object context, int prevKeyFrameIndex, float prevPlayingTime, float frameTime)
    {
        var elapsed = prevPlayingTime + frameTime;
        var uid = (EntityUid) context;
        SpriteComponent.Layer? layer;
        var found = source.LayerKey switch
        {
            Enum layerKey => sprites.TryGetLayer(uid, layerKey, out layer, false),
            string layerKey => sprites.TryGetLayer(uid, layerKey, out layer, false),
            int layerIndex => sprites.TryGetLayer(uid, layerIndex, out layer, false),
            _ => Missing(out layer),
        };
        if (!found || layer?.ActualRsi is not { } rsi || !rsi.TryGetState(source.KeyFrames[0].State, out var state))
            return (0, elapsed);

        var scaled = elapsed * state.AnimationLength / (float) animation.Length.TotalSeconds;
        source.AdvancePlayback(context, 0, 0f, scaled);
        return (0, elapsed);
    }

    public void Restore()
    {
        if (index < animation.AnimationTracks.Count && ReferenceEquals(animation.AnimationTracks[index], this))
            animation.AnimationTracks[index] = source;
    }

    private static bool Missing(out SpriteComponent.Layer? layer)
    {
        layer = null;
        return false;
    }
}
