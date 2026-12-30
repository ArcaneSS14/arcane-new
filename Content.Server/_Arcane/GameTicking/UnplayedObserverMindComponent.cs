namespace Content.Server._Arcane.GameTicking;

/// <summary>
/// Marks a mind created for observation that has not entered an active role or body.
/// Only deferred D-class admission may bypass the ordinary ghost return restrictions.
/// </summary>
[RegisterComponent]
public sealed partial class UnplayedObserverMindComponent : Component
{
    /// <summary>
    /// True if this observer was created for deferred job admission rather than a voluntary observer join.
    /// </summary>
    [DataField]
    public bool DeferredJob;
}
