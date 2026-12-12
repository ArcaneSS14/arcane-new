using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server._Arcane.GameTicking.Events;
using Content.Server.Players.JobWhitelist;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Events;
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
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int MaxReservations = 512;
    private const string PreferencesLoading = "preferences-loading";
    private static readonly SoundPathSpecifier NoticeSound = new("/Audio/Effects/adminhelp.ogg");
    private readonly Dictionary<ICommonSession, RoundstartJobsEui> _windows = new();
    private readonly Dictionary<Guid, TimeSpan> _nextRejectionAudit = new();

    internal event Action? ReservationsChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CollectRoundstartJobsEvent>(Collect);
        SubscribeLocalEvent<RoundstartReservationResolvedEvent>(OnReservationResolved);
        SubscribeLocalEvent<LobbyReadinessChangedEvent>((ref LobbyReadinessChangedEvent _) => Refresh());
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnOfferPlayerJoinedLobby);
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
        var roster = GetRoster();
        var reservations = roster?.Reservations;
        var offers = roster?.Offers;
        foreach (var (id, status) in _ticker.PlayerGameStatuses)
        {
            if (status == PlayerGameStatus.JoinedGame || !TryGetLobbyPlayer(id, out var player))
                continue;

            var offer = default(RoundstartJobOffer);
            var pending = offers?.TryGetValue(id, out offer) == true;
            var job = pending ? (ProtoId<JobPrototype>?) offer.Reservation.Job
                : reservations?.TryGetValue(id, out var reservation) == true ? (ProtoId<JobPrototype>?) reservation.Job : null;
            rows.Add(new RosterPlayer(id, player.Name,
                status == PlayerGameStatus.ReadyToPlay ? RosterPlayerStatus.Ready : RosterPlayerStatus.NotReady,
                job, pending));
        }

        if (roster is not null)
        {
            var included = rows.Select(row => row.User).ToHashSet();
            foreach (var (id, offer) in roster.Offers)
                AddOfflineRow(id, offer.Reservation, true);
            foreach (var (id, entry) in roster.Reservations)
                AddOfflineRow(id, entry, false);

            void AddOfflineRow(NetUserId id, RoundstartJobReservation entry, bool pending)
            {
                if (!included.Add(id))
                    return;

                var status = _players.TryGetSessionById(id, out var session) && session.Status == SessionStatus.InGame
                    ? RosterPlayerStatus.NotReady
                    : RosterPlayerStatus.Offline;
                rows.Add(new RosterPlayer(id, entry.Name, status, entry.Job, pending));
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
        var previousOffer = default(RoundstartJobOffer);
        var hasOffer = roster?.Offers.TryGetValue(target, out previousOffer) == true;
        var oldJob = hasOffer ? previousOffer.Reservation.Job.Id : hasPrior ? prior.Job.Id : null;
        var online = TryGetLobbyPlayer(target, out var player);
        var targetName = online ? player.Name : hasOffer ? previousOffer.Reservation.Name : hasPrior ? prior.Name : null;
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
            if (roster is null || (!hasOffer && !hasPrior))
                return;

            roster.Offers.Remove(target);
            roster.Reservations.Remove(target);
            CloseOfferWindow(target);
            Audit(author, recipient, oldJob, null, "removed");
            if (online)
                _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice-removed"));
            RefreshAssignments();
            return;
        }

        var reason = !online ? "target-not-in-lobby"
            : !hasPrior && !hasOffer && roster is { } entries
                && entries.Reservations.Count + entries.Offers.Keys.Count(id => !entries.Reservations.ContainsKey(id)) >= MaxReservations
                ? "roster-limit" : GetRoleEligibilityFailure(player, job.Value);
        if (reason is not null)
        {
            AuditRejection(author, recipient, oldJob, requested, reason);
            _chat.DispatchServerMessage(actor, Loc.GetString(reason == PreferencesLoading
                ? "roundstart-jobs-preferences-loading" : "roundstart-jobs-invalid"));
            return;
        }

        var alreadyReady = _ticker.PlayerGameStatuses.TryGetValue(target, out var status)
            && status == PlayerGameStatus.ReadyToPlay;
        if (oldJob == requested && (hasOffer ? !alreadyReady : alreadyReady))
            return;

        roster ??= AddComp<RoundstartJobRosterComponent>(Spawn());
        CloseOfferWindow(target);
        var reservation = new RoundstartJobReservation(player.Name, job.Value, roster.NextOrder++, actor.Name, actor.UserId);
        var jobName = JobName(job.Value);
        if (alreadyReady)
        {
            roster.Offers.Remove(target);
            roster.Reservations[target] = reservation;
            Audit(author, recipient, hasPrior ? prior.Job.Id : null, requested, "assigned-ready");
            _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice-assigned-ready",
                ("admin", actor.Name), ("job", jobName)));
            RefreshAssignments();
            return;
        }

        if (roster.Reservations.Remove(target))
        {
            Audit(author, recipient, prior.Job.Id, null, "removed-for-offer");
            _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice-removed"));
        }

        var offer = new RoundstartJobOffer(reservation, _timing.RealTime + OfferLifetime);
        roster.Offers[target] = offer;
        Audit(author, recipient, oldJob, requested, hasOffer ? "offer-replaced" : "offered");
        OpenOfferWindow(player, offer);
        _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice",
            ("admin", actor.Name), ("job", jobName)));
        _audio.PlayGlobal(NoticeSound, Filter.SinglePlayer(player), false);
        RefreshAssignments();
    }

    private void RefreshAssignments()
    {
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

    private void OnReservationResolved(ref RoundstartReservationResolvedEvent ev)
    {
        if (GetRoster() is not { } roster)
            return;

        foreach (var (id, entry) in roster.Reservations)
        {
            var assignment = ev.Assignments.GetValueOrDefault(id);
            var honored = ev.Reservations?.TryGetValue(id, out var planned) == true
                && assignment.Job == planned.Job && assignment.Station == planned.Station;
            var ready = ev.ReadyPlayers.Contains(id);
            var online = _players.TryGetSessionById(id, out var player) && player.Status == SessionStatus.InGame;
            var reason = !ready ? "not-ready" : online && !honored ? GetRoleEligibilityFailure(player!, entry.Job) : null;
            var result = honored ? "allocated"
                : reason is not null ? $"not-allocated ({reason})" : "fallback-reservation-unavailable";

            Audit(new AuditParticipant(entry.AdminName, entry.AdminId.UserId), new AuditParticipant(entry.Name, id.UserId),
                entry.Job.Id, assignment.Job?.Id, result);

            if (ready && online && assignment.Job != entry.Job)
                _chat.DispatchServerMessage(player!, Loc.GetString("roundstart-jobs-notice-unfilled"));
        }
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
    /// The public manifest only highlights ready reservations that pass the lobby checks.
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
        return GetRoleEligibilityFailure(player, job);
    }

    private string? GetRoleEligibilityFailure(ICommonSession player, ProtoId<JobPrototype> job)
    {
        // HavePreferencesLoaded alone can see a cache entry whose preferences are still being loaded.
        if (!_preferences.TryGetCachedPreferences(player.UserId, out _))
            return PreferencesLoading;
        if (!_prototypes.TryIndex(job, out var definition) || !definition.SetPreference)
            return "invalid-job";
        if (_bans.GetJobBans(player.UserId)?.Contains(job) == true)
            return "role-ban";
        if (_config.GetCVar(CCVars.GameRoleWhitelist) && !_whitelist.IsAllowed(player, job))
            return "role-whitelist";

        var jobs = new List<ProtoId<JobPrototype>> { job };
        var ev = new StationJobsGetCandidatesEvent(player.UserId, jobs);
        RaiseLocalEvent(ref ev);
        return jobs.Contains(job) ? null : "role-requirements";
    }

    private void Collect(ref CollectRoundstartJobsEvent args)
    {
        if (GetRoster() is not { } roster)
            return;

        args.HasReservations |= roster.Reservations.Count > 0;
        foreach (var (id, entry) in roster.Reservations.OrderBy(pair => pair.Value.Order))
        {
            if (GetEligibilityFailure(id, entry.Job) is null)
                args.Jobs.Add(id, entry.Job);
        }
    }

    private void Reset()
    {
        ClearOffers();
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
