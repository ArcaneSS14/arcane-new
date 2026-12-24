using System.Collections.Immutable;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed partial class ServerDbPostgres
{
    public override Task<List<BanDef>> GetActiveRoleAndPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, CancellationToken cancel = default)
    {
        return GetRoleAndPunishmentBansAsync(address, userId, hwId, modernHWIds, true, false, cancel);
    }

    public override Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, bool includeUnbanned = false)
    {
        return GetRoleAndPunishmentBansAsync(address, userId, hwId, modernHWIds, false, includeUnbanned, CancellationToken.None);
    }

    private async Task<List<BanDef>> GetRoleAndPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds,
        bool includeRoles, bool includeUnbanned, CancellationToken cancel)
    {
        if (hwId is { IsDefaultOrEmpty: true })
            hwId = null;
        if (modernHWIds is { IsDefault: true })
            modernHWIds = null;
        if (address == null && userId == null && hwId == null && (modernHWIds == null || modernHWIds.Value.IsDefaultOrEmpty))
            throw new ArgumentException("Address, userId, and hwId cannot all be null");

        await using var db = await GetDbImpl(cancel);
        // Punishments neither consult server exemptions nor depend on the age of the player record.
        var query = MakeBanLookupQuery(address, userId, hwId, modernHWIds, db,
            includeUnbanned, exemptFlags: null, newPlayer: true, includeRoles ? BanType.Role : BanType.Pacifism, includePunishments: true)
            .AsNoTracking().AsSplitQuery();
        var records = await query.ToArrayAsync(cancel);
        var result = new List<BanDef>(records.Length);
        foreach (var record in records)
        {
            if (ConvertBan(record) is { } ban)
                result.Add(ban);
        }
        return result;
    }
}
