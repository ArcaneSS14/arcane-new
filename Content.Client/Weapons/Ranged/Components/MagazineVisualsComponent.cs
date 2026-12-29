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
    /// Optional charge overlay layer/state which is visible only while the toggled item has charge.
    /// The matching in-hand states are {state}-inhand-{side} and {state}-empty-inhand-{side}.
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
