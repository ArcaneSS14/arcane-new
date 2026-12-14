using Robust.Shared.Map;

namespace Content.Arcane.Shared.Photography;

/// <summary>Printed image bytes; kept on the item, not sent as component state.</summary>
[RegisterComponent]
public sealed partial class ScenePhotoComponent : Component
{
    [DataField]
    public byte[]? Pixels;

    [DataField]
    public Guid? AuditId;
    [DataField]
    public int AuditRound;

    public EntityUid? LastHolder;
    public TimeSpan NextPickupLog;
    public TimeSpan NextDropLog;
}

public static class ScenePhotoRules
{
    public const int Side = 96;
    public const int PixelBytes = Side * Side * 3;
    public const float WorldSide = 3f;
    public const float SubjectRange = 6f;
    public const int LiveLimit = 128;
    public const int PendingLimit = 8;
    public const int RoundLimit = 256;

    public static bool ValidImage(byte[]? pixels) => pixels?.Length == PixelBytes;
}

[Serializable, NetSerializable]
public sealed class SceneCaptureRequest(uint ticket, NetCoordinates center) : EntityEventArgs
{
    public readonly uint Ticket = ticket;
    public readonly NetCoordinates Center = center;
}

[Serializable, NetSerializable]
public enum ScenePhotoUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class ScenePhotoImageMessage(byte[] pixels) : BoundUserInterfaceMessage
{
    public readonly byte[] Pixels = pixels;
}

[Serializable, NetSerializable]
public sealed class ScenePhotoLoadMessage : BoundUserInterfaceMessage;
