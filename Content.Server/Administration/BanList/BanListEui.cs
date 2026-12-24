using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Administration.BanList;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Shared.Network;

namespace Content.Server.Administration.BanList;

public sealed partial class BanListEui : BaseEui
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IPlayerLocator _playerLocator = default!;
    [Dependency] private IServerDbManager _db = default!;

    public BanListEui()
    {
        IoCManager.InjectDependencies(this);
    }

    private Guid BanListPlayer { get; set; }
    private string BanListPlayerName { get; set; } = string.Empty;
    private List<SharedBan> Bans { get; } = new();
    private List<SharedBan> RoleBans { get; } = new();
    private List<SharedBan> PunishmentBans { get; } = []; // Arcane

    public override void Opened()
    {
        base.Opened();

        _admins.OnPermsChanged += OnPermsChanged;
    }

    public override void Closed()
    {
        base.Closed();

        _admins.OnPermsChanged -= OnPermsChanged;
    }

    public override EuiStateBase GetNewState()
    {
        // Arcane-Edit-Start: Apply current permissions at the point of disclosure.
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban))
            return new BanListEuiState(BanListPlayerName, [], [], []);
        if (_admins.HasAdminFlag(Player, AdminFlags.Pii))
            return new BanListEuiState(BanListPlayerName, Bans, RoleBans, PunishmentBans);
        return new BanListEuiState(BanListPlayerName, HideSelectors(Bans), HideSelectors(RoleBans), HideSelectors(PunishmentBans));
        // Arcane-Edit-End
    }

    // Arcane-Start
    private static List<SharedBan> HideSelectors(List<SharedBan> bans)
    {
        return bans.Select(ban => ban with { Addresses = [("*Hidden*", 0)], HWIds = ["*Hidden*"] }).ToList();
    }
    // Arcane-End

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        // Arcane-Start
        if (args.Player != Player)
            return;
        // Arcane-End
        if (!_admins.HasAdminFlag(Player, AdminFlags.Ban)) // Arcane-Edit: Match player and permission > Check permission after player filter
        {
            Close();
        }
        // Arcane-Start
        else
            StateDirty();
        // Arcane-End
    }

    private async Task LoadBans(NetUserId userId)
    {
        await LoadBansCore(userId, BanType.Server, Bans);
        await LoadBansCore(userId, BanType.Role, RoleBans);
        // Arcane-Start
        await AppendBans(await _db.GetPunishmentBansAsync(null, userId, null, null, includeUnbanned: true), PunishmentBans);
        PunishmentBans.Sort((a, b) => a.BanTime.CompareTo(b.BanTime));
        // Arcane-End
    }

    private async Task LoadBansCore(NetUserId userId, BanType banType, List<SharedBan> list)
    {
        // Arcane-Edit-Start
        await AppendBans(await _db.GetBansAsync(null, userId, null, null, type: banType), list);
    }

    private async Task AppendBans(IEnumerable<BanDef> bans, List<SharedBan> list)
    {
        foreach (var ban in bans)
        // Arcane-Edit-End
        {
            SharedUnban? unban = null;
            if (ban.Unban is { } unbanDef)
            {
                var unbanningAdmin = unbanDef.UnbanningAdmin == null
                    ? null
                    : (await _playerLocator.LookupIdAsync(unbanDef.UnbanningAdmin.Value))?.Username;
                unban = new SharedUnban(unbanningAdmin, ban.Unban.UnbanTime.UtcDateTime);
            }

            // Arcane-Edit-Start: Retain server-side data; redact every outgoing state with current permissions.
            ImmutableArray<(string, int cidrMask)> ips = [..ban.Addresses.Select(a => (a.address.ToString(), a.cidrMask))];
            ImmutableArray<string> hwids = [..ban.HWIds.Select(h => h.ToString())];
            // Arcane-Edit-End

            list.Add(new SharedBan(
                ban.Id,
                ban.Type,
                ban.UserIds,
                ips,
                hwids,
                ban.BanTime.UtcDateTime,
                ban.ExpirationTime?.UtcDateTime,
                ban.Reason,
                ban.BanningAdmin == null
                    ? null
                    : (await _playerLocator.LookupIdAsync(ban.BanningAdmin.Value))?.Username,
                unban,
                ban.Roles
            ));
        }
    }

    private async Task LoadFromDb()
    {
        Bans.Clear();
        RoleBans.Clear();
        PunishmentBans.Clear(); // Arcane

        var userId = new NetUserId(BanListPlayer);
        BanListPlayerName = (await _playerLocator.LookupIdAsync(userId))?.Username ??
                            string.Empty;

        await LoadBans(userId);

        StateDirty();
    }

    public async Task ChangeBanListPlayer(Guid banListPlayer)
    {
        BanListPlayer = banListPlayer;
        await LoadFromDb();
    }
}
