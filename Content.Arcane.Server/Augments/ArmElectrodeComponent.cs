namespace Content.Arcane.Server.Augments;

[RegisterComponent]
public sealed partial class ArmElectrodeComponent : Component
{
    /// <summary>
    /// Energy consumption of the EMP effect applied to each silicon or cyborg struck by the electrode.
    /// </summary>
    [DataField]
    public float EmpEnergy = 1000f;

    /// <summary>
    /// Duration of the EMP's disabling effect on a silicon or cyborg struck by the electrode.
    /// </summary>
    [DataField]
    public TimeSpan EmpDuration = TimeSpan.FromSeconds(4);
}
