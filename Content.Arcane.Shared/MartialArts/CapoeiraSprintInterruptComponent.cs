using Robust.Shared.GameStates;

namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Goes on a martial art so landing a grab attack interrupts the target's active sprint without adding an extra lockout.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(CapoeiraSprintInterruptSystem))]
public sealed partial class CapoeiraSprintInterruptComponent : Component;
