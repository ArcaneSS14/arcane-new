using System.Collections.Immutable;
using System.Net;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>
    /// Loads all active punishment types together, using the usual identity matching rules.
    /// </summary>
    Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds);
}

public abstract partial class ServerDbBase
{
    public abstract Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds);
}

public sealed partial class ServerDbManager
{
    public Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPunishmentBansAsync(address, userId, hwId, modernHWIds));
    }
}
