namespace Content.Server._Arcane.GameTicking;

/// <summary>
/// Marks a mind created for observation that has not entered an active role or body.
/// Only deferred D-class admission may bypass the ordinary ghost return restrictions.
/// </summary>
[RegisterComponent]
public sealed partial class UnplayedObserverMindComponent : Component
{
    [DataField]
    public bool DeferredJob;
}
