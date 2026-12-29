using Content.Client.Weapons.Ranged.Systems;

namespace Content.Client.Weapons.Ranged.Components;

/// <summary>
/// Visualizer for gun mag presence; can change states based on ammo count or toggle visibility entirely.
/// </summary>
[RegisterComponent, Access(typeof(GunSystem))]
public sealed partial class MagazineVisualsComponent : Component
{
    /// <summary>
    /// What RsiState we use.
    /// </summary>
    [DataField]
    public string? MagState;

    /// <summary>
    /// How many steps there are
    /// </summary>
    [DataField("steps")]
    public int MagSteps;

    /// <summary>
    /// Should we hide when the count is 0
    /// </summary>
    [DataField]
    public bool ZeroVisible;

    // Arcane-Start
    /// <summary>
    /// Use the same magazine charge step for an additional unshaded in-hand overlay.
    /// </summary>
    [DataField]
    public bool InhandChargeVisuals;

    /// <summary>
    /// Use the first, middle and last magazine steps for the battery's empty, partial and full states.
    /// Requires at least three steps and BatteryVisuals to update when charge crosses those states.
    /// </summary>
    [DataField]
    public bool BatteryStateVisuals;

    /// <summary>
    /// The world overlay is visible only when the toggled part is present and charge is nonzero.
    /// Its in-hand variants share the same geometry: {state}-inhand-{side} when charged,
    /// {state}-empty-inhand-{side} when depleted. Both are hidden while the part is absent.
    /// </summary>
    [DataField]
    public string? ToggleableChargeState;

    public int? InhandChargeStep;
    // Arcane-End
}

public enum GunVisualLayers : byte
{
    Base,
    BaseUnshaded,
    Mag,
    MagUnshaded,
}
