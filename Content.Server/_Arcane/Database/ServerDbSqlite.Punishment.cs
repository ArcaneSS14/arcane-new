using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Content.Server.IP;
using Content.Shared.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed partial class ServerDbSqlite
{
    public override async Task<List<BanDef>> GetPunishmentBansAsync(IPAddress? address, NetUserId? userId,
        ImmutableArray<byte>? hwId, ImmutableArray<ImmutableArray<byte>>? modernHWIds, bool includeUnbanned = false)
    {
        await using var db = await GetDbImpl();
        IQueryable<int>? selectors = null;
        void Add(IQueryable<int> query) => selectors = selectors == null ? query : selectors.Union(query);
        if (userId is { } user)
            Add(db.SqliteDbContext.BanPlayer.Where(p => p.UserId == user.UserId).Select(p => p.BanId));
        if (address != null)
        {
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            var value = address.ToString();
            ((SqliteConnection) db.SqliteDbContext.Database.GetDbConnection()).CreateFunction<string, string, bool>(
                "arcane_punishment_ip_contains", PunishmentAddressContains, isDeterministic: true);
            Add(db.SqliteDbContext.BanAddress.FromSqlInterpolated(
                $"SELECT * FROM ban_address WHERE arcane_punishment_ip_contains(address, {value})")
                .Select(p => p.BanId));
        }
        void AddHwid(ImmutableArray<byte> bytes, HwidType type)
        {
            if (bytes.IsDefaultOrEmpty)
                return;
            var value = bytes.ToArray();
            Add(db.SqliteDbContext.BanHwid
                .Where(h => h.HWId.Type == type && h.HWId.Hwid.SequenceEqual(value)).Select(h => h.BanId));
        }
        if (hwId is { } legacy)
            AddHwid(legacy, HwidType.Legacy);
        if (modernHWIds is { IsDefaultOrEmpty: false } modernIds)
        {
            foreach (var modern in modernIds)
                AddHwid(modern, HwidType.Modern);
        }
        if (selectors == null)
            throw new ArgumentException("At least one account, address or hardware ID is required.");
        var query = db.SqliteDbContext.Ban.Where(b => selectors.Contains(b.Id) &&
            (b.Type == BanType.DClass || b.Type == BanType.Pacifism || b.Type == BanType.HardPacifism));
        if (!includeUnbanned)
        {
            var now = DateTime.UtcNow;
            query = query.Where(b => b.Unban == null && (b.ExpirationTime == null || b.ExpirationTime > now));
        }
        var records = await query.ApplyIncludes(GetBanDefIncludes(BanType.Pacifism))
            .AsNoTracking().AsSingleQuery().ToListAsync();
        var result = new List<BanDef>(records.Count);
        foreach (var record in records)
        {
            if (ConvertBan(record) is { } ban)
                result.Add(ban);
        }
        return result;
    }

    private static bool PunishmentAddressContains(string range, string value)
    {
        var separator = range.LastIndexOf('/');
        if (separator <= 0 || !IPAddress.TryParse(range[..separator], out var network) ||
            !int.TryParse(range[(separator + 1)..], out var mask) || !IPAddress.TryParse(value, out var address))
            return false;
        if (network.IsIPv4MappedToIPv6)
        {
            network = network.MapToIPv4();
            mask -= 96;
        }
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        return mask >= 0 && mask <= network.GetAddressBytes().Length * 8 && address.IsInSubnet((network, mask));
    }
}
