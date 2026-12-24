using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._Arcane.Administration;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Timer = Robust.Shared.Timing.Timer;
using static Content.Shared._Arcane.Administration.PunishmentRestrictionConstants;

namespace Content.Server.Administration.Managers;

public sealed partial class BanManager
{
    private static readonly ProtoId<PunishmentBanConfigPrototype> PunishmentConfig = "PunishmentBans";

    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedDClassBans = new();
    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedPacifismBans = new();
    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedHardPacifismBans = new();
    private readonly HashSet<ProtoId<JobPrototype>> _hardPacifismBannedJobs = new();
    private readonly Dictionary<ICommonSession, ulong> _sessionBanRevisions = new();
    // Committed edits/pardons invalidate shared row refreshes; login snapshots remain per session.
    private ulong _punishmentBanEditRevision;
    private DateTimeOffset? _nextPunishmentExpiration;
    private readonly Dictionary<int, bool> _pendingPunishmentRefreshes = new();
    private const int PunishmentRefreshRetryMs = 5_000;
    private const int PunishmentRefreshRetryMaxMs = 60_000;
    private int _punishmentRefreshDelayMs = PunishmentRefreshRetryMs;
    [Dependency] private ITimerManager _punishmentTimers = default!;
    private bool _punishmentRefreshPending;

    public IReadOnlySet<ProtoId<JobPrototype>> HardPacifismBannedJobs => _hardPacifismBannedJobs;
    public DateTimeOffset? NextPunishmentExpiration => _nextPunishmentExpiration;
    public event Action<BanDef?>? PunishmentBansChanged;

    private void InitializePunishmentBans()
    {
        RebuildPunishmentJobs();
        _prototypeManager.PrototypesReloaded += OnPunishmentPrototypesReloaded;
        _userDbData.AddOnFinishLoad(NotifyPlayerActivePunishmentBan);
    }

    private void OnPunishmentPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<DepartmentPrototype>() && !args.WasModified<JobPrototype>() &&
            !args.WasModified<PunishmentBanConfigPrototype>())
            return;

        RebuildPunishmentJobs();
        foreach (var session in _playerManager.Sessions)
            SendRoleBans(session);
    }

    private void RebuildPunishmentJobs()
    {
        var config = _prototypeManager.Index(PunishmentConfig);
        _hardPacifismBannedJobs.Clear();
        _hardPacifismBannedJobs.UnionWith(config.HardRestrictedJobs);
        foreach (var department in config.HardRestrictedDepartments)
        {
            if (_prototypeManager.TryIndex(department, out var definition))
                _hardPacifismBannedJobs.UnionWith(definition.Roles);
        }
    }

    private async Task CachePunishmentBans(ICommonSession session, CancellationToken cancel)
    {
        var channel = session.Channel;
        var data = channel.UserData;
        cancel.ThrowIfCancellationRequested();
        if (session.Status == SessionStatus.Disconnected)
            return;
        _sessionBanRevisions.TryAdd(session, 0);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            if (session.Status == SessionStatus.Disconnected || !_sessionBanRevisions.TryGetValue(session, out var revision))
                return;

            var bans = await _db.GetPunishmentBansAsync(channel.RemoteEndPoint.Address, session.UserId,
                data.HWId, data.ModernHWIds);
            cancel.ThrowIfCancellationRequested();

            if (session.Status == SessionStatus.Disconnected || !_sessionBanRevisions.TryGetValue(session, out var current))
                return;

            // Only a mutation affecting this session invalidates its in-flight login snapshot.
            if (revision != current)
                continue;

            var changed = RemovePunishmentCacheEntries(session);
            foreach (var ban in bans)
            {
                var cache = GetPunishmentCache(ban.Type);
                if (!cache.TryGetValue(session, out var records))
                    cache[session] = records = [];
                records.Add(ban);
            }
            if (changed || bans.Count > 0)
                RecalculatePunishmentExpiration();
            RaisePunishmentBansChanged(session);
            return;
        }
    }

    private void ClearPunishmentBans(ICommonSession session)
    {
        _sessionBanRevisions.Remove(session);
        if (RemovePunishmentCacheEntries(session))
            RecalculatePunishmentExpiration();
    }

    private bool RemovePunishmentCacheEntries(ICommonSession session)
    {
        return _cachedDClassBans.Remove(session) |
            _cachedPacifismBans.Remove(session) |
            _cachedHardPacifismBans.Remove(session);
    }

    private void RestartPunishmentBans()
    {
        PrunePunishmentBans(_cachedDClassBans);
        PrunePunishmentBans(_cachedPacifismBans);
        PrunePunishmentBans(_cachedHardPacifismBans);
        RecalculatePunishmentExpiration();
        foreach (var session in _playerManager.Sessions)
        {
            SendRoleBans(session);
            RaisePunishmentBansChanged(session);
        }
        PunishmentBansChanged?.Invoke(null);
    }

    private static void PrunePunishmentBans(Dictionary<ICommonSession, List<BanDef>> cache)
    {
        foreach (var (session, bans) in cache.ToArray())
        {
            if (session.Status == SessionStatus.Disconnected)
                cache.Remove(session);
            else
            {
                bans.RemoveAll(ban => !IsActivePunishmentBan(ban));
                if (bans.Count == 0)
                    cache.Remove(session);
            }
        }
    }

    private static bool IsActivePunishmentBan(BanDef ban)
    {
        return IsActivePunishmentBan(ban, DateTimeOffset.UtcNow);
    }

    private static bool IsActivePunishmentBan(BanDef ban, DateTimeOffset now)
    {
        return ban.Unban == null && (ban.ExpirationTime == null || ban.ExpirationTime > now);
    }

    private void RecalculatePunishmentExpiration()
    {
        // Keep already-due deadlines until the expiry path has removed and announced them.
        _nextPunishmentExpiration = null;
        FindNextPunishmentExpiration(_cachedDClassBans, ref _nextPunishmentExpiration);
        FindNextPunishmentExpiration(_cachedPacifismBans, ref _nextPunishmentExpiration);
        FindNextPunishmentExpiration(_cachedHardPacifismBans, ref _nextPunishmentExpiration);
    }

    private static void FindNextPunishmentExpiration(Dictionary<ICommonSession, List<BanDef>> cache,
        ref DateTimeOffset? next)
    {
        foreach (var (session, bans) in cache)
        {
            if (session.Status == SessionStatus.Disconnected)
                continue;
            foreach (var ban in bans)
            {
                if (ban.Unban == null && ban.ExpirationTime is { } time && (next == null || time < next))
                    next = time;
            }
        }
    }

    private void InvalidateSessionBanLoad(ICommonSession session)
    {
        _sessionBanRevisions[session] = _sessionBanRevisions.GetValueOrDefault(session) + 1;
    }

    /// <summary>
    /// Processes the nearest due deadline using the UTC clock supplied by the owning simulation system.
    /// </summary>
    public void ExpirePunishmentBans(DateTimeOffset now)
    {
        if (_nextPunishmentExpiration is not { } expiration || now < expiration)
            return;

        var changed = new Dictionary<ICommonSession, List<BanDef>>();
        ExpirePunishmentCache(_cachedDClassBans, now, changed);
        ExpirePunishmentCache(_cachedPacifismBans, now, changed);
        ExpirePunishmentCache(_cachedHardPacifismBans, now, changed);
        RecalculatePunishmentExpiration();
        foreach (var (session, expired) in changed)
        {
            if (session.Status == SessionStatus.Disconnected)
                continue;

            InvalidateSessionBanLoad(session);
            SendRoleBans(session);
            RaisePunishmentBansChanged(session);
            foreach (var ban in expired)
            {
                if (ban.Unban == null)
                    _chat.DispatchServerMessage(session, Loc.GetString("punishment-ban-expired",
                        ("type", Loc.GetString(PunishmentTypeKey(ban.Type))), ("id", ban.Id ?? 0)));
            }
        }
        if (changed.Count > 0)
            PunishmentBansChanged?.Invoke(null);
    }

    private static void ExpirePunishmentCache(Dictionary<ICommonSession, List<BanDef>> cache,
        DateTimeOffset now, Dictionary<ICommonSession, List<BanDef>> changed)
    {
        foreach (var (session, bans) in cache)
        {
            for (var index = bans.Count - 1; index >= 0; index--)
            {
                var ban = bans[index];
                if (IsActivePunishmentBan(ban, now))
                    continue;
                bans.RemoveAt(index);
                if (!changed.TryGetValue(session, out var expired))
                    changed[session] = expired = [];
                expired.Add(ban);
            }
            if (bans.Count == 0)
                cache.Remove(session);
        }
    }

    /// <summary>
    /// Reloads an edited punishment and updates matching online sessions, including an expired ban extended again.
    /// </summary>
    public async Task OnBanEditedAsync(int banId)
    {
        // The write has committed, even if the following read fails.
        _punishmentBanEditRevision++;
        await RefreshPunishmentBanAsync(banId);
    }

    private async Task<BanDef?> RefreshPunishmentBanAsync(int banId, bool notifyCreation = false)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var revision = _punishmentBanEditRevision;
            var revisions = new Dictionary<ICommonSession, ulong>(_sessionBanRevisions);
            BanDef? ban;
            try
            {
                ban = await _db.GetBanAsync(banId);
            }
            catch (Exception e)
            {
                // Retry only the read; never replay a committed creation, edit or pardon.
                _sawmill.Warning($"Unable to refresh committed punishment #{banId}, will retry: {e}");
                QueuePunishmentRefresh(banId, notifyCreation);
                return null;
            }

            if (ban == null || ban.Type is not (BanType.DClass or BanType.Pacifism or BanType.HardPacifism))
                return null;

            var cache = GetPunishmentCache(ban.Type);
            var sessions = _playerManager.Sessions.Where(session =>
                cache.TryGetValue(session, out var records) && records.Any(record => record.Id == banId) ||
                BanMatchesPlayer(session, ban)).ToArray();
            if (revision != _punishmentBanEditRevision ||
                sessions.Any(session => revisions.GetValueOrDefault(session) != _sessionBanRevisions.GetValueOrDefault(session)))
                continue;

            _punishmentBanEditRevision++;
            if (_pendingPunishmentRefreshes.Remove(banId, out var pendingNotice))
                notifyCreation |= pendingNotice;
            ApplyPunishmentBan(ban, sessions, notifyCreation);
            return ban;
        }

        // Repeated concurrent moderation changes must not turn a single operation into an unbounded read loop.
        QueuePunishmentRefresh(banId, notifyCreation);
        return null;
    }

    private void ApplyPunishmentBan(BanDef ban, IEnumerable<ICommonSession> sessions, bool notifyCreation)
    {
        var cache = GetPunishmentCache(ban.Type);
        var active = IsActivePunishmentBan(ban);
        foreach (var session in sessions)
        {
            InvalidateSessionBanLoad(session);
            if (cache.TryGetValue(session, out var bans))
            {
                bans.RemoveAll(record => record.Id == ban.Id);
                if (bans.Count == 0 && !active)
                    cache.Remove(session);
            }
            if (active)
            {
                if (bans == null)
                    cache[session] = bans = [];
                bans.Add(ban);
            }
            SendRoleBans(session);
            if (active && notifyCreation)
                NotifyPunishmentBan(session, ban);
            RaisePunishmentBansChanged(session);
        }
        RecalculatePunishmentExpiration();
        PunishmentBansChanged?.Invoke(ban);
    }

    private void QueuePunishmentRefresh(int banId, bool notifyCreation)
    {
        _pendingPunishmentRefreshes[banId] = notifyCreation || _pendingPunishmentRefreshes.GetValueOrDefault(banId);
        SchedulePunishmentRefresh();
    }

    private void SchedulePunishmentRefresh()
    {
        if (_punishmentRefreshPending || _pendingPunishmentRefreshes.Count == 0)
            return;

        _punishmentRefreshPending = true;
        // Server-owned, one-shot timer: a moderator closing the window or a round restart must not
        // discard committed mutations. The timer manager stops on server shutdown.
        _punishmentTimers.AddTimer(new Timer(_punishmentRefreshDelayMs, false, RetryPunishmentRefreshes), CancellationToken.None);
    }

    private async void RetryPunishmentRefreshes()
    {
        var failed = false;
        try
        {
            // Cap each batch and avoid spinning during a sustained database outage.
            foreach (var banId in _pendingPunishmentRefreshes.Keys.Take(16).ToArray())
            {
                // A concurrent pardon can supersede an item while another read is pending.
                if (!_pendingPunishmentRefreshes.Remove(banId, out var notifyCreation))
                    continue;

                await RefreshPunishmentBanAsync(banId, notifyCreation);
                failed |= _pendingPunishmentRefreshes.ContainsKey(banId);
            }
        }
        catch (Exception e)
        {
            _sawmill.Error($"Unexpected error applying refreshed punishment bans: {e}");
        }
        finally
        {
            _punishmentRefreshDelayMs = failed && _pendingPunishmentRefreshes.Count > 0
                ? Math.Min(_punishmentRefreshDelayMs * 2, PunishmentRefreshRetryMaxMs)
                : PunishmentRefreshRetryMs;
            _punishmentRefreshPending = false;
            SchedulePunishmentRefresh();
        }
    }

    private static BanDef? GetActivePunishmentBan(Dictionary<ICommonSession, List<BanDef>> cache, ICommonSession session)
    {
        if (!cache.TryGetValue(session, out var bans))
            return null;

        foreach (var ban in bans)
        {
            if (IsActivePunishmentBan(ban))
                return ban;
        }

        return null;
    }

    public bool IsDClassBanned(ICommonSession player) => GetActivePunishmentBan(_cachedDClassBans, player) != null;
    public bool IsPacifismBanned(ICommonSession player) => GetActivePunishmentBan(_cachedPacifismBans, player) != null;
    public bool IsHardPacifismBanned(ICommonSession player) => GetActivePunishmentBan(_cachedHardPacifismBans, player) != null;
    public bool IsDClassBanned(NetUserId userId) => _playerManager.TryGetSessionById(userId, out var session) && IsDClassBanned(session);
    public bool IsPacifismBanned(NetUserId userId) => _playerManager.TryGetSessionById(userId, out var session) && IsPacifismBanned(session);
    public bool IsHardPacifismBanned(NetUserId userId) => _playerManager.TryGetSessionById(userId, out var session) && IsHardPacifismBanned(session);

    public BanDef? GetHighestActivePunishmentBan(ICommonSession player)
    {
        return GetActivePunishmentBan(_cachedDClassBans, player)
            ?? GetActivePunishmentBan(_cachedHardPacifismBans, player)
            ?? GetActivePunishmentBan(_cachedPacifismBans, player);
    }

    private HashSet<ProtoId<T>> GetPunishmentRoleBans<T>(ICommonSession session) where T : class, IPrototype
    {
        var dbType = PrototypeKindToDbType<T>();
        var result = new HashSet<ProtoId<T>>();
        if (_cachedRoleBans.TryGetValue(session, out var bans))
        {
            foreach (var ban in bans)
            foreach (var role in ban.Roles ?? [])
            {
                if (role.RoleType == dbType)
                    result.Add(role.RoleId);
            }
        }

        var dclass = IsDClassBanned(session);
        if (typeof(T) == typeof(AntagPrototype) || dclass)
        {
            foreach (var proto in _prototypeManager.EnumeratePrototypes<T>())
                result.Add(proto.ID);
        }
        else
        {
            foreach (var job in _hardPacifismBannedJobs)
                result.Add(job.Id);
        }

        if (dclass && typeof(T) == typeof(JobPrototype))
            result.Remove(DClassJob.Id);

        return result;
    }

    private HashSet<BanRoleDef> GetPunishmentRoleBans(ICommonSession session)
    {
        var result = new HashSet<BanRoleDef>();
        foreach (var job in GetPunishmentRoleBans<JobPrototype>(session))
            result.Add(new BanRoleDef(DbTypeJob, job));
        foreach (var antag in GetPunishmentRoleBans<AntagPrototype>(session))
            result.Add(new BanRoleDef(DbTypeAntag, antag));
        return result;
    }

    public Task<BanDef> CreateDClassBan(CreateServerBanInfo banInfo) => CreatePunishmentBan(banInfo, BanType.DClass);
    public Task<BanDef> CreatePacifismBan(CreateServerBanInfo banInfo) => CreatePunishmentBan(banInfo, BanType.Pacifism);
    public Task<BanDef> CreateHardPacifismBan(CreateServerBanInfo banInfo) => CreatePunishmentBan(banInfo, BanType.HardPacifism);

    private Dictionary<ICommonSession, List<BanDef>> GetPunishmentCache(BanType type)
    {
        return type switch
        {
            BanType.DClass => _cachedDClassBans,
            BanType.Pacifism => _cachedPacifismBans,
            BanType.HardPacifism => _cachedHardPacifismBans,
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
    }

    private async Task<BanDef> CreatePunishmentBan(CreateServerBanInfo banInfo, BanType banType)
    {
        var adminName = Loc.GetString("system-user");
        if (banInfo.BanningAdmin is { } admin)
        {
            adminName = _playerManager.TryGetSessionById(admin, out var adminSession)
                ? adminSession.Name
                : (await _db.GetPlayerRecordByUserId(admin))?.LastSeenUserName ?? admin.ToString();
        }

        var (banDef, _) = await CreateBanDef(banInfo, banType, null);
        var revision = _punishmentBanEditRevision;
        banDef = (await _db.AddBanAsync(banDef)).WithWebhookReason(banDef.WebhookReason);
        OnBanCreated?.Invoke(banDef);

        var message = Loc.GetString("punishment-ban-admin-alert",
            ("admin", adminName), ("id", banDef.Id ?? 0),
            ("type", Loc.GetString(PunishmentTypeKey(banType))),
            ("target", banInfo.Users.Count > 0
                ? string.Join(", ", banInfo.Users.Select(user => user.UserName))
                : Loc.GetString("punishment-ban-target-ip-hwid")),
            ("reason", banDef.Reason), ("expires", PunishmentExpiration(banDef)));
        _sawmill.Info(message);
        _chat.SendAdminAlert(message);

        // A concurrent pardon/edit can supersede the INSERT result. If the read fails,
        // retain the committed ID for the moderator while a server-owned retry reconciles the cache.
        if (revision != _punishmentBanEditRevision)
        {
            var current = await RefreshPunishmentBanAsync(banDef.Id!.Value, notifyCreation: true);
            return current?.WithWebhookReason(banDef.WebhookReason) ?? banDef;
        }

        ApplyPunishmentBan(banDef, _playerManager.Sessions.Where(session => BanMatchesPlayer(session, banDef)), notifyCreation: true);
        return banDef;
    }

    public async Task OnPunishmentBanPardonedAsync(int banId, BanDef? knownBan = null)
    {
        var ban = knownBan ?? await _db.GetBanAsync(banId);
        if (ban == null)
            return;
        if (ban.Type is not (BanType.DClass or BanType.Pacifism or BanType.HardPacifism))
            return;

        _punishmentBanEditRevision++;
        _pendingPunishmentRefreshes.Remove(banId);
        var cache = GetPunishmentCache(ban.Type);
        foreach (var session in _playerManager.Sessions)
        {
            var removed = false;
            var active = false;
            if (cache.TryGetValue(session, out var bans))
            {
                for (var index = bans.Count - 1; index >= 0; index--)
                {
                    if (bans[index].Id != banId)
                        continue;
                    active |= IsActivePunishmentBan(bans[index]);
                    bans.RemoveAt(index);
                    removed = true;
                }
                if (bans.Count == 0)
                    cache.Remove(session);
            }
            if (!removed && !BanMatchesPlayer(session, ban))
                continue;

            InvalidateSessionBanLoad(session);
            if (!removed)
                continue;
            SendRoleBans(session);
            if (active)
                _chat.DispatchServerMessage(session, Loc.GetString("punishment-ban-pardoned", ("type", Loc.GetString(PunishmentTypeKey(ban.Type)))));
            RaisePunishmentBansChanged(session);
        }
        RecalculatePunishmentExpiration();
        PunishmentBansChanged?.Invoke(ban);
    }

    private void RaisePunishmentBansChanged(ICommonSession session)
    {
        var ev = new Content.Server._Arcane.Administration.PlayerPunishmentBansChangedEvent(session);
        _entityManager.EventBus.RaiseEvent(EventSource.Local, ref ev);
    }

    private void NotifyPlayerActivePunishmentBan(ICommonSession session)
    {
        if (GetHighestActivePunishmentBan(session) is { } ban)
            NotifyPunishmentBan(session, ban);
    }

    private void NotifyPunishmentBan(ICommonSession session, BanDef ban)
    {
        var key = ban.Type switch
        {
            BanType.DClass => "punishment-ban-dclass-active",
            BanType.Pacifism => "punishment-ban-pacifism-active",
            BanType.HardPacifism => "punishment-ban-hard-pacifism-active",
            _ => throw new ArgumentOutOfRangeException(nameof(ban)),
        };
        _chat.DispatchServerMessage(session, Loc.GetString(key, ("reason", ban.Reason), ("expires", PunishmentExpiration(ban))));
    }

    private static string PunishmentExpiration(BanDef ban)
    {
        return ban.ExpirationTime is { } expires
            ? expires.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'")
            : Loc.GetString("punishment-ban-expires-permanent");
    }

    private static string PunishmentTypeKey(BanType type)
    {
        return type switch
        {
            BanType.DClass => "ban-panel-dclass",
            BanType.Pacifism => "ban-panel-pacifism",
            BanType.HardPacifism => "ban-panel-hard-pacifism",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
    }
}
