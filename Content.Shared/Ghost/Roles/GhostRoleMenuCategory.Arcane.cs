using Robust.Shared.Serialization;

namespace Content.Shared.Ghost.Roles;

/// <summary>
/// Classifies the already public entries in the ghost-role menu.
/// </summary>
[NetSerializable, Serializable]
public enum GhostRoleMenuCategory : byte
{
    Other,
    Animals,
    Antagonists,
    Silicon,
    Station,
    Independent,
}
