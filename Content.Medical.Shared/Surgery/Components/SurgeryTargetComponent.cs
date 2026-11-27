// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Medical.Shared.Surgery;

/// <summary>
/// Allows a mob to be operated upon.
/// Automatically added for every <c>Body</c>.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SurgeryTargetComponent : Component
{
    /// <summary>
    /// Should be self-explanatory. Is used to process logic of dealing poison damage to a skeleton.
    /// </summary>
    [DataField]
    public bool SepsisImmune;

    // Arcane-Start
    /// <summary>
    /// Speed multiplier when operating on yourself. 2/3 means 1.5 times slower.
    /// </summary>
    [DataField]
    public float SelfSurgerySpeedModifier = 2f / 3f;
    // Arcane-End
}
