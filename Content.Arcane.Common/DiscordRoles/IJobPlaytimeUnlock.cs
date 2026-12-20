using Robust.Shared.Player;

namespace Content.Arcane.Common.DiscordRoles;

/// <summary>
/// Optional source of the playtime exemption for station jobs. Other requirements still apply.
/// </summary>
public interface IJobPlaytimeUnlock
{
    event Action? RolesUpdated;
    bool HasJobPlaytimeUnlock(ICommonSession session);
}
