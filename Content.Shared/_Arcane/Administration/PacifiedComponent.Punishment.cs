using Robust.Shared.GameStates;

namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacifiedComponent
{
    /// <summary>
    /// Tracks whether a live possession borrows body-native pacification or supplies the effect itself.
    /// </summary>
    [DataField]
    public PossessionPacificationOwnership PossessionOwnership;

    /// <summary>
    /// The punishment owner restores combat flags, including after an independent status adopts this component.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PreserveCombatFlagsOnShutdown;
}

public enum PossessionPacificationOwnership : byte
{
    None,
    BorrowedFromBody,
    Supplied,
}
