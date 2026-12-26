using Content.Server._Arcane.Administration;
using Robust.Shared.Enums;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Ghost.Systems;
using Robust.Shared.Player;

namespace Content.Server.Ghost.Roles;

public sealed partial class GhostRoleSystem
{
    private readonly HashSet<ICommonSession> _pendingPunishmentCounts = new();

    private bool IsGhostRoleAllowedForPunishmentBans(ICommonSession player, GhostRoleComponent role)
    {
        return _ban.IsDClassBanned(player) == role.RestrictedDClassOnly;
    }

    [SubscribeLocalEvent]
    private void OnPunishmentBansChanged(ref PlayerPunishmentBansChangedEvent args)
    {
        _pendingPunishmentCounts.Add(args.Session);
        if (_openUis.TryGetValue(args.Session, out var eui))
            eui.StateDirty();
    }

    private void SendPunishmentFilteredRoleCounts(IEnumerable<ICommonSession> players)
    {
        var ordinaryCount = 0;
        var dclassCount = 0;
        foreach (var role in _ghostRoles.Values)
        {
            if (MetaData(role.Owner).EntityPaused)
                continue;
            if (role.Comp.RestrictedDClassOnly)
                dclassCount++;
            else
                ordinaryCount++;
        }
        var ordinary = new GhostUpdateGhostRoleCountEvent(ordinaryCount);
        var dclass = new GhostUpdateGhostRoleCountEvent(dclassCount);
        foreach (var player in players)
        {
            if (player.Status != SessionStatus.Disconnected)
                RaiseNetworkEvent(_ban.IsDClassBanned(player) ? dclass : ordinary, player.Channel);
        }
    }
}
