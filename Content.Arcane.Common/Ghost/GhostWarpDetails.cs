using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Arcane.Common.Ghost;

[Serializable, NetSerializable]
public enum GhostWarpPlayerState : byte
{
    Alive,
    Dead,
    Left,
    Ghost,
}

/// <summary>
/// Classifies warp targets independently of their life state and job.
/// </summary>
[Serializable, NetSerializable]
public enum GhostWarpTargetKind : byte
{
    Crew,
    Synthetic,
    Fauna,
    Ghost,
    Other,
}

/// <summary>
/// Describes a warp target for the crew list and its filters.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct GhostWarpPlayerDetail(
    NetEntity Entity, string DisplayName, string JobName, string? JobId, string? DepartmentId,
    GhostWarpPlayerState State, GhostWarpTargetKind Kind, string? JobIconId, GhostWarpPortrait Portrait);

/// <summary>
/// Visible appearance only, so a ghost can draw a portrait even if the actor is outside its PVS.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct GhostWarpPortrait(string? Prototype, GhostWarpHumanoidPortrait? Humanoid);

/// <summary>
/// Describes the visible organs and clothing of a humanoid.
/// </summary>
/// <remarks>
/// When the list is incomplete, omitted organs may still be present.
/// </remarks>
[Serializable, NetSerializable]
public sealed record GhostWarpHumanoidPortrait(string Species, byte BodySex, bool EarsAboveHair, bool HasCompleteOrganList,
    List<GhostWarpOrganPortrait> Organs, Dictionary<string, string> Clothing, GhostWarpArcanaLegs? ArcanaLegs = null);

/// <summary>
/// Recipient's leg appearance, independent of the physical organs in the snapshot.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct GhostWarpArcanaLegs(bool Hoofed, Color? LeftHoof, Color? RightHoof);

/// <summary>
/// Appearance of one visible body part, including a replacement part's sprite and tint.
/// </summary>
[Serializable, NetSerializable]
public sealed record GhostWarpOrganPortrait(string Category, byte Sex, Color SkinColor, Color EyeColor,
    List<GhostWarpMarkingPortrait> Markings, SpriteSpecifier? Sprite, Color? Tint, byte? ShapeLayer = null);

[Serializable, NetSerializable]
public sealed record GhostWarpMarkingPortrait(byte Layer, string Id, List<Color> Colors, bool IsChild);

/// <summary>
/// Describes an antagonist that observers are allowed to see in the warp menu.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct GhostWarpAntagonist(NetEntity Entity, string DisplayName, string AntagonistName, string Description, int Weight, GhostWarpTargetKind Kind, GhostWarpPortrait Portrait, bool Dead);

/// <summary>
/// Sent to a ghost along with the vanilla warp list: who the players are and which entities are public antagonists,
/// so the warp menu can group them (Orion #107, #121).
/// </summary>
[Serializable, NetSerializable]
public sealed class GhostWarpDetailsEvent(List<GhostWarpPlayerDetail> players, List<GhostWarpAntagonist> antagonists) : EntityEventArgs
{
    public readonly List<GhostWarpPlayerDetail> Players = players;
    public readonly List<GhostWarpAntagonist> Antagonists = antagonists;
}
