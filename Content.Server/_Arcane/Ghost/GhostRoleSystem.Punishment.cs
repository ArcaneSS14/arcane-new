using Content.Server._Arcane.Administration;
using Content.Server.Ghost.Roles.Components;
using Robust.Shared.Player;

namespace Content.Server.Ghost.Roles;

public sealed partial class GhostRoleSystem
{
    private bool IsGhostRoleAllowedForPunishmentBans(ICommonSession player, GhostRoleComponent role)
    {
        return _ban.IsDClassBanned(player) == role.RestrictedDClassOnly;
    }

    [SubscribeLocalEvent]
    private void OnPunishmentBansChanged(ref PlayerPunishmentBansChangedEvent args)
    {
        SendPunishmentFilteredRoleCount(args.Session);
        if (_openUis.TryGetValue(args.Session, out var eui))
            eui.StateDirty();
    }

    private void SendPunishmentFilteredRoleCount(ICommonSession player)
    {
        var response = new Content.Shared.Ghost.Systems.GhostUpdateGhostRoleCountEvent(GetGhostRoleCount(player));
        RaiseNetworkEvent(response, player.Channel);
    }

    private void SendPunishmentFilteredRoleCounts()
    {
        foreach (var player in _playerManager.Sessions)
            SendPunishmentFilteredRoleCount(player);
    }
}
