using System.Linq;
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

    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedPunishmentBans = new();
    private readonly HashSet<ProtoId<JobPrototype>> _hardPacifismBannedJobs = new();
    private readonly Dictionary<ICommonSession, ulong> _sessionBanRevisions = new();
    private DateTimeOffset? _nextPunishmentExpiration;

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

    private void ClearPunishmentBans(ICommonSession session)
    {
        _sessionBanRevisions.Remove(session);
        if (_cachedPunishmentBans.Remove(session))
            RecalculatePunishmentExpiration();
    }

    private void RestartPunishmentBans()
    {
        var changed = PrunePunishmentBans(DateTimeOffset.UtcNow);
        RecalculatePunishmentExpiration();
        foreach (var session in changed)
        {
            InvalidateSessionBanLoad(session);
            SendRoleBans(session);
            RaisePunishmentBansChanged(session);
        }
        if (changed.Count > 0)
            PunishmentBansChanged?.Invoke(null);
    }

    private List<ICommonSession> PrunePunishmentBans(DateTimeOffset now)
    {
        var changed = new List<ICommonSession>();
        foreach (var (session, bans) in _cachedPunishmentBans)
        {
            if (session.Status == SessionStatus.Disconnected)
            {
                _cachedPunishmentBans.Remove(session);
                continue;
            }
            if (bans.RemoveAll(ban => !IsActivePunishmentBan(ban, now)) > 0)
                changed.Add(session);
            if (bans.Count == 0)
                _cachedPunishmentBans.Remove(session);
        }
        return changed;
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
        foreach (var (session, bans) in _cachedPunishmentBans)
        {
            if (session.Status == SessionStatus.Disconnected)
                continue;
            foreach (var ban in bans)
            {
                if (ban.Unban == null && ban.ExpirationTime is { } time &&
                    (_nextPunishmentExpiration == null || time < _nextPunishmentExpiration))
                    _nextPunishmentExpiration = time;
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
        ExpirePunishmentCache(now, changed);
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

    private void ExpirePunishmentCache(DateTimeOffset now, Dictionary<ICommonSession, List<BanDef>> changed)
    {
        foreach (var (session, bans) in _cachedPunishmentBans)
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
                _cachedPunishmentBans.Remove(session);
        }
    }

    /// <summary>
    /// Reloads an edited punishment and updates matching online sessions, including an expired ban extended again.
    /// </summary>
    public async Task OnBanEditedAsync(int banId)
    {
        BanDef? ban;
        try
        {
            ban = await _db.GetBanAsync(banId);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Unable to refresh edited punishment #{banId}: {e}");
            return;
        }
        if (ban == null || ban.Type is not (BanType.DClass or BanType.Pacifism or BanType.HardPacifism))
            return;

        var sessions = _playerManager.Sessions.Where(session =>
            _cachedPunishmentBans.TryGetValue(session, out var records) && records.Any(record => record.Id == banId) ||
            BanMatchesPlayer(session, ban));
        ApplyPunishmentBan(ban, sessions, notifyCreation: false);
    }

    private void ApplyPunishmentBan(BanDef ban, IEnumerable<ICommonSession> sessions, bool notifyCreation)
    {
        var active = IsActivePunishmentBan(ban);
        foreach (var session in sessions)
        {
            if (session.Status == SessionStatus.Disconnected)
                continue;
            InvalidateSessionBanLoad(session);
            if (_cachedPunishmentBans.TryGetValue(session, out var bans))
            {
                bans.RemoveAll(record => record.Id == ban.Id);
                if (bans.Count == 0 && !active)
                    _cachedPunishmentBans.Remove(session);
            }
            if (active)
            {
                if (bans == null)
                    _cachedPunishmentBans[session] = bans = [];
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

    private BanDef? GetActivePunishmentBan(ICommonSession session, BanType type)
    {
        if (_cachedPunishmentBans.TryGetValue(session, out var bans))
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var ban in bans)
            {
                if (ban.Type == type && IsActivePunishmentBan(ban, now))
                    return ban;
            }
        }
        return null;
    }

    public bool IsDClassBanned(ICommonSession player) => GetActivePunishmentBan(player, BanType.DClass) != null;
    public bool IsPacifismBanned(ICommonSession player) => GetActivePunishmentBan(player, BanType.Pacifism) != null;
    public bool IsHardPacifismBanned(ICommonSession player) => GetActivePunishmentBan(player, BanType.HardPacifism) != null;
    public bool IsDClassBanned(NetUserId userId) => _playerManager.TryGetSessionById(userId, out var session) && IsDClassBanned(session);
    public bool IsPacifismBanned(NetUserId userId) => _playerManager.TryGetSessionById(userId, out var session) && IsPacifismBanned(session);
    public bool IsHardPacifismBanned(NetUserId userId) => _playerManager.TryGetSessionById(userId, out var session) && IsHardPacifismBanned(session);

    public BanDef? GetHighestActivePunishmentBan(ICommonSession player)
    {
        BanDef? highest = null;
        if (!_cachedPunishmentBans.TryGetValue(player, out var bans))
            return null;
        var now = DateTimeOffset.UtcNow;
        foreach (var ban in bans)
        {
            if (!IsActivePunishmentBan(ban, now))
                continue;
            if (ban.Type == BanType.DClass)
                return ban;
            if (highest == null || highest.Type == BanType.Pacifism && ban.Type == BanType.HardPacifism)
                highest = ban;
        }
        return highest;
    }

    private HashSet<ProtoId<T>> GetExplicitRoleBans<T>(ICommonSession session) where T : class, IPrototype
    {
        var result = new HashSet<ProtoId<T>>();
        var dbType = PrototypeKindToDbType<T>();
        if (_cachedRoleBans.TryGetValue(session, out var bans))
        {
            foreach (var ban in bans)
            foreach (var role in ban.Roles ?? [])
            {
                if (role.RoleType == dbType)
                    result.Add(role.RoleId);
            }
        }
        return result;
    }

    private HashSet<ProtoId<T>> GetPunishmentRoleBans<T>(ICommonSession session) where T : class, IPrototype
    {
        var result = GetExplicitRoleBans<T>(session);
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
        banDef = (await _db.AddBanAsync(banDef)).WithWebhookReason(banDef.WebhookReason);
        OnBanCreated?.Invoke(banDef);

        // Creation observers can already pardon or edit the committed row. Read its final state once,
        // without retrying the write or retaining a background refresh queue.
        try
        {
            if (await _db.GetBanAsync(banDef.Id!.Value) is { } current)
                banDef = current.WithWebhookReason(banDef.WebhookReason);
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Unable to reread created punishment #{banDef.Id}: {e}");
        }

        var message = Loc.GetString("punishment-ban-admin-alert",
            ("admin", adminName), ("id", banDef.Id ?? 0),
            ("type", Loc.GetString(PunishmentTypeKey(banType))),
            ("target", banInfo.Users.Count > 0
                ? string.Join(", ", banInfo.Users.Select(user => user.UserName))
                : Loc.GetString("punishment-ban-target-ip-hwid")),
            ("reason", banDef.Reason), ("expires", PunishmentExpiration(banDef)));
        _sawmill.Info(message);
        _chat.SendAdminAlert(message);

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

        foreach (var session in _playerManager.Sessions)
        {
            var removed = false;
            var active = false;
            if (_cachedPunishmentBans.TryGetValue(session, out var bans))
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
                    _cachedPunishmentBans.Remove(session);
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
