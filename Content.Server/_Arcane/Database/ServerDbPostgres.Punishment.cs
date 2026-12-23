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
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, bool includeUnbanned = false)
    {
        if (hwId is { IsDefaultOrEmpty: true })
            hwId = null;
        if (modernHWIds is { IsDefault: true })
            modernHWIds = null;
        if (address == null && userId == null && hwId == null && (modernHWIds == null || modernHWIds.Value.IsDefaultOrEmpty))
            throw new ArgumentException("Address, userId, and hwId cannot all be null");

        await using var db = await GetDbImpl();
        // Punishments neither consult server exemptions nor depend on the age of the player record.
        var query = MakeBanLookupQuery(address, userId, hwId, modernHWIds, db,
            includeUnbanned, exemptFlags: null, newPlayer: true, BanType.Pacifism, punishmentOnly: true)
            .AsNoTracking().AsSingleQuery();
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
