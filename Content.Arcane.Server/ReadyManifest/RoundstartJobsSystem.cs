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
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// Owns pre-round roster administration and projects the public reservation counts.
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

    private const int MaxReservations = 512;
    private static readonly SoundPathSpecifier NoticeSound = new("/Audio/Effects/adminhelp.ogg");
    private readonly Dictionary<ICommonSession, RoundstartJobsEui> _windows = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CollectRoundstartJobsEvent>(Collect);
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

    public bool CanManage(ICommonSession player) => player.Status == SessionStatus.InGame
        && _ticker.LobbyEnabled && !_ticker.IsStartingRound && _ticker.RunLevel == GameRunLevel.PreRoundLobby && _admins.HasAdminFlag(player, AdminFlags.Admin);

    public bool TryOpen(ICommonSession player)
    {
        if (!CanManage(player))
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
        if (!CanManage(viewer))
            return new([], []);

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

    /// <summary>
    /// Numeric counts disclose no target accounts or character names.
    /// </summary>
    public Dictionary<ProtoId<JobPrototype>, int> PublicCounts()
    {
        var result = new Dictionary<ProtoId<JobPrototype>, int>();
        if (GetRoster() is not { } roster)
            return result;

        foreach (var entry in roster.Reservations.Values)
            result[entry.Job] = result.GetValueOrDefault(entry.Job) + 1;

        return result;
    }

    public ProtoId<JobPrototype>? OwnJob(NetUserId player)
    {
        return GetRoster() is { } roster && roster.Reservations.TryGetValue(player, out var entry)
            ? (ProtoId<JobPrototype>?) entry.Job
            : null;
    }

    public void SetJob(ICommonSession actor, NetUserId target, ProtoId<JobPrototype>? job)
    {
        if (!CanManage(actor))
            return;

        var roster = GetRoster();
        if (job is null)
        {
            if (roster == null || !roster.Reservations.Remove(target, out var removed))
                return;

            _logs.Add(LogType.AdminMessage, LogImpact.Medium,
                $"Roundstart roster: {actor:Player} removed {removed.Job} from {removed.Name} ({target}).");
            if (TryGetLobbyPlayer(target, out var online))
                _chat.DispatchServerMessage(online, Loc.GetString("roundstart-jobs-notice-removed"));
        }
        else
        {
            // New reservations may only target current lobby players; existing ones can be edited offline.
            var online = TryGetLobbyPlayer(target, out var player);
            var hasPrior = roster?.Reservations.TryGetValue(target, out _) == true;
            if ((!online && !hasPrior)
                || (!hasPrior && roster?.Reservations.Count >= MaxReservations)
                || !_prototypes.TryIndex(job.Value, out var definition)
                || !definition.SetPreference
                || (_bans.GetJobBans(target)?.Contains(job.Value) ?? false)
                || (online && _config.GetCVar(CCVars.GameRoleWhitelist) && !_whitelist.IsAllowed(player, job.Value)))
            {
                _chat.DispatchServerMessage(actor, Loc.GetString("roundstart-jobs-invalid"));
                return;
            }

            roster ??= AddComp<RoundstartJobRosterComponent>(Spawn());
            if (hasPrior && roster.Reservations[target].Job == job)
                return;

            var name = online ? player.Name : roster.Reservations[target].Name;
            roster.Reservations[target] = new RoundstartJobReservation(name, job.Value, roster.NextOrder++);
            _logs.Add(LogType.AdminMessage, LogImpact.Medium,
                $"Roundstart roster: {actor:Player} assigned {job} to {name} ({target}).");
            if (online)
            {
                _chat.DispatchServerMessage(player, Loc.GetString("roundstart-jobs-notice",
                    ("admin", actor.Name), ("job", definition.LocalizedName)));
                _audio.PlayGlobal(NoticeSound, Filter.SinglePlayer(player), false);
            }
        }

        Refresh();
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

    private void Collect(CollectRoundstartJobsEvent args)
    {
        if (GetRoster() is not { } roster)
            return;

        foreach (var (id, entry) in roster.Reservations.OrderBy(pair => pair.Value.Order))
        {
            if (!_ticker.PlayerGameStatuses.TryGetValue(id, out var status) || status != PlayerGameStatus.ReadyToPlay
                || !_prototypes.TryIndex(entry.Job, out var job) || !job.SetPreference
                || (_bans.GetJobBans(id)?.Contains(entry.Job) ?? false)
                || (_config.GetCVar(CCVars.GameRoleWhitelist) && TryGetLobbyPlayer(id, out var player) && !_whitelist.IsAllowed(player, entry.Job)))
                continue;

            args.Jobs.Add(id, entry.Job);
        }
    }

    private void Reset()
    {
        GetRoster()?.Reservations.Clear();
        foreach (var window in _windows.Values.ToArray())
            window.Close();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.PreRoundLobby)
            Reset();
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (!CanManage(args.Player) && _windows.TryGetValue(args.Player, out var window))
            window.Close();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args) => Refresh();

    private void Refresh()
    {
        foreach (var window in _windows.Values)
            window.StateDirty();
    }
}
