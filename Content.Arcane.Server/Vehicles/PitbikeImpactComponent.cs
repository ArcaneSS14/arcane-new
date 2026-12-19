namespace Content.Arcane.Server.Vehicles;

/// <summary>
/// Server-side impact thresholds and accumulated wheel damage for a pitbike.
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

    internal float PartImpactDamage;
    internal int BrokenParts;
    internal int ServicePart = -1;
    internal int ServiceRevision;
    internal PitbikeServiceStep ServiceStep;
    [AutoPausedField]
    internal TimeSpan NextImpact;
}
