using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed partial class ServerDbSqlite
{
    public override async Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds)
    {
        await using var db = await GetDbImpl();
        return (await GetBanQueryAsync(db, address, userId, hwId, modernHWIds,
            includeUnbanned: false, BanType.Pacifism, punishmentOnly: true)).ToList();
    }
}
