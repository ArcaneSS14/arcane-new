namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>
/// Server-side rate limit for cosmetic interaction feedback.
/// </summary>
[RegisterComponent]
public sealed partial class InteractionFeedbackComponent : Component
{
    public TimeSpan NextEffect;
}
