using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>
    /// Returns the player's current Discord linking code from the database, atomically creating one (and a missing Player row when connection metadata is supplied) if absent.
    /// </summary>
    Task<Guid> GetOrCreateLinkingCodeAsync(
        NetUserId userId,
        string? createPlayerName = null,
        IPAddress? createPlayerAddress = null,
        ImmutableTypedHwid? createPlayerHwid = null,
        CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<Guid> GetOrCreateLinkingCodeAsync(
        NetUserId userId,
        string? createPlayerName = null,
        IPAddress? createPlayerAddress = null,
        ImmutableTypedHwid? createPlayerHwid = null,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetOrCreateLinkingCodeAsync(
            userId,
            createPlayerName,
            createPlayerAddress,
            createPlayerHwid,
            cancel));
    }
}
