using Robust.Shared.Map;

namespace Content.Arcane.Client.ItemAnimations;

/// <summary>
/// Tracks a hand animation relative to the moving player who started a pull.
/// </summary>
[RegisterComponent]
[Access(typeof(InteractionFeedbackVisualSystem))]
public sealed partial class PullHandVisualComponent : Component
{
    public EntityUid User;
    public EntityCoordinates Start;
    public float Elapsed;
    public bool Paired;
}
