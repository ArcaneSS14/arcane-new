using Robust.Shared.GameStates;

namespace Content.Shared.Drunk;

/// <summary>
/// Modifies a body's drunkenness independently of voluntary traits.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedDrunkSystem))]
public sealed partial class DrunkennessModifierComponent : Component
{
    /// <summary>
    /// Multiplier for the duration added by an intoxicating effect, compounded with other modifiers.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DurationMultiplier = 1f;
}
