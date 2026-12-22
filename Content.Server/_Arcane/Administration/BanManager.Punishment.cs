using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.Managers;

public sealed partial class BanManager
{
    private static readonly ProtoId<JobPrototype> DClassJob = "DClass";
    private static readonly ProtoId<JobPrototype> ChiefMedicalOfficerJob = "ChiefMedicalOfficer";
    private static readonly ProtoId<JobPrototype> ChemistJob = "Chemist";
    private static readonly ProtoId<DepartmentPrototype> SecurityDepartment = "Security";

    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedDClassBans = new();
    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedPacifismBans = new();
    private readonly Dictionary<ICommonSession, List<BanDef>> _cachedHardPacifismBans = new();
    private readonly HashSet<ProtoId<JobPrototype>> _hardPacifismBannedJobs = new();
    private ulong _punishmentBanRevision;

    public IReadOnlySet<ProtoId<JobPrototype>> HardPacifismBannedJobs => _hardPacifismBannedJobs;

    private void InitializePunishmentBans()
    {
        RebuildPunishmentJobs();
        _prototypeManager.PrototypesReloaded += OnPunishmentPrototypesReloaded;
        _userDbData.AddOnFinishLoad(NotifyPlayerActivePunishmentBan);
    }

    private void OnPunishmentPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<DepartmentPrototype>() && !args.WasModified<JobPrototype>())
            return;

        RebuildPunishmentJobs();
        foreach (var session in _playerManager.Sessions)
            SendRoleBans(session);
    }

    private void RebuildPunishmentJobs()
    {
        _hardPacifismBannedJobs.Clear();
        _hardPacifismBannedJobs.Add(ChiefMedicalOfficerJob);
        _hardPacifismBannedJobs.Add(ChemistJob);
        if (_prototypeManager.TryIndex(SecurityDepartment, out var security))
            _hardPacifismBannedJobs.UnionWith(security.Roles);
    }

    private async Task CachePunishmentBans(ICommonSession session, CancellationToken cancel)
    {
        var channel = session.Channel;
        var data = channel.UserData;
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var revision = _punishmentBanRevision;
            var dclass = await _db.GetBansAsync(channel.RemoteEndPoint.Address, session.UserId,
                data.HWId, data.ModernHWIds, false, BanType.DClass);
            var pacifism = await _db.GetBansAsync(channel.RemoteEndPoint.Address, session.UserId,
                data.HWId, data.ModernHWIds, false, BanType.Pacifism);
            var hard = await _db.GetBansAsync(channel.RemoteEndPoint.Address, session.UserId,
                data.HWId, data.ModernHWIds, false, BanType.HardPacifism);
            cancel.ThrowIfCancellationRequested();

            // A grant or pardon during these awaits must not be overwritten by the older login snapshot.
            if (revision != _punishmentBanRevision)
                continue;

            _cachedDClassBans[session] = dclass;
            _cachedPacifismBans[session] = pacifism;
            _cachedHardPacifismBans[session] = hard;
            RaisePunishmentBansChanged(session);
            return;
        }
    }

    private void ClearPunishmentBans(ICommonSession session)
    {
        _cachedDClassBans.Remove(session);
        _cachedPacifismBans.Remove(session);
        _cachedHardPacifismBans.Remove(session);
    }

    private void RestartPunishmentBans()
    {
        PrunePunishmentBans(_cachedDClassBans);
        PrunePunishmentBans(_cachedPacifismBans);
        PrunePunishmentBans(_cachedHardPacifismBans);
        foreach (var session in _playerManager.Sessions)
        {
            SendRoleBans(session);
            RaisePunishmentBansChanged(session);
        }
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
        return ban.Unban == null && (ban.ExpirationTime == null || ban.ExpirationTime > DateTimeOffset.UtcNow);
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

    public Task CreateDClassBan(CreateServerBanInfo banInfo) => CreatePunishmentBan(banInfo, BanType.DClass);
    public Task CreatePacifismBan(CreateServerBanInfo banInfo) => CreatePunishmentBan(banInfo, BanType.Pacifism);
    public Task CreateHardPacifismBan(CreateServerBanInfo banInfo) => CreatePunishmentBan(banInfo, BanType.HardPacifism);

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

    private async Task CreatePunishmentBan(CreateServerBanInfo banInfo, BanType banType)
    {
        var cache = GetPunishmentCache(banType);
        var (banDef, _) = await CreateBanDef(banInfo, banType, null);
        banDef = await _db.AddBanAsync(banDef);
        _punishmentBanRevision++;
        OnBanCreated?.Invoke(banDef);

        var message = Loc.GetString("punishment-ban-admin-alert",
            ("admin", banInfo.BanningAdmin?.ToString() ?? Loc.GetString("system-user")),
            ("type", Loc.GetString(PunishmentTypeKey(banType))),
            ("target", string.Join(", ", banInfo.Users.Select(user => user.UserName))),
            ("reason", banDef.Reason), ("expires", PunishmentExpiration(banDef)));
        _sawmill.Info(message);
        _chat.SendAdminAlert(message);

        foreach (var session in _playerManager.Sessions)
        {
            if (!BanMatchesPlayer(session, banDef))
                continue;

            if (!cache.TryGetValue(session, out var bans))
                cache[session] = bans = [];
            bans.Add(banDef);
            SendRoleBans(session);
            NotifyPunishmentBan(session, banDef);
            RaisePunishmentBansChanged(session);
        }
    }

    public Task OnBanPardonedAsync(BanDef ban)
    {
        if (ban.Type is not (BanType.DClass or BanType.Pacifism or BanType.HardPacifism))
            return Task.CompletedTask;

        _punishmentBanRevision++;
        var cache = GetPunishmentCache(ban.Type);
        foreach (var session in _playerManager.Sessions)
        {
            if (!cache.TryGetValue(session, out var bans) || bans.RemoveAll(cached => cached.Id == ban.Id) == 0)
                continue;

            SendRoleBans(session);
            _chat.DispatchServerMessage(session, Loc.GetString("punishment-ban-pardoned", ("type", Loc.GetString(PunishmentTypeKey(ban.Type)))));
            RaisePunishmentBansChanged(session);
        }

        return Task.CompletedTask;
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
