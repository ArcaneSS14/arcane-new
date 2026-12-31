using Content.Shared.Inventory;
using Robust.Shared.GameStates;

namespace Content.Arcane.Shared.Flight;

/// <summary>
/// Modifies flight acceleration and stamina drain when worn by an entity with <see cref="FlightComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FlightClothingModifierComponent : Component
{
    /// <summary>
    /// Multiplier applied to weightless acceleration in flight.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 1f;

    /// <summary>
    /// Multiplier applied to flight stamina drain. Among items worn in their <see cref="RequiredSlots"/>,
    /// only the lowest multiplier below 1 applies; each multiplier of 1 or higher multiplies the result.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float StaminaDrainModifier = 1f;

    /// <summary>
    /// Inventory slots in which this item grants its flight modifier.
    /// </summary>
    [DataField, AutoNetworkedField]
    public SlotFlags RequiredSlots = SlotFlags.INNERCLOTHING | SlotFlags.OUTERCLOTHING;
}
