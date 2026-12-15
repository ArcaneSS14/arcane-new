using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Forensics;

[Serializable, NetSerializable]
public enum ForensicSpooferUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum ForensicSpooferAction : byte
{
    Read,
    Apply,
    Select,
    Rename,
}

/// <summary>
/// A numbered memory slot. This deliberately does not contain the stored trace.
/// </summary>
[Serializable, NetSerializable]
public sealed record ForensicSpooferSlot(int Number, bool Fiber, string? Note);

[Serializable, NetSerializable]
public sealed class ForensicSpooferState(bool applying, int selected, ForensicSpooferSlot[] slots) : BoundUserInterfaceState
{
    public readonly bool Applying = applying;
    public readonly int Selected = selected;
    public readonly ForensicSpooferSlot[] Slots = slots;
}

[Serializable, NetSerializable]
public sealed class ForensicSpooferCommand(ForensicSpooferAction action, int slot = 0, string? note = null) : BoundUserInterfaceMessage
{
    public const int MaxNoteLength = 32;

    public readonly ForensicSpooferAction Action = action;
    public readonly int Slot = slot;
    public readonly string? Note = note;
}
