// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Shared.CosmicCult.Components;

/// <summary>
/// Marks an entity that has been sacrificed to the monument.
/// </summary>
[AutoGenerateComponentState]
[NetworkedComponent, RegisterComponent]
public sealed partial class CosmicSacrificedComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid AstralForm;

    [DataField, AutoNetworkedField]
    public bool WasNonRespirating;

    // Arcane-Start
    /// <summary>
    /// Monument that separated this body from its mind.
    /// </summary>
    public EntityUid SacrificingMonument;

    /// <summary>
    /// Mind originally transferred to the shattered form, if there was one.
    /// </summary>
    public EntityUid? SacrificedMind;

    /// <summary>
    /// Whether an independent shunt owns the blank marker in addition to the sacrifice.
    /// </summary>
    public bool WasBlank;

    /// <summary>
    /// Critical respiration immunity of the independent grant, without the temporary sacrifice override.
    /// </summary>
    public bool WasNonRespiratingWhenCritical;
    // Arcane-End
}
