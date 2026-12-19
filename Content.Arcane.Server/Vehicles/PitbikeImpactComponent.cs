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
    /// Applied chassis damage share that must accumulate on one wheel to break it.
    /// </summary>
    [DataField]
    public float WheelDamageLimit = 25f;

    internal float FrontWheelDamage;
    internal float RearWheelDamage;
    [AutoPausedField]
    internal TimeSpan NextImpact;
}
