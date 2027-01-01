using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

using System.Numerics; // Arcane

namespace Content.Shared.Chat.TypingIndicator;

/// <summary>
///     Show typing indicator icon when player typing text in chat box.
///     Added automatically when player poses entity.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedTypingIndicatorSystem))]
public sealed partial class TypingIndicatorComponent : Component
{
    /// <summary>
    ///     Prototype id that store all visual info about typing indicator.
    /// </summary>
    [DataField("proto"), AutoNetworkedField]
    public ProtoId<TypingIndicatorPrototype> TypingIndicatorPrototype = "default";

    // Arcane-Start
    /// <summary>
    /// Outward horizontal and upward vertical clearance of the entity's body.
    /// The resolved visual's anchor side determines the horizontal direction.
    /// </summary>
    [DataField("bodyAnchor"), AutoNetworkedField]
    public Vector2 BodyAnchor;

    /// <summary>
    /// Whether this humanoid uses its body indicator for emotes instead of the common emote visual.
    /// </summary>
    [DataField]
    public bool UseBodyForEmotes;

    // Transient server input and validated relay state; never serialized or networked.
    public TypingRequest? Request;
    public TypingIndicatorState SpeechRelay;
    public Dictionary<EntityUid, TypingIndicatorState>? ReceivedRelays;
    // Arcane-End
}

// Arcane-Start
public readonly record struct TypingRequest(TypingIndicatorState State, ChatSelectChannel Channel, char Prefix, char Key)
{
    public string PrefixText => Prefix == '\0' ? string.Empty
        : Key == '\0' ? Prefix.ToString() : string.Concat(Prefix.ToString(), Key.ToString());
}
// Arcane-End
