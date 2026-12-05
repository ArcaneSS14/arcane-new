using Content.Shared.FixedPoint;

namespace Content.Arcane.Server.Chemistry;

/// <summary>
/// Enables dynamic buffer capacity for ChemMaster based on the first two
/// FitsInDispenser machine parts inserted during construction.
/// Capacity = sum(beaker.MaxVol) * Multiplier.
/// Contents transfer once after construction; MapInit only recalculates capacity.
/// </summary>
[RegisterComponent]
public sealed partial class ChemMasterBeakerCapacityComponent : Component
{
    [DataField]
    public float Multiplier = 10f;

    [DataField]
    public FixedPoint2 FallbackCapacity = FixedPoint2.New(1000);

    /// <summary>
    /// True after the one-time post-assembly transfer from construction beakers to buffer.
    /// Prevents repeated draining on subsequent events.
    /// </summary>
    public bool InitializedFromConstructionBeakers;
}
