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
    private ImmutableArray<byte>? _lastLegacyHwid;
    private List<SharedBan> _activePunishments = [];
    private uint _punishmentPlayerRevision;
    private uint _punishmentRefreshRevision;
    private uint _playerLookupRevision;

    private async void RefreshPunishments()
    {
        try
        {
            await RefreshPunishmentsAsync();
        }
        catch (Exception e)
        {
            _sawmill.Error($"Error while refreshing punishment bans:\n{e}");
        }
    }

    private async Task RefreshPunishmentsAsync()
    {
        if (IsShutDown)
            return;
        var revision = _punishmentPlayerRevision;
        var refresh = ++_punishmentRefreshRevision;
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban) || PlayerId == null)
        {
            _activePunishments = [];
            return;
        }

        var bans = await _punishmentDb.GetPunishmentBansAsync(LastAddress, PlayerId, _lastLegacyHwid, _lastModernHwids);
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
        var revision = _punishmentPlayerRevision;
        try
        {
            if (IsShutDown || !_admins.HasAdminFlag(Player, AdminFlags.Ban) || !_activePunishments.Any(ban => ban.Id == banId))
                return;

            var ban = await _punishmentDb.GetBanAsync(banId);
            if (IsShutDown || revision != _punishmentPlayerRevision || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
                return;

            if (ban is { Unban: null, Type: BanType.DClass or BanType.Pacifism or BanType.HardPacifism })
            {
                await _punishmentDb.AddUnbanAsync(new UnbanDef(banId, Player.UserId, DateTimeOffset.UtcNow));
                await _banManager.OnPunishmentBanPardonedAsync(banId, ban);
            }
            if (!IsShutDown && revision == _punishmentPlayerRevision)
                await RefreshPunishmentsAsync();
        }
        catch (Exception e)
        {
            _sawmill.Error($"Error while pardoning punishment ban #{banId}:\n{e}");
            if (!IsShutDown && revision == _punishmentPlayerRevision)
                RefreshPunishments();
        }
    }
}
