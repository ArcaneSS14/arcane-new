namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Added to a mob using <see cref="CapoeiraFlowComponent"/>.
/// It lives on the mob because other players never receive the knowledge entity with the martial art.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CapoeiraFlowUserComponent : Component
{
    /// <summary>
    /// How many somersaults were started, clients play one whenever this changes.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Flips;

    /// <summary>
    /// When the last somersault was started, so that a client seeing this mob for the first time doesn't replay it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan LastFlip;

    /// <summary>
    /// Client only: the value of <see cref="Flips"/> that was last shown.
    /// </summary>
    [ViewVariables]
    public int ShownFlips;
}
