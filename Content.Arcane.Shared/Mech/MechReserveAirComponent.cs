using Content.Shared.Atmos;

namespace Content.Arcane.Shared.Mech;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MechReserveAirComponent : Component
{
    // Let ordinary intake keep a pressurized cabin full. The reserve covers the shortfall in vacuum.
    [DataField]
    public float CabinPressure = Atmospherics.OneAtmosphere * 0.9f;

    [AutoPausedField]
    public TimeSpan? NextRegulation;
}
