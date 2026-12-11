using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Players.JobWhitelist;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// Owns pre-round roster administration and records decisions and allocation outcomes.
/// </summary>
public sealed partial class RoundstartJobsSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _logs = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private JobWhitelistManager _whitelist = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int MaxReservations = 512;
    private static readonly SoundPathSpecifier NoticeSound = new("/Audio/Effects/adminhelp.ogg");
    private readonly Dictionary<ICommonSession, RoundstartJobsEui> _windows = new();
    private readonly Dictionary<Guid, TimeSpan> _nextRejectionAudit = new();

    internal event Action? ReservationsChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CollectRoundstartJobsEvent>(Collect);
        SubscribeLocalEvent<RoundstartReservationResolvedEvent>(OnReservationResolved);
        SubscribeLocalEvent<LobbyReadinessChangedEvent>(_ => Refresh());
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(_ => Refresh());
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        _admins.OnPermsChanged += OnPermsChanged;
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        _admins.OnPermsChanged -= OnPermsChanged;
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        base.Shutdown();
    }

    private bool CanOpen(ICommonSession player) => player.Status == SessionStatus.InGame
        && _admins.HasAdminFlag(player, AdminFlags.Admin);

    private RosterLockReason LockReason => !_ticker.LobbyEnabled ? RosterLockReason.LobbyDisabled
        : _ticker.IsStartingRound || _ticker.RunLevel != GameRunLevel.PreRoundLobby ? RosterLockReason.RoundInProgress
        : RosterLockReason.None;

    public bool CanManage(ICommonSession player) => CanOpen(player) && LockReason == RosterLockReason.None;

    public bool TryOpen(ICommonSession player)
    {
        if (!CanOpen(player))
            return false;

        if (_windows.ContainsKey(player))
            return true;

        var window = new RoundstartJobsEui(this);
        _windows.Add(player, window);
        _euis.OpenEui(window, player);
        window.StateDirty();
        return true;
    }

    public void OnClosed(ICommonSession player) => _windows.Remove(player);

    public RoundstartJobsState BuildState(ICommonSession viewer)
    {
        var locked = LockReason;
        if (!CanOpen(viewer) || locked != RosterLockReason.None)
            return new([], [], locked);

        var rows = new List<RosterPlayer>();
        var reservations = GetRoster()?.Reservations;
        foreach (var (id, status) in _ticker.PlayerGameStatuses)
        {
            if (status == PlayerGameStatus.JoinedGame || !TryGetLobbyPlayer(id, out var player))
                continue;

            rows.Add(new RosterPlayer(id, player.Name,
                status == PlayerGameStatus.ReadyToPlay ? RosterPlayerStatus.Ready : RosterPlayerStatus.NotReady,
                reservations?.TryGetValue(id, out var reservation) == true ? (ProtoId<JobPrototype>?) reservation.Job : null));
        }

        if (reservations is not null)
        {
            var included = rows.Select(row => row.User).ToHashSet();
            foreach (var (id, entry) in reservations)
            {
                if (included.Contains(id))
                    continue;

                var status = _players.TryGetSessionById(id, out var session) && session.Status == SessionStatus.InGame
                    ? RosterPlayerStatus.NotReady
                    : RosterPlayerStatus.Offline;
                rows.Add(new RosterPlayer(id, entry.Name, status, entry.Job));
            }
        }

        var jobs = _prototypes.EnumeratePrototypes<JobPrototype>()
            .Where(job => job.SetPreference)
            .Select(job => new ProtoId<JobPrototype>(job.ID))
            .ToArray();
        return new RoundstartJobsState(rows.ToArray(), jobs);
    }

    public ProtoId<JobPrototype>? OwnJob(NetUserId player)
    {
        return GetRoster() is { } roster && roster.Reservations.TryGetValue(player, out var entry)
            ? (ProtoId<JobPrototype>?) entry.Job
            : null;
    }

    public void SetJob(ICommonSession actor, NetUserId target, ProtoId<JobPrototype>? job)
    {
        if (!CanOpen(actor))
            return;

        var roster = GetRoster();
        var prior = default(RoundstartJobReservation);
        var hasPrior = roster?.Reservations.TryGetValue(target, out prior) == true;
        var oldJob = hasPrior ? prior.Job.Id : null;
        var online = TryGetLobbyPlayer(target, out var player);
        var targetName = online ? player.Name : hasPrior ? prior.Name : null;
        var author = new AuditParticipant(actor.Name, actor.UserId.UserId);
        var recipient = new AuditParticipant(targetName, target.UserId);
        var requested = job?.Id;
        if (!CanManage(actor))
        {
            AuditRejection(author, recipient, oldJob, requested, LockReason.ToString());
            return;
        }

        if (job is null)
        {
            if (roster == null || !roster.Reservations.Remove(target))
                return;

            Audit(author, recipient, oldJob, null, "removed");
            if (online)
                _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice-removed"));
        }
        else
        {
            // New reservations may only target current lobby players; existing ones can be edited offline.
            var reason = !online && !hasPrior ? "target-not-in-lobby"
                : !hasPrior && roster?.Reservations.Count >= MaxReservations ? "roster-limit"
                : (_bans.GetJobBans(target)?.Contains(job.Value) ?? false) ? "role-ban"
                : online && _config.GetCVar(CCVars.GameRoleWhitelist) && !_whitelist.IsAllowed(player, job.Value) ? "role-whitelist"
                : null;
            if (!_prototypes.TryIndex(job.Value, out var definition) || !definition.SetPreference)
                reason ??= "invalid-job";

            if (reason != null || definition == null)
            {
                AuditRejection(author, recipient, oldJob, requested, reason ?? "invalid-job");
                _chat.DispatchServerMessage(actor, Loc.GetString("roundstart-jobs-invalid"));
                return;
            }

            roster ??= AddComp<RoundstartJobRosterComponent>(Spawn());
            if (hasPrior && prior.Job == job)
                return;

            roster.Reservations[target] = new RoundstartJobReservation(targetName!, job.Value, roster.NextOrder++, actor.Name, actor.UserId);
            Audit(author, recipient, oldJob, requested, hasPrior ? "changed" : "assigned");
            if (online)
            {
                _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice",
                    ("admin", actor.Name), ("job", definition.LocalizedName)));
                _audio.PlayGlobal(NoticeSound, Filter.SinglePlayer(player), false);
            }
        }

        Refresh();
        ReservationsChanged?.Invoke();
    }

    private void Audit(AuditParticipant actor, AuditParticipant target, string? oldJob, string? newJob, string result)
    {
        var roundId = _ticker.RoundId;
        _logs.Add(LogType.RoundstartJobAssignment, LogImpact.Medium,
            $"Round-start jobs: {result:action}; admin {actor:admin}; target {target:target}; {oldJob ?? "none":oldJob} -> {newJob ?? "none":newJob}; round {roundId}.");
    }

    private void AuditRejection(AuditParticipant actor, AuditParticipant target, string? oldJob, string? newJob, string reason)
    {
        // Repeated invalid messages (including during a lock) cannot flood the moderation log.
        if (_nextRejectionAudit.TryGetValue(actor.Id, out var next) && _timing.RealTime < next)
            return;

        _nextRejectionAudit[actor.Id] = _timing.RealTime + TimeSpan.FromSeconds(2);
        Audit(actor, target, oldJob, newJob, $"rejected ({reason})");
    }

    private void OnReservationResolved(RoundstartReservationResolvedEvent ev)
    {
        if (GetRoster()?.Reservations.TryGetValue(ev.Player, out var entry) != true)
            return;

        Audit(new AuditParticipant(entry.AdminName, entry.AdminId.UserId), new AuditParticipant(entry.Name, ev.Player.UserId),
            entry.Job.Id, ev.Assigned?.Id, ev.Honored ? "allocated" : "fallback-slot-unavailable");
    }

    private sealed record AuditParticipant(string? Name, Guid Id) : IAdminLogsPlayerValue
    {
        // Unrecognized inputs must not try to link an arbitrary GUID in the player log index.
        IEnumerable<NetUserId> IAdminLogsPlayerValue.Players => Name is null ? [] : [new NetUserId(Id)];

        public override string ToString() => $"{Name ?? "unknown"} ({Id})";
    }

    private RoundstartJobRosterComponent? GetRoster()
    {
        var query = AllEntityQuery<RoundstartJobRosterComponent>();
        return query.MoveNext(out _, out var roster) ? roster : null;
    }

    private bool TryGetLobbyPlayer(NetUserId id, out ICommonSession player)
    {
        return _players.TryGetSessionById(id, out player!)
            && player.Status == SessionStatus.InGame
            && _ticker.PlayerGameStatuses.TryGetValue(id, out var status)
            && status != PlayerGameStatus.JoinedGame;
    }

    /// <summary>
    /// The public manifest only highlights eligible ready players, using the same check as the allocator.
    /// The private assignment can still be displayed before the player is ready.
    /// </summary>
    public RoundstartJobReservation? EligibleReadyReservation(NetUserId player)
    {
        return GetRoster() is { } roster && roster.Reservations.TryGetValue(player, out var reservation)
            && GetEligibilityFailure(player, reservation.Job) == null
            ? reservation
            : null;
    }

    private string? GetEligibilityFailure(NetUserId id, ProtoId<JobPrototype> job)
    {
        if (!TryGetLobbyPlayer(id, out var player)
            || !_ticker.PlayerGameStatuses.TryGetValue(id, out var status) || status != PlayerGameStatus.ReadyToPlay)
            return "not-ready";
        if (!_prototypes.TryIndex(job, out var definition) || !definition.SetPreference)
            return "invalid-job";
        if (_bans.GetJobBans(id)?.Contains(job) == true)
            return "role-ban";
        return _config.GetCVar(CCVars.GameRoleWhitelist) && !_whitelist.IsAllowed(player, job) ? "role-whitelist" : null;
    }

    private void Collect(CollectRoundstartJobsEvent args)
    {
        if (GetRoster() is not { } roster)
            return;

        foreach (var (id, entry) in roster.Reservations.OrderBy(pair => pair.Value.Order))
        {
            var reason = GetEligibilityFailure(id, entry.Job);
            if (reason != null)
            {
                Audit(new AuditParticipant(entry.AdminName, entry.AdminId.UserId), new AuditParticipant(entry.Name, id.UserId),
                    entry.Job.Id, null, $"not-allocated ({reason})");
                continue;
            }

            args.Jobs.Add(id, entry.Job);
        }
    }

    private void Reset()
    {
        GetRoster()?.Reservations.Clear();
        _nextRejectionAudit.Clear();
        Refresh();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.InRound)
            Reset();
        else
            Refresh();
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (!CanOpen(args.Player) && _windows.TryGetValue(args.Player, out var window))
            window.Close();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args) => Refresh();

    private void Refresh()
    {
        foreach (var window in _windows.Values)
            window.StateDirty();
    }
}
