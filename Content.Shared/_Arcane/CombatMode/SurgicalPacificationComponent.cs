using Robust.Shared.GameStates;

namespace Content.Shared.CombatMode.Pacification;

/// <summary>
/// Ordinary pacification granted by a surgically modified brain, independent of other sources.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(PacificationSystem))]
public sealed partial class SurgicalPacificationComponent : Component
{
    /// <summary>
    /// Next time feedback can be shown for the same target.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan? NextPopupTime;

    /// <summary>
    /// The last target for which feedback was shown.
    /// </summary>
    [DataField]
    public EntityUid? LastAttackedEntity;

    /// <summary>
    /// Temporarily suppresses the effect while the current body is zombified.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Suspended;

    public override bool SendOnlyToOwner => true;
}
