using System.Collections.Immutable;
using System.Net;
using System.Threading.Tasks;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed partial class ServerDbPostgres
{
    public override async Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds)
    {
        if (address == null && userId == null && hwId == null)
            throw new ArgumentException("Address, userId, and hwId cannot all be null");

        await using var db = await GetDbImpl();
        var newPlayer = !await db.PgDbContext.Player.AnyAsync(p => p.UserId == userId);
        var query = MakeBanLookupQuery(address, userId, hwId, modernHWIds, db,
            includeUnbanned: false, exemptFlags: null, newPlayer, BanType.Pacifism, punishmentOnly: true);
        var records = await query.ToArrayAsync();
        var result = new List<BanDef>(records.Length);
        foreach (var record in records)
        {
            if (ConvertBan(record) is { } ban)
                result.Add(ban);
        }
        return result;
    }
}
