namespace Content.Shared.Temperature.Components;

[RegisterComponent]
public sealed partial class ColdTemperatureModifierComponent : Component
{
    /// <summary>
    /// Kelvin added to the entity's normal cold-damage threshold; zero leaves the threshold unchanged.
    /// </summary>
    [DataField]
    public float ThresholdOffset;

    /// <summary>
    /// Multiplier for damage from cold exposure. A value of 1 leaves damage unchanged.
    /// </summary>
    [DataField]
    public float DamageMultiplier = 1f;
}
