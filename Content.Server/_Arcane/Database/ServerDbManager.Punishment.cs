using System.Collections.Immutable;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>
    /// Loads active role and punishment bans in one lookup, including role relations.
    /// </summary>
    Task<List<BanDef>> GetActiveRoleAndPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, CancellationToken cancel = default);

    /// <summary>
    /// Loads all active punishment types together, using the usual identity matching rules.
    /// </summary>
    Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, bool includeUnbanned = false);
}

public abstract partial class ServerDbBase
{
    public abstract Task<List<BanDef>> GetActiveRoleAndPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, CancellationToken cancel = default);

    public abstract Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, bool includeUnbanned = false);
}

public sealed partial class ServerDbManager
{
    public Task<List<BanDef>> GetActiveRoleAndPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetActiveRoleAndPunishmentBansAsync(address, userId, hwId, modernHWIds, cancel));
    }

    public Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, bool includeUnbanned = false)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPunishmentBansAsync(address, userId, hwId, modernHWIds, includeUnbanned));
    }
}
