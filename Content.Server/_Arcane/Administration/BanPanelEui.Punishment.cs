using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Administration.BanList;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Ban = Content.Shared.Administration.Ban;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.Administration;

public sealed partial class BanPanelEui
{
    [Dependency] private IServerDbManager _punishmentDb = default!;
    [Dependency] private ITimerManager _punishmentTimers = default!;

    private ImmutableArray<ImmutableArray<byte>> _lastModernHwids = [];
    private ImmutableArray<byte>? _lastLegacyHwid;
    private List<SharedBan> _activePunishments = [];
    private uint _punishmentPlayerRevision;
    private uint _punishmentRefreshRevision;
    private uint _playerLookupRevision;
    private CancellationTokenSource? _punishmentExpirationCancel;
    private bool _submittingBan;
    // On disconnect EuiManager calls Closed() directly, without setting BaseEui.IsShutDown.
    private bool _viewClosed;
    private PunishmentListStatus _punishmentListStatus;

    // Retry a failed read, not a write. A healthy view only wakes at its next deadline or on a change.
    private static readonly int[] RefreshRetryDelays = [1000, 5000, 30000];

    private async void SubmitBan(Ban ban)
    {
        if (_viewClosed || _submittingBan)
            return;

        _submittingBan = true;
        StateDirty();
        try
        {
            await BanPlayer(ban);
        }
        catch (Exception e) when (ban.Type is BanType.DClass or BanType.Pacifism or BanType.HardPacifism)
        {
            _sawmill.Error($"Error while creating a punishment from the ban panel:\n{e}");
            if (!_viewClosed && _admins.HasAdminFlag(Player, AdminFlags.Ban))
            {
                _chat.DispatchServerMessage(Player, Loc.GetString("punishment-command-failed"));
                RefreshPunishments();
            }
        }
        finally
        {
            _submittingBan = false;
            if (!_viewClosed)
                StateDirty();
        }
    }

    private static (IPAddress, int)? LastBanAddress(IPAddress? address)
    {
        if (address == null)
            return null;
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        return (address, address.AddressFamily == AddressFamily.InterNetworkV6 ? Ipv6_CIDR : Ipv4_CIDR);
    }

    private bool MatchesSelectedPlayer(BanDef ban)
    {
        return PlayerId != null && BanMatcher.BanMatches(ban, new BanMatcher.PlayerInfo
        {
            UserId = PlayerId,
            Address = LastAddress,
            HWId = _lastLegacyHwid,
            ModernHWIds = _lastModernHwids,
        });
    }

    private void OnPunishmentChanged(BanDef? ban)
    {
        if (_viewClosed || PlayerId == null || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
            return;
        if (ban == null ? _activePunishments.Any(row => row.ExpirationTime != null)
                : _activePunishments.Any(row => row.Id == ban.Id) || MatchesSelectedPlayer(ban))
            RefreshPunishments();
    }

    private void CancelPunishmentRefresh()
    {
        _punishmentExpirationCancel?.Cancel();
        _punishmentExpirationCancel?.Dispose();
        _punishmentExpirationCancel = null;
    }

    private void SchedulePunishmentExpiration()
    {
        DateTime? next = null;
        foreach (var ban in _activePunishments)
        {
            if (ban.ExpirationTime is { } time && (next == null || time < next))
                next = time;
        }
        if (next == null)
            return;

        // Offline targets have no online cache deadline. Keep one cancellable deadline per open view.
        var delay = (int) Math.Clamp(Math.Ceiling((next.Value - DateTime.UtcNow).TotalMilliseconds), 1, int.MaxValue);
        SchedulePunishmentRefresh(delay, 0);
    }

    private void SchedulePunishmentRefresh(int delay, int attempt)
    {
        var revision = _punishmentPlayerRevision;
        var refresh = _punishmentRefreshRevision;
        _punishmentExpirationCancel = new CancellationTokenSource();
        _punishmentTimers.AddTimer(new Timer(delay, false, () =>
        {
            if (!_viewClosed && revision == _punishmentPlayerRevision && refresh == _punishmentRefreshRevision)
                RefreshPunishments(attempt);
        }), _punishmentExpirationCancel.Token);
    }

    private async void RefreshPunishments(int attempt = 0)
    {
        if (_viewClosed)
            return;
        CancelPunishmentRefresh();
        var revision = _punishmentPlayerRevision;
        var refresh = ++_punishmentRefreshRevision;
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban))
        {
            _activePunishments = [];
            _punishmentListStatus = PunishmentListStatus.None;
            return;
        }
        if (PlayerId == null)
            return;

        if (_punishmentListStatus != PunishmentListStatus.Loading)
        {
            _punishmentListStatus = PunishmentListStatus.Loading;
            StateDirty();
        }

        bool IsCurrent() => !_viewClosed && revision == _punishmentPlayerRevision &&
            refresh == _punishmentRefreshRevision && _admins.HasAdminFlag(Player, AdminFlags.Ban);

        try
        {
            var bans = await _punishmentDb.GetPunishmentBansAsync(LastAddress, PlayerId, _lastLegacyHwid, _lastModernHwids);
            if (!IsCurrent())
                return;
            var rows = new List<SharedBan>(bans.Count);
            var names = new Dictionary<NetUserId, string?>();
            foreach (var ban in bans)
            {
                string? admin = null;
                if (ban.BanningAdmin is { } id && !names.TryGetValue(id, out admin))
                {
                    admin = (await _punishmentDb.GetPlayerRecordByUserId(id))?.LastSeenUserName;
                    if (!IsCurrent())
                        return;
                    names.Add(id, admin);
                }
                rows.Add(new SharedBan(ban.Id, ban.Type, [], [], [], ban.BanTime.UtcDateTime,
                    ban.ExpirationTime?.UtcDateTime, ban.Reason, admin, null, null));
            }
            _activePunishments = rows;
            _punishmentListStatus = PunishmentListStatus.Ready;
        }
        catch (Exception e)
        {
            if (!IsCurrent())
                return;
            _sawmill.Error($"Error while refreshing punishment bans:\n{e}");
            if (attempt < RefreshRetryDelays.Length)
            {
                _activePunishments.RemoveAll(ban => ban.ExpirationTime <= DateTime.UtcNow);
                SchedulePunishmentRefresh(RefreshRetryDelays[attempt], attempt + 1);
                return;
            }
            // A stale list is not evidence that there are no restrictions. Allow an explicit reopen or change.
            _activePunishments = [];
            _punishmentListStatus = PunishmentListStatus.Failed;
            StateDirty();
            return;
        }

        // A row may have expired while its moderator name was loading.
        var now = DateTime.UtcNow;
        _activePunishments.RemoveAll(ban => ban.ExpirationTime <= now);
        StateDirty();
        SchedulePunishmentExpiration();
    }

    private async void PardonPunishment(int banId)
    {
        var revision = _punishmentPlayerRevision;
        try
        {
            if (_viewClosed || !_admins.HasAdminFlag(Player, AdminFlags.Ban) || !_activePunishments.Any(ban => ban.Id == banId))
                return;

            var ban = await _punishmentDb.GetBanAsync(banId);
            if (_viewClosed || revision != _punishmentPlayerRevision || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
                return;

            var now = DateTimeOffset.UtcNow;
            if (ban is { Unban: null, Type: BanType.DClass or BanType.Pacifism or BanType.HardPacifism } &&
                ban.Id == banId && (ban.ExpirationTime == null || ban.ExpirationTime > now) &&
                _activePunishments.Any(row => row.Id == banId &&
                    (row.ExpirationTime == null || row.ExpirationTime > now.UtcDateTime)) && MatchesSelectedPlayer(ban))
            {
                await _punishmentDb.AddUnbanAsync(new UnbanDef(banId, Player.UserId, now));
                if (!_viewClosed && revision == _punishmentPlayerRevision && _activePunishments.RemoveAll(row => row.Id == banId) > 0)
                    StateDirty();
                await _banManager.OnPunishmentBanPardonedAsync(banId, ban);
                return; // The change event refreshes this view as well as other matching views.
            }
            RefreshPunishments();
        }
        catch (Exception e)
        {
            _sawmill.Error($"Error while pardoning punishment ban #{banId}:\n{e}");
            if (!_viewClosed && revision == _punishmentPlayerRevision && _admins.HasAdminFlag(Player, AdminFlags.Ban))
            {
                _chat.DispatchServerMessage(Player, Loc.GetString("punishment-command-failed"));
                RefreshPunishments();
            }
        }
    }
}
