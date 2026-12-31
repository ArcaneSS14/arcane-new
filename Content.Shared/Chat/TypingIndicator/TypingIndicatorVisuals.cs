using Robust.Shared.Serialization;

namespace Content.Shared.Chat.TypingIndicator;

[Serializable, NetSerializable]
public enum TypingIndicatorVisuals : byte
{
    // Arcane-Edit-Start
    State,
    Indicator
    // Arcane-Edit-End
}

[Serializable]
public enum TypingIndicatorLayers : byte
{
    Base
}
