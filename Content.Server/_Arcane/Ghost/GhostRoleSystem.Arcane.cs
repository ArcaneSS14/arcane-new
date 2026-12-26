using Content.Server.Ghost.Roles.Components;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.CCVar;
using Content.Shared.Roles;
using Robust.Shared.Player;

namespace Content.Server.Ghost.Roles;

public sealed partial class GhostRoleSystem
{
    [Dependency] private PlayTimeTrackingManager _ghostRolePlaytime = default!;

    private bool MeetsGhostRoleRequirements(ICommonSession player, GhostRoleComponent role)
    {
        if (role.Requirements is not { Count: > 0 } requirements || !_cfg.GetCVar(CCVars.GameRoleTimers))
            return true;

        if (!_ghostRolePlaytime.TryGetTrackerTimes(player, out var playTimes))
            return false;

        return JobRequirements.TryRequirementsMet(requirements, playTimes, out _, EntityManager, ProtoMan, null, role.IgnoreUpperPlaytimeLimits);
    }
}
