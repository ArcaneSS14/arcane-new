using Robust.Shared.Map;

namespace Content.Arcane.Shared.ItemAnimations;

public enum InteractionFeedbackKind : byte
{
    Toggle, // Reserved: item toggles no longer produce hand feedback.
    Pull,
    Release, // Reserved: releasing a pull has no hand feedback.
    Grab,
}

/// <summary>
/// A confirmed action, sent only to nearby observers.
/// </summary>
[Serializable, NetSerializable]
public sealed class InteractionFeedbackEvent(NetEntity user, NetCoordinates target, InteractionFeedbackKind kind) : EntityEventArgs
{
    public readonly NetEntity User = user;
    public readonly NetCoordinates Target = target;
    public readonly InteractionFeedbackKind Kind = kind;
}
