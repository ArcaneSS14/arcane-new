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
using System.Collections.Immutable; // Arcane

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
        return new BanPanelEuiState(PlayerName, hasBan) { ActivePunishments = hasBan ? _activePunishments : [] }; // Arcane-Edit: Basic state > State with active restrictions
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
                BanPlayer(r.Ban);
                break;
            case BanPanelEuiStateMsg.GetPlayerInfoRequest r:
                ChangePlayer(r.PlayerUsername);
                break;
        }
    }

    private async void BanPlayer(Ban ban)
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
        if (!Enum.IsDefined(ban.Type) || string.IsNullOrWhiteSpace(ban.Reason))
            return;
        // Arcane-End

        var hasRoles = ban.BannedJobs?.Length > 0 || ban.BannedAntags?.Length > 0; // Arcane-Edit: isRoleBan > hasRoles
        // Arcane-Start
        if (ban.Type == BanType.Role && !hasRoles)
            return;

        if (hasRoles && ban.Type is BanType.DClass or BanType.Pacifism or BanType.HardPacifism)
            return;

        var isRoleBan = ban.Type == BanType.Role || hasRoles;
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
            if (!IPAddress.TryParse(ban.IpAddress, out var ipAddress) || !uint.TryParse(ban.IpAddressHid, out var hidInt) || hidInt > Ipv6_CIDR || hidInt > Ipv4_CIDR && ipAddress.AddressFamily == AddressFamily.InterNetwork)
            {
                _chat.DispatchServerMessage(Player, Loc.GetString("ban-panel-invalid-ip"));
                return;
            }

            if (hidInt == 0)
                hidInt = (uint) (ipAddress.AddressFamily == AddressFamily.InterNetworkV6 ? Ipv6_CIDR : Ipv4_CIDR);

            addressRange = (ipAddress, (int) hidInt);
        }

        var targetUid = ban.Target is not null ? PlayerId : null;
        addressRange = ban.UseLastIp && LastAddress is not null ? (LastAddress, LastAddress.AddressFamily == AddressFamily.InterNetworkV6 ? Ipv6_CIDR : Ipv4_CIDR) : addressRange;
        var targetHWid = ban.UseLastHwid ? LastHwid : ban.Hwid;
        var targetModernHwids = ban.UseLastHwid ? _lastModernHwids : []; // Arcane
        if (ban.Target != null && (PlayerId == null || ban.Target != PlayerName) || Guid.TryParse(ban.Target, out var parsed) && parsed != PlayerId) // Arcane-Edit: Mismatched target > Unresolved or mismatched target
        {
            var located = await _playerLocator.LookupIdByNameOrIdAsync(ban.Target);
            if (located == null)
            {
                _chat.DispatchServerMessage(Player, Loc.GetString("cmd-ban-player"));
                return;
            }
            targetUid = located.UserId;
            var targetAddress = located.LastAddress;
            if (ban.UseLastIp && targetAddress != null)
            {
                if (targetAddress.IsIPv4MappedToIPv6)
                    targetAddress = targetAddress.MapToIPv4();

                // Ban /64 for IPv6, /32 for IPv4.
                var hid = targetAddress.AddressFamily == AddressFamily.InterNetworkV6 ? Ipv6_CIDR : Ipv4_CIDR;
                addressRange = (targetAddress, hid);
            }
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
        if (IsShutDown || !_admins.HasAdminFlag(Player, AdminFlags.Ban))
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

        Close();
    }

    public async void ChangePlayer(string playerNameOrId)
    {
        // Arcane-Edit-Start
        ChangePlayer(null, playerNameOrId, null, null);
        var request = _playerLookupRevision;
        try
        {
            var located = await _playerLocator.LookupIdByNameOrIdAsync(playerNameOrId);
            if (IsShutDown || request != _playerLookupRevision)
                return;
            ChangePlayer(located?.UserId, located?.Username ?? string.Empty, located?.LastAddress, located?.LastHWId,
                located?.LastModernHWIds ?? [], located?.LastLegacyHWId);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Error while looking up the ban panel player:\n{e}");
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
        _banManager.PunishmentBansChanged += RefreshPunishments; // Arcane
    }

    public override void Closed()
    {
        base.Closed();
        _admins.OnPermsChanged -= OnPermsChanged;
        // Arcane-Start
        _banManager.PunishmentBansChanged -= RefreshPunishments;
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
