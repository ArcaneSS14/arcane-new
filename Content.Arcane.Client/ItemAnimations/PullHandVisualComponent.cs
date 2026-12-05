using Robust.Shared.Map;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>Owns only the short hand cue that follows a puller's current position.</summary>
[RegisterComponent]
[Access(typeof(InteractionFeedbackVisualSystem))]
public sealed partial class PullHandVisualComponent : Component
{
    public EntityUid User;
    public EntityCoordinates Start;
    public float Elapsed;
    public bool Paired;
}
