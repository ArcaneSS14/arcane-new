namespace Content.Arcane.Server.Vehicles;

/// <summary>
/// Server-side impact thresholds, accumulated wear and service state for the engine, fork and wheels.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class PitbikeImpactComponent : Component
{
    /// <summary>
    /// Minimum closing speed in tiles per second at which a hard contact damages the bike.
    /// </summary>
    [DataField]
    public float MinimumDamageSpeed = 4.5f;

    /// <summary>
    /// Minimum closing speed in tiles per second at which a crash injures the driver.
    /// </summary>
    [DataField]
    public float RiderDamageSpeed = 5.5f;

    /// <summary>
    /// Minimum closing speed in tiles per second at which the hit structure takes damage.
    /// </summary>
    [DataField]
    public float StructureDamageSpeed = 5.5f;

    /// <summary>
    /// Impact damage that must accumulate before a random installed part breaks.
    /// </summary>
    [DataField]
    public float PartDamageLimit = 25f;

    /// <summary>
    /// Accumulated chassis impact damage toward failure of the next installed part.
    /// </summary>
    [DataField]
    internal float PartImpactDamage;

    /// <summary>
    /// Flags for failed serviceable parts, including the engine and fork, pending replacement.
    /// </summary>
    [DataField]
    internal int BrokenParts;
    [DataField]
    internal int ServicePart = -1;
    [DataField]
    internal int ServiceRevision;
    [DataField]
    internal PitbikeServiceStep ServiceStep;
    [AutoPausedField]
    internal TimeSpan NextImpact;
}
