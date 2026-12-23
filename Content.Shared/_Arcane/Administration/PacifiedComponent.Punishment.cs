using Robust.Shared.GameStates;

namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacifiedComponent
{
    /// <summary>
    /// The punishment owner restores combat flags, including after an independent status adopts this component.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PreserveCombatFlagsOnShutdown;
}
