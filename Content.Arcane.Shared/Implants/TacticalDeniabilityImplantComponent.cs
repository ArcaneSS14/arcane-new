// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Implants;

/// <summary>
/// Absorbs other explosive implants of its host into its own explosion and timer.
/// </summary>
[RegisterComponent]
public sealed partial class TacticalDeniabilityImplantComponent : Component
{
    /// <summary>
    /// Maximum configured timer delay after absorbing another explosive implant.
    /// </summary>
    [DataField]
    public TimeSpan MaxDelay = TimeSpan.FromSeconds(30);
}
