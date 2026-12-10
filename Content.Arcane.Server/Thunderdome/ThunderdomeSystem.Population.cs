using Content.Arcane.Common.Thunderdome;
using Content.Server.Administration.Managers;
using Content.Server.Afk;
using Content.Shared.CCVar;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Components;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Thunderdome;

public sealed partial class ThunderdomeSystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAfkManager _afk = default!;

    private static readonly TimeSpan PopulationInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextPopulationUpdate;
    private int _population;

    private void OnGhostAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) && args.Player.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new ThunderdomePopulationEvent(_population), args.Player);
    }

    /// <summary>
    /// Samples only arena avatars and sends an aggregate to ghosts when it changes.
    /// </summary>
    private void UpdatePopulation()
    {
        if (Timing.CurTime < _nextPopulationUpdate)
            return;

        _nextPopulationUpdate = Timing.CurTime + PopulationInterval;
        var checkAfk = _configuration.GetCVar(CCVars.AfkTime) > 0;
        var checkAdmins = _configuration.GetCVar(CCVars.AdminAfkTime) > 0;
        var count = 0;
        var participants = EntityQueryEnumerator<ThunderdomePlayerComponent, MobStateComponent, TransformComponent>();
        while (participants.MoveNext(out var uid, out var participant, out var state, out var transform))
        {
            if (participant.Closing || _mobState.IsDead(uid, state) ||
                !TryComp<ThunderdomeRuleComponent>(participant.Rule, out var rule) ||
                rule.Map is not { } map || transform.MapID != map ||
                !_players.TryGetSessionById(participant.User, out var session) ||
                session.Status != SessionStatus.InGame || session.AttachedEntity != uid ||
                (checkAfk && (checkAdmins || !_admins.IsAdmin(session)) && _afk.IsAfk(session)))
                continue;

            count++;
        }

        if (count == _population)
            return;

        _population = count;
        var update = new ThunderdomePopulationEvent(count);
        foreach (var player in _players.Sessions)
        {
            if (player.Status == SessionStatus.InGame && HasComp<GhostComponent>(player.AttachedEntity))
                RaiseNetworkEvent(update, player);
        }
    }
}
