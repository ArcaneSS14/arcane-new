// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Shared.Silicon.Death;

// Goobstation - Moved into shared, made networked.
/// <summary>
///     Marks a Silicon as becoming incapacitated when they run out of battery charge.
/// </summary>
/// <remarks>
///     Uses the Silicon System's charge states to do so, so make sure they're a battery powered Silicon.
/// </remarks>
[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState]
public sealed partial class SiliconDownOnDeadComponent : Component
{
    /// <summary>
    ///     Is this Silicon currently dead?
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public bool Dead;

    // Arcane-Start
    /// <summary>Retry a pending recovery only after the strap has released the body.</summary>
    [AutoNetworkedField]
    public bool RecoverOnUnbuckle;
    // Arcane-End

    // Goobstation - Energycrit
    /// <summary>
    ///     Should we restore the ComplexInteractionComponent when we become powered again.
    /// </summary>
    [AutoNetworkedField]
    public bool CanUseComplexInteractions;
}
