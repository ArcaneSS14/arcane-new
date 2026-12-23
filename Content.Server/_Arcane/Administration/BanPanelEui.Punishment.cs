using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Administration.BanList;
using Content.Shared.Database;

namespace Content.Server.Administration;

public sealed partial class BanPanelEui
{
    [Dependency] private IServerDbManager _punishmentDb = default!;

    private ImmutableArray<ImmutableArray<byte>> _lastModernHwids = [];
    private List<SharedBan> _activePunishments = [];
    private uint _punishmentPlayerRevision;
    private uint _punishmentRefreshRevision;
    private uint _playerLookupRevision;

    private async void RefreshPunishments()
    {
        await RefreshPunishmentsAsync();
    }

    private async Task RefreshPunishmentsAsync()
    {
        var revision = _punishmentPlayerRevision;
        var refresh = ++_punishmentRefreshRevision;
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban) || PlayerId == null)
        {
            _activePunishments = [];
            return;
        }

        var bans = await _punishmentDb.GetPunishmentBansAsync(LastAddress, PlayerId,
            LastHwid is { Type: HwidType.Legacy } hwid ? hwid.Hwid : null, _lastModernHwids);
        var rows = new List<SharedBan>(bans.Count);
        foreach (var ban in bans)
        {
            var admin = ban.BanningAdmin is { } id
                ? (await _punishmentDb.GetPlayerRecordByUserId(id))?.LastSeenUserName
                : null;
            rows.Add(new SharedBan(ban.Id, ban.Type, [], [], [], ban.BanTime.UtcDateTime,
                ban.ExpirationTime?.UtcDateTime, ban.Reason, admin, null, null));
        }

        if (IsShutDown || revision != _punishmentPlayerRevision || refresh != _punishmentRefreshRevision ||
            !_admins.HasAdminFlag(Player, AdminFlags.Ban))
            return;

        _activePunishments = rows;
        StateDirty();
    }

    private async void PardonPunishment(int banId)
    {
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban) || !_activePunishments.Any(ban => ban.Id == banId))
            return;

        var revision = _punishmentPlayerRevision;
        var ban = await _punishmentDb.GetBanAsync(banId);
        if (IsShutDown || revision != _punishmentPlayerRevision || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
            return;

        if (ban == null || ban.Unban != null || ban.Type is not (BanType.DClass or BanType.Pacifism or BanType.HardPacifism))
        {
            await RefreshPunishmentsAsync();
            return;
        }

        await _punishmentDb.AddUnbanAsync(new UnbanDef(banId, Player.UserId, DateTimeOffset.UtcNow));
        await _banManager.OnPunishmentBanPardonedAsync(banId);
        await RefreshPunishmentsAsync();
    }
}
