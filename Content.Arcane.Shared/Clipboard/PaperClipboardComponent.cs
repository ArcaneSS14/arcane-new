using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Clipboard;

/// <summary>
///     Adds a document list to a clipboard's existing document storage and pen slot.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PaperClipboardComponent : Component
{
    public const string PenSlot = "pen_slot";
    public const int TitleLimit = 64;
}

[Serializable, NetSerializable]
public enum PaperClipboardUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum PaperClipboardAction : byte
{
    Read,
    Write,
    Sign,
    Rename,
    Eject,
    EjectPen,
}

[Serializable, NetSerializable]
public sealed class PaperClipboardMessage(PaperClipboardAction action, NetEntity paper = default, string title = "")
    : BoundUserInterfaceMessage
{
    public readonly PaperClipboardAction Action = action;
    public readonly NetEntity Paper = paper;
    public readonly string Title = title;
}

[Serializable, NetSerializable]
public sealed class PaperClipboardState(string? pen, PaperClipboardRow[] papers) : BoundUserInterfaceState
{
    public readonly string? Pen = pen;
    public readonly PaperClipboardRow[] Papers = papers;
}

[Serializable, NetSerializable]
public readonly record struct PaperClipboardRow(NetEntity Entity, string Name, bool IsPaper);
