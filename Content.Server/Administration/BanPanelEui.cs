using System.Net;
using System.Net.Sockets;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Shared.Network;
// Arcane-Start
using System.Collections.Immutable;
using System.Threading.Tasks;
// Arcane-End

namespace Content.Server.Administration;

public sealed partial class BanPanelEui : BaseEui
{
    [Dependency] private IBanManager _banManager = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPlayerLocator _playerLocator = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminManager _admins = default!;

    private readonly ISawmill _sawmill;

    private NetUserId? PlayerId { get; set; }
    private string PlayerName { get; set; } = string.Empty;
    private IPAddress? LastAddress { get; set; }
    private ImmutableTypedHwid? LastHwid { get; set; }
    private const int Ipv4_CIDR = CreateBanInfo.DefaultMaskIpv4;
    private const int Ipv6_CIDR = CreateBanInfo.DefaultMaskIpv6;

    public BanPanelEui()
    {
        IoCManager.InjectDependencies(this);

        _sawmill = _log.GetSawmill("admin.bans_eui");
    }

    public override EuiStateBase GetNewState()
    {
        var hasBan = _admins.HasAdminFlag(Player, AdminFlags.Ban);
        // Arcane-Edit-Start
        return new BanPanelEuiState(PlayerName, hasBan)
        {
            ActivePunishments = hasBan && _punishmentListStatus == PunishmentListStatus.Ready ? _activePunishments : [],
            SubmittingBan = hasBan && _submittingBan,
            RestrictionsStatus = hasBan ? _punishmentListStatus : PunishmentListStatus.None,
        };
        // Arcane-Edit-End
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        switch (msg)
        {
            // Arcane-Start
            case BanPanelEuiStateMsg.PardonPunishmentRequest r:
                PardonPunishment(r.PunishmentId);
                break;
            // Arcane-End
            case BanPanelEuiStateMsg.CreateBanRequest r:
                SubmitBan(r.Ban); // Arcane-Edit: Untracked submission > Per-view submission
                break;
            case BanPanelEuiStateMsg.GetPlayerInfoRequest r:
                ChangePlayer(r.PlayerUsername);
                break;
        }
    }

    private async Task BanPlayer(Ban ban) // Arcane-Edit: async void > Task observed by the submitting view
    {
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban))
        {
            _sawmill.Warning($"{Player.Name} ({Player.UserId}) tried to create a ban with no ban flag");

            return;
        }

        if (ban.Target == null && string.IsNullOrWhiteSpace(ban.IpAddress) && ban.Hwid == null)
        {
            _chat.DispatchServerMessage(Player, Loc.GetString("ban-panel-no-data"));

            return;
        }

        // Arcane-Start
        if (!Enum.IsDefined(ban.Type) || !Enum.IsDefined(ban.Severity) || string.IsNullOrWhiteSpace(ban.Reason))
        {
            _chat.DispatchServerMessage(Player, Loc.GetString("ban-panel-invalid-selection"));
            return;
        }

        if (!Ban.IsDurationInRange(ban.BanDurationMinutes, DateTimeOffset.Now))
        {
            _chat.DispatchServerMessage(Player, Loc.GetString("ban-panel-invalid-duration"));
            return;
        }
        // Arcane-End

        var hasRoles = ban.BannedJobs?.Length > 0 || ban.BannedAntags?.Length > 0; // Arcane-Edit: isRoleBan > hasRoles
        // Arcane-Start
        if (ban.Type == BanType.Role && !hasRoles ||
            hasRoles && ban.Type is BanType.DClass or BanType.Pacifism or BanType.HardPacifism)
        {
            _chat.DispatchServerMessage(Player, Loc.GetString("ban-panel-invalid-selection"));
            return;
        }

        var isRoleBan = ban.Type == BanType.Role || hasRoles;
        var selection = _punishmentPlayerRevision;
        // Arcane-End

        CreateBanInfo banInfo = isRoleBan ? new CreateRoleBanInfo(ban.Reason) : new CreateServerBanInfo(ban.Reason);
        banInfo.WithWebhookReason(ban.WebhookReason); // Trauma

        banInfo.WithBanningAdmin(Player.UserId);
        banInfo.WithSeverity(ban.Severity);
        if (ban.BanDurationMinutes > 0)
            banInfo.WithMinutes(ban.BanDurationMinutes);

        (IPAddress, int)? addressRange = null;
        if (ban.IpAddress is not null)
        {
            // Arcane-Edit-Start
            if (!IPAddress.TryParse(ban.IpAddress, out var ipAddress) || !uint.TryParse(ban.IpAddressHid, out var hidInt) ||
                !Ban.TryNormalizeMappedAddress(ref ipAddress, ref hidInt) || hidInt > 128 ||
                hidInt > Ipv4_CIDR && ipAddress.AddressFamily == AddressFamily.InterNetwork)
            // Arcane-Edit-End
            {
                _chat.DispatchServerMessage(Player, Loc.GetString("ban-panel-invalid-ip"));
                return;
            }

            if (hidInt == 0)
                hidInt = (uint) (ipAddress.AddressFamily == AddressFamily.InterNetworkV6 ? Ipv6_CIDR : Ipv4_CIDR);

            addressRange = (ipAddress, (int) hidInt);
        }

        var targetUid = ban.Target is not null ? PlayerId : null;
        addressRange = ban.UseLastIp ? LastBanAddress(LastAddress) : addressRange; // Arcane-Edit: Raw last address > Canonical range of the selected target
        var targetHWid = ban.UseLastHwid ? LastHwid : ban.Hwid;
        var targetModernHwids = ban.UseLastHwid ? _lastModernHwids : []; // Arcane
        if (ban.Target != null && (PlayerId == null || ban.Target != PlayerName) || Guid.TryParse(ban.Target, out var parsed) && parsed != PlayerId) // Arcane-Edit: Mismatched target > Unresolved or mismatched target
        {
            var located = await _playerLocator.LookupIdByNameOrIdAsync(ban.Target);
            // Arcane-Start
            if (_viewClosed || !_admins.HasAdminFlag(Player, AdminFlags.Ban) ||
                (selection != _punishmentPlayerRevision && located?.UserId != PlayerId))
                return;
            // Arcane-End
            if (located == null)
            {
                _chat.DispatchServerMessage(Player, Loc.GetString("cmd-ban-player"));
                return;
            }
            targetUid = located.UserId;
            // Arcane-Edit-Start
            if (ban.UseLastIp)
                addressRange = LastBanAddress(located.LastAddress);
            // Arcane-Edit-End
            targetHWid = ban.UseLastHwid ? located.LastHWId : ban.Hwid;
            targetModernHwids = ban.UseLastHwid ? located.LastModernHWIds : []; // Arcane
        }

        if (addressRange != null)
            banInfo.AddAddressRange(addressRange.Value);

        if (targetUid != null)
            banInfo.AddUser(targetUid.Value, ban.Target!);

        banInfo.AddHWId(targetHWid);
        // Arcane-Start
        if (targetModernHwids.IsDefault)
            targetModernHwids = [];
        foreach (var hwid in targetModernHwids)
        {
            if (targetHWid is { Type: HwidType.Modern } primary && primary.Hwid.AsSpan().SequenceEqual(hwid.AsSpan()))
                continue;
            banInfo.AddHWId(new ImmutableTypedHwid(hwid, HwidType.Modern));
        }
        // Arcane-End

        // Arcane-Start
        if (_viewClosed || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
            return;
        // Arcane-End

        if (isRoleBan)
        {
            var roleBanInfo = (CreateRoleBanInfo)banInfo;
            foreach (var row in ban.BannedJobs ?? [])
            {
                roleBanInfo.AddJob(row);
            }

            foreach (var row in ban.BannedAntags ?? [])
            {
                roleBanInfo.AddAntag(row);
            }

            _banManager.CreateRoleBan(roleBanInfo);
        }
        else
        {
            if (ban.Type == BanType.Server && ban.Erase && targetUid is not null) // Arcane-Edit: ban.Erase > Server ban && ban.Erase
            {
                try
                {
                    if (_entities.TrySystem(out AdminSystem? adminSystem))
                        adminSystem.Erase(targetUid.Value);
                }
                catch (Exception e)
                {
                    _sawmill.Error($"Error while erasing banned player:\n{e}");
                }
            }

            // Arcane-Edit-Start
            var punishmentInfo = (CreateServerBanInfo)banInfo;
            switch (ban.Type)
            {
                case BanType.DClass:
                    await _banManager.CreateDClassBan(punishmentInfo);
                    break;
                case BanType.Pacifism:
                    await _banManager.CreatePacifismBan(punishmentInfo);
                    break;
                case BanType.HardPacifism:
                    await _banManager.CreateHardPacifismBan(punishmentInfo);
                    break;
                case BanType.Server:
                    _banManager.CreateServerBan(punishmentInfo);
                    break;
            }
            // Arcane-Edit-End
        }

        if (!_viewClosed && (selection == _punishmentPlayerRevision || targetUid != null && targetUid == PlayerId)) // Arcane
            Close(); // Arcane-Edit: Always close > Close only the submitted view
    }

    public async void ChangePlayer(string playerNameOrId)
    {
        // Arcane-Edit-Start
        ChangePlayer(null, playerNameOrId, null, null);
        var request = _playerLookupRevision;
        try
        {
            var located = await _playerLocator.LookupIdByNameOrIdAsync(playerNameOrId);
            if (_viewClosed || request != _playerLookupRevision)
                return;
            ChangePlayer(located?.UserId, located?.Username ?? string.Empty, located?.LastAddress, located?.LastHWId,
                located?.LastModernHWIds ?? [], located?.LastLegacyHWId);
        }
        catch (Exception e)
        {
            if (_viewClosed || request != _playerLookupRevision || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
                return;
            _sawmill.Error($"Error while looking up the ban panel player:\n{e}");
            _punishmentListStatus = PunishmentListStatus.Failed;
            StateDirty();
        }
        // Arcane-Edit-End
    }

    public void ChangePlayer(NetUserId? playerId, string playerName, IPAddress? lastAddress, ImmutableTypedHwid? lastHwid, ImmutableArray<ImmutableArray<byte>> lastModernHwids = default, ImmutableArray<byte>? lastLegacyHwid = null) // Arcane-Edit: Four arguments > Optional modern and legacy HWIDs
    {
        PlayerId = playerId;
        PlayerName = playerName;
        LastAddress = lastAddress;
        LastHwid = lastHwid;
        // Arcane-Start
        _lastModernHwids = lastModernHwids.IsDefault ? [] : lastModernHwids;
        _lastLegacyHwid = lastLegacyHwid ?? (lastHwid is { Type: HwidType.Legacy } legacy ? legacy.Hwid : null);
        _playerLookupRevision++;
        _activePunishments = [];
        _punishmentListStatus = string.IsNullOrWhiteSpace(playerName) && playerId == null
            ? PunishmentListStatus.None : PunishmentListStatus.Loading;
        _punishmentPlayerRevision++;
        CancelPunishmentRefresh();
        RefreshPunishments();
        // Arcane-End
        StateDirty();
    }

    public override async void Opened()
    {
        base.Opened();
        _admins.OnPermsChanged += OnPermsChanged;
        _banManager.PunishmentBansChanged += OnPunishmentChanged; // Arcane
    }

    public override void Closed()
    {
        base.Closed();
        _admins.OnPermsChanged -= OnPermsChanged;
        // Arcane-Start
        _viewClosed = true;
        _banManager.PunishmentBansChanged -= OnPunishmentChanged;
        CancelPunishmentRefresh();
        // Arcane-End
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player != Player)
        {
            return;
        }

        RefreshPunishments(); // Arcane
        StateDirty();
    }
}
