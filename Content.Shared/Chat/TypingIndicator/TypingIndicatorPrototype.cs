using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array; // Arcane

namespace Content.Shared.Chat.TypingIndicator;

/// <summary>
///     Prototype to store chat typing indicator visuals.
/// </summary>
[Prototype]
public sealed partial class TypingIndicatorPrototype : IPrototype, IInheritingPrototype // Arcane-Edit: IPrototype > IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    // Arcane-Start
    /// <inheritdoc />
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<TypingIndicatorPrototype>))]
    public string[]? Parents { get; private set; }

    /// <inheritdoc />
    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }
    // Arcane-End

    [DataField("spritePath")]
    public ResPath SpritePath = new("/Textures/Effects/speech.rsi");

    [DataField("typingState", required: true)]
    public string TypingState = default!;

    [DataField("idleState", required: true)]
    public string IdleState = default!;

    [DataField("offset")]
    public Vector2 Offset = new(0, 0);

    [DataField("shader")]
    public string Shader = "shaded";

    // Arcane-Start
    /// <summary>
    /// Direction in which the body's horizontal clearance is applied.
    /// Legacy visuals without a body anchor keep their original offset.
    /// </summary>
    [DataField("anchorSide")]
    public TypingIndicatorAnchorSide AnchorSide;

    /// <summary>
    /// Whether a humanoid with this public body visual also uses it for emotes.
    /// </summary>
    [DataField]
    public bool UseBodyForEmotes;
    // Arcane-End
}

// Arcane-Start
public enum TypingIndicatorAnchorSide : byte
{
    None,
    Left,
    Right
}
// Arcane-End
