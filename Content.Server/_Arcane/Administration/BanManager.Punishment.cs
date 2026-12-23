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
using static Content.Shared._Arcane.Administration.PunishmentRestrictionConstants;

namespace Content.Server.Administration.Managers;

public sealed partial class BanManager
{
    private static readonly ProtoId<PunishmentBanConfigPrototype> PunishmentConfig = "PunishmentBans";

    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedDClassBans = new();
    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedPacifismBans = new();
    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedHardPacifismBans = new();
    private readonly HashSet<ProtoId<JobPrototype>> _hardPacifismBannedJobs = new();
    private readonly Dictionary<ICommonSession, ulong> _punishmentBanRevisions = new();
    // Only creation uses this epoch; login snapshots remain per session, including unrelated logins.
    private ulong _punishmentBanEditRevision;
    private DateTimeOffset? _nextPunishmentExpiration;

    public IReadOnlySet<ProtoId<JobPrototype>> HardPacifismBannedJobs => _hardPacifismBannedJobs;
    public DateTimeOffset? NextPunishmentExpiration => _nextPunishmentExpiration;
    public event Action? PunishmentBansChanged;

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
        _punishmentBanRevisions.TryAdd(session, 0);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            if (session.Status == SessionStatus.Disconnected || !_punishmentBanRevisions.TryGetValue(session, out var revision))
                return;

            var bans = await _db.GetPunishmentBansAsync(channel.RemoteEndPoint.Address, session.UserId,
                data.HWId, data.ModernHWIds);
            cancel.ThrowIfCancellationRequested();

            if (session.Status == SessionStatus.Disconnected || !_punishmentBanRevisions.TryGetValue(session, out var current))
                return;

            // Only a mutation affecting this session invalidates its in-flight login snapshot.
            if (revision != current)
                continue;

            _cachedDClassBans[session] = [];
            _cachedPacifismBans[session] = [];
            _cachedHardPacifismBans[session] = [];
            foreach (var ban in bans)
                GetPunishmentCache(ban.Type)[session].Add(ban);
            RecalculatePunishmentExpiration();
            RaisePunishmentBansChanged(session);
            return;
        }
    }

    private void ClearPunishmentBans(ICommonSession session)
    {
        _cachedDClassBans.Remove(session);
        _cachedPacifismBans.Remove(session);
        _cachedHardPacifismBans.Remove(session);
        _punishmentBanRevisions.Remove(session);
        RecalculatePunishmentExpiration();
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
        PunishmentBansChanged?.Invoke();
    }

    private static void PrunePunishmentBans(Dictionary<ICommonSession, List<BanDef>> cache)
    {
        foreach (var (session, bans) in cache.ToArray())
        {
            if (session.Status == SessionStatus.Disconnected)
                cache.Remove(session);
            else
                bans.RemoveAll(ban => !IsActivePunishmentBan(ban));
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

    private void InvalidatePunishmentBanLoad(ICommonSession session)
    {
        _punishmentBanRevisions[session] = _punishmentBanRevisions.GetValueOrDefault(session) + 1;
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

            InvalidatePunishmentBanLoad(session);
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
            PunishmentBansChanged?.Invoke();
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
        }
    }

    /// <summary>
    /// Reloads an edited punishment and updates matching online sessions, including an expired ban extended again.
    /// </summary>
    public async Task OnBanEditedAsync(int banId)
    {
        while (true)
        {
            var revisions = new Dictionary<ICommonSession, ulong>(_punishmentBanRevisions);
            var ban = await _db.GetBanAsync(banId);
            if (ban == null || ban.Type is not (BanType.DClass or BanType.Pacifism or BanType.HardPacifism))
                return;

            var cache = GetPunishmentCache(ban.Type);
            var sessions = _playerManager.Sessions.Where(session =>
                cache.TryGetValue(session, out var records) && records.Any(record => record.Id == banId) ||
                BanMatchesPlayer(session, ban)).ToArray();
            // A pardon or another edit must not be overwritten by an older database response.
            if (sessions.Any(session => revisions.GetValueOrDefault(session) != _punishmentBanRevisions.GetValueOrDefault(session)))
                continue;

            _punishmentBanEditRevision++;
            foreach (var session in sessions)
            {
                InvalidatePunishmentBanLoad(session);
                if (!cache.TryGetValue(session, out var bans))
                    cache[session] = bans = [];
                bans.RemoveAll(record => record.Id == banId);
                if (IsActivePunishmentBan(ban))
                    bans.Add(ban);
            }
            RecalculatePunishmentExpiration();
            foreach (var session in sessions)
            {
                SendRoleBans(session);
                RaisePunishmentBansChanged(session);
            }
            PunishmentBansChanged?.Invoke();
            return;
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
        var cache = GetPunishmentCache(banType);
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
            ("target", string.Join(", ", banInfo.Users.Select(user => user.UserName))),
            ("reason", banDef.Reason), ("expires", PunishmentExpiration(banDef)));
        _sawmill.Info(message);
        _chat.SendAdminAlert(message);

        // Creation events and awaited I/O may have allowed a pardon/edit to supersede the returned row.
        while (revision != _punishmentBanEditRevision)
        {
            revision = _punishmentBanEditRevision;
            var current = await _db.GetBanAsync(banDef.Id!.Value);
            if (current == null)
                return banDef;
            banDef = current.WithWebhookReason(banDef.WebhookReason);
        }
        var active = IsActivePunishmentBan(banDef);
        foreach (var session in _playerManager.Sessions)
        {
            if (!BanMatchesPlayer(session, banDef))
                continue;

            InvalidatePunishmentBanLoad(session);
            if (!cache.TryGetValue(session, out var bans))
                cache[session] = bans = [];
            bans.RemoveAll(ban => ban.Id == banDef.Id);
            if (active)
                bans.Add(banDef);
            SendRoleBans(session);
            if (active)
                NotifyPunishmentBan(session, banDef);
            RaisePunishmentBansChanged(session);
        }
        RecalculatePunishmentExpiration();
        PunishmentBansChanged?.Invoke();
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
            }
            if (!removed && !BanMatchesPlayer(session, ban))
                continue;

            InvalidatePunishmentBanLoad(session);
            if (!removed)
                continue;
            SendRoleBans(session);
            if (active)
                _chat.DispatchServerMessage(session, Loc.GetString("punishment-ban-pardoned", ("type", Loc.GetString(PunishmentTypeKey(ban.Type)))));
            RaisePunishmentBansChanged(session);
        }
        RecalculatePunishmentExpiration();
        PunishmentBansChanged?.Invoke();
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
            : Loc.GetString("server-ban-string-never");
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
