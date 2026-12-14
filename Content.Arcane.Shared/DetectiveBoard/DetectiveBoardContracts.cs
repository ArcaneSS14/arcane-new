using Content.Arcane.Shared.Paint;
using Content.Shared.Paper;

namespace Content.Arcane.Shared.DetectiveBoard;

[RegisterComponent]
public sealed partial class DetectiveBoardComponent : Component
{
    public const string CasesContainer = "cases";
}

/// <summary>A portable case stores layout only; physical evidence remains in its container.</summary>
[RegisterComponent]
public sealed partial class DetectiveCaseComponent : Component
{
    public const string EvidenceContainer = "evidence";

    [DataField] public string Title = "";
    [DataField] public int NextCard;
    [DataField] public Dictionary<int, DetectiveCard> Cards = new();
    [DataField] public List<DetectiveLink> Links = new();
}

[DataDefinition]
public sealed partial class DetectiveCard
{
    [DataField] public Vector2i Position;
    [DataField] public EntityUid? Item;
    [DataField] public bool IsNote;
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial record DetectiveLink
{
    [DataField] public int First;
    [DataField] public int Second;

    public DetectiveLink() {}

    public DetectiveLink(int first, int second)
    {
        First = Math.Min(first, second);
        Second = Math.Max(first, second);
    }
}

public static class DetectiveBoardRules
{
    public static readonly Vector2i CanvasSize = new(1200, 720);
    public static readonly Vector2i CardSize = new(150, 100);
    public const int CaseLimit = 8;
    public const int CardLimit = 12;
    public const int LinkLimit = 24;
    public const int PaperLimit = 12;
    public const int PaperTextLimit = 10000;
    public const int DrawingSizeLimit = 128;
    public const int TitleLimit = 48;
    public const int NoteLimit = 700;
    public const int DetailPageLimit = 2500;

    public static Vector2i Clamp(Vector2i point)
        => new(Math.Clamp(point.X, 0, CanvasSize.X - CardSize.X),
            Math.Clamp(point.Y, 0, CanvasSize.Y - CardSize.Y));
}

[Serializable, NetSerializable]
public enum DetectiveBoardKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DetectiveCommand : byte
{
    Sync,
    NewCase,
    SelectCase,
    Rename,
    TakeCase,
    DeleteCase,
    Note,
    AttachHeld,
    TakeBlank,
    Move,
    Link,
    Unlink,
    Inspect,
    Remove,
}

[Serializable, NetSerializable]
public enum DetectiveEvidenceKind : byte
{
    Note,
    Paper,
    Forensics,
    Tape,
    Photo,
    Fingerprint,
    Drawing,
}

[Serializable, NetSerializable]
public sealed class DetectiveBoardCommandMessage(
    DetectiveCommand command,
    NetEntity folder = default,
    int card = 0,
    int other = 0,
    Vector2i position = default,
    string text = "") : BoundUserInterfaceMessage
{
    public readonly DetectiveCommand Command = command;
    public readonly NetEntity Folder = folder;
    public readonly int Card = card;
    public readonly int Other = other;
    public readonly Vector2i Position = position;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed record DetectiveCaseEntry(NetEntity Folder, string Name);

[Serializable, NetSerializable]
public sealed record DetectiveCardEntry(int Id, Vector2i Position, DetectiveEvidenceKind Kind, string Title, string Preview);

[Serializable, NetSerializable]
public sealed class DetectiveBoardSnapshot(
    bool isBoard,
    DetectiveCaseEntry[] cases,
    NetEntity selected,
    DetectiveCardEntry[] cards,
    DetectiveLink[] links,
    int blankPaper) : BoundUserInterfaceMessage
{
    public readonly bool IsBoard = isBoard;
    public readonly DetectiveCaseEntry[] Cases = cases;
    public readonly NetEntity Selected = selected;
    public readonly DetectiveCardEntry[] Cards = cards;
    public readonly DetectiveLink[] Links = links;
    public readonly int BlankPaper = blankPaper;
}

[Serializable, NetSerializable]
public sealed class DetectiveEvidenceDetail(
    NetEntity folder,
    int card,
    string title,
    string text,
    byte[]? pixels,
    int page,
    int pages,
    PaperComponent.PaperBoundUserInterfaceState? paper = null,
    string? paperPrototype = null,
    PaintImage? drawing = null) : BoundUserInterfaceMessage
{
    public readonly NetEntity Folder = folder;
    public readonly int Card = card;
    public readonly string Title = title;
    public readonly string Text = text;
    public readonly byte[]? Pixels = pixels;
    public readonly int Page = page;
    public readonly int Pages = pages;
    public readonly PaperComponent.PaperBoundUserInterfaceState? Paper = paper;
    public readonly string? PaperPrototype = paperPrototype;
    public readonly PaintImage? Drawing = drawing;
}

[Serializable, NetSerializable]
public sealed class DetectivePhotoPreview(NetEntity folder, int card, byte[] pixels) : BoundUserInterfaceMessage
{
    public const int Side = 24;
    public const int Size = Side * Side * 3;
    public readonly NetEntity Folder = folder;
    public readonly int Card = card;
    public readonly byte[] Pixels = pixels;
}
