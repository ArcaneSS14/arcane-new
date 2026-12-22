using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    public async Task<Guid> GetOrCreateLinkingCodeAsync(
        NetUserId userId,
        string? createPlayerName = null,
        IPAddress? createPlayerAddress = null,
        ImmutableTypedHwid? createPlayerHwid = null,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var context = db.DbContext;
        var playerId = userId.UserId;

        var existingCode = await context.RMCLinkingCodes
            .AsNoTracking()
            .Where(l => l.PlayerId == playerId)
            .Select(l => (Guid?) l.Code)
            .FirstOrDefaultAsync(cancel);

        if (existingCode != null)
            return existingCode.Value;

        if (createPlayerName != null &&
            createPlayerAddress != null &&
            !await context.Player.AsNoTracking().AnyAsync(p => p.UserId == playerId, cancel))
        {
            var now = DateTime.UtcNow;
            context.Player.Add(new Player
            {
                UserId = playerId,
                FirstSeenTime = now,
                LastSeenTime = now,
                LastSeenUserName = createPlayerName,
                LastSeenAddress = createPlayerAddress,
                LastSeenHWId = createPlayerHwid,
            });

            try
            {
                await context.SaveChangesAsync(cancel);
            }
            catch (DbUpdateException)
            {
                context.ChangeTracker.Clear();
                if (!await context.Player.AsNoTracking().AnyAsync(p => p.UserId == playerId, cancel))
                    throw;
            }
        }

        var newCode = Guid.NewGuid();
        context.RMCLinkingCodes.Add(new RMCLinkingCodes
        {
            PlayerId = playerId,
            Code = newCode,
            CreationTime = DateTime.UtcNow,
        });

        try
        {
            await context.SaveChangesAsync(cancel);
            return newCode;
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            var winningCode = await context.RMCLinkingCodes
                .AsNoTracking()
                .Where(l => l.PlayerId == playerId)
                .Select(l => (Guid?) l.Code)
                .FirstOrDefaultAsync(cancel);

            if (winningCode != null)
                return winningCode.Value;

            throw;
        }
    }
}
