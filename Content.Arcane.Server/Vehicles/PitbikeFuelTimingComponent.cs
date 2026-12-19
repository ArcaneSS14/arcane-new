namespace Content.Arcane.Server.Vehicles;

/// <summary>
/// Preserves time until the next fuel pulse after the engine is stopped.
/// </summary>
[RegisterComponent]
public sealed partial class PitbikeFuelTimingComponent : Component
{
    /// <summary>
    /// Remaining running time before the next fuel pulse, not an absolute deadline.
    /// </summary>
    public TimeSpan Remaining;
}
