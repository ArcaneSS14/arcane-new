using System.Diagnostics.CodeAnalysis;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Common.GameTicking;
using Content.Arcane.Shared.Ghost;
using Content.Server._Arcane.Administration;
using Content.Server._Arcane.GameTicking;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared._Arcane.Administration;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Ghost;

/// <summary>
/// Lets ghosts go back to the lobby after a delay and keeps them from rejoining as the same character
/// (Orion #54, #253, #261, #389, #396).
/// </summary>
public sealed partial class GhostReturnToRoundSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedMindSystem _minds = default!;

    /// <summary>
    /// Names each returned player has already played this round.
    /// </summary>
    private readonly Dictionary<NetUserId, HashSet<string>> _playedNames = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerPunishmentBansChangedEvent>(OnBansChanged);
        SubscribeNetworkEvent<GhostReturnToRoundRequestEvent>(OnReturnRequest);
        SubscribeLocalEvent<LateJoinAttemptEvent>(OnLateJoinAttempt);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _playedNames.Clear());
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        var uid = args.Entity;

        if (!TryComp<GhostComponent>(uid, out var ghost))
        {
            // A genuine visit to a playable body also ends pure observation.
            if (_minds.TryGetMind(args.Player, out var mindId, out var mind) && mind.CurrentEntity == uid)
                RemComp<UnplayedObserverMindComponent>(mindId);

            return;
        }

        if (ghost.CanGhostInteract || HasComp<GhostRespawnComponent>(uid))
            return;

        SetRespawnTime(uid, ghost, AddComp<GhostRespawnComponent>(uid),
            TryGetDeferredMind(args.Player, out _, out _) && _bans.IsDClassBanned(args.Player));
    }

    [SubscribeLocalEvent]
    private void OnObserverMindAdded(Entity<UnplayedObserverMindComponent> ent, ref MindGotAddedEvent args)
    {
        // A transfer to a real body ends pure observation, even without an attached session.
        if (!HasComp<GhostComponent>(args.Container.Owner))
            RemComp<UnplayedObserverMindComponent>(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnObserverRoleAdded(Entity<UnplayedObserverMindComponent> ent, RoleAddedEvent args)
    {
        // The role is already inserted when this event is raised.
        foreach (var role in args.Mind.MindRoleContainer.ContainedEntities)
        {
            if (HasComp<ObserverRoleComponent>(role))
                continue;

            RemComp<UnplayedObserverMindComponent>(ent.Owner);
            break;
        }
    }

    private bool TryGetDeferredMind(ICommonSession player, out EntityUid id, [NotNullWhen(true)] out MindComponent? mind)
    {
        return _minds.TryGetMind(player, out id, out mind) && mind.OriginalOwnerUserId == player.UserId &&
            TryComp<UnplayedObserverMindComponent>(id, out var observer) && observer.DeferredJob;
    }

    private void OnBansChanged(ref PlayerPunishmentBansChangedEvent args)
    {
        if (args.Session.AttachedEntity is { } uid && TryComp<GhostComponent>(uid, out var ghost) &&
            TryComp<GhostRespawnComponent>(uid, out var respawn) && TryGetDeferredMind(args.Session, out _, out _))
            SetRespawnTime(uid, ghost, respawn, _bans.IsDClassBanned(args.Session));
    }

    private void SetRespawnTime(EntityUid uid, GhostComponent ghost, GhostRespawnComponent respawn, bool deferred)
    {
        // TimeOfDeath is on the server's RealTime clock, the client only knows CurTime
        var dead = _timing.RealTime - ghost.TimeOfDeath;
        var left = TimeSpan.FromSeconds(_cfg.GetCVar(ArcaneCVars.GhostRespawnTime)) - dead;
        respawn.RespawnAt = _timing.CurTime + (!deferred && left > TimeSpan.Zero ? left : TimeSpan.Zero);
        Dirty(uid, respawn);
    }

    private void OnReturnRequest(GhostReturnToRoundRequestEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } ghost)
            TryReturnToRound(ghost, args.SenderSession);
    }

    public bool TryReturnToRound(EntityUid ghost, ICommonSession session)
    {
        // Respawn rejects unadmitted sessions. Reject before remembering names or announcing success, too.
        if (session.Status != SessionStatus.InGame || session.AttachedEntity != ghost)
            return false;

        if (!TryComp<GhostRespawnComponent>(ghost, out var respawn) || !TryComp<GhostComponent>(ghost, out var ghostComp))
            return false;

        if (TryGetDeferredMind(session, out var mindId, out var mind))
        {
            if (_bans.IsDClassBanned(session))
            {
                if (mind.IsVisitingEntity || mind.OwnedEntity != ghost ||
                    _ticker.RunLevel != GameRunLevel.InRound || _ticker.DisallowLateJoin)
                    return false;

                // This is the player's deferred admission, not a second life. Keep every normal job and name check.
                _ticker.MakeJoinGame(session, EntityUid.Invalid, PunishmentRestrictionConstants.DClassJob.Id);
                if (session.AttachedEntity is not { } body || body == ghost)
                    return false;

                // The old observer is queued for deletion; its container must not spawn a ghost for the discarded mind.
                if (mind.UserId == null && mind.OwnedEntity == ghost)
                    _minds.WipeMind(mindId, mind);
                return true;
            }

            // Expiry can precede the ban-change notification that updates the button.
            SetRespawnTime(ghost, ghostComp, respawn, false);
        }

        var maxPlayers = _cfg.GetCVar(ArcaneCVars.GhostRespawnMaxPlayers);
        if (_player.PlayerCount >= maxPlayers)
        {
            SendMessage(session, Loc.GetString("ghost-respawn-max-players", ("players", maxPlayers)));
            return false;
        }

        var left = respawn.RespawnAt - _timing.CurTime;
        if (left > TimeSpan.Zero)
        {
            SendMessage(session, Loc.GetString("ghost-respawn-time-left", ("time", left.ToString(@"mm\:ss"))));
            return false;
        }

        RememberPlayedNames(session.UserId);
        _ticker.Respawn(session);
        _adminLogger.Add(LogType.Mind, LogImpact.Medium, $"{session.Name} returned to the lobby as a ghost.");

        SendMessage(session, Loc.GetString("ghost-respawn-window-rules-footer"));
        return true;
    }

    private void RememberPlayedNames(NetUserId user)
    {
        if (!_playedNames.TryGetValue(user, out var names))
            _playedNames[user] = names = new HashSet<string>();

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var uid, out var mind))
        {
            if (mind.OriginalOwnerUserId == user && !string.IsNullOrWhiteSpace(mind.CharacterName) &&
                !HasComp<UnplayedObserverMindComponent>(uid))
                names.Add(mind.CharacterName);
        }
    }

    private void OnLateJoinAttempt(ref LateJoinAttemptEvent args)
    {
        if (args.Cancelled
            || !_playedNames.TryGetValue(args.Player.UserId, out var names)
            || _admin.IsAdmin(args.Player))
            return;

        foreach (var name in names)
        {
            var similarity = NameSimilarity(name, args.CharacterName);
            if (similarity < 50f)
                continue;

            var blocked = similarity >= 85f;
            _chat.SendAdminAlert(Loc.GetString("ghost-respawn-log-character-almost-same",
                ("player", args.Player.Name),
                ("try", !blocked),
                ("oldName", name),
                ("newName", args.CharacterName)));

            if (!blocked)
                continue;

            SendMessage(args.Player, Loc.GetString(name == args.CharacterName
                ? "ghost-respawn-same-character"
                : "ghost-respawn-same-character-slightly-changed-name"));
            args.Cancelled = true;
            return;
        }
    }

    /// <summary>
    /// Levenshtein similarity of two names in percent, case-insensitive.
    /// </summary>
    private static float NameSimilarity(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        if (a.Length == 0 || b.Length == 0)
            return 0f;

        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
            prev[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, cur) = (cur, prev);
        }

        return (1f - (float) prev[b.Length] / Math.Max(a.Length, b.Length)) * 100f;
    }

    private void SendMessage(ICommonSession session, string message)
    {
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", message));
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, default, false, session.Channel, Color.Red);
    }
}
