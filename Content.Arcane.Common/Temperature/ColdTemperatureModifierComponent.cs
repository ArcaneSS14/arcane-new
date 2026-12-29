namespace Content.Arcane.Common.Temperature;

[RegisterComponent]
public sealed partial class ColdTemperatureModifierComponent : Component
{
    [DataField]
    public float ThresholdOffset;

    [DataField]
    public float DamageMultiplier = 1f;
}
