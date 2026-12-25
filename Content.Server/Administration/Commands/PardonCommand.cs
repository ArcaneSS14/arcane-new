using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Console;
// Arcane-Start
using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Shared.Database;
using Robust.Shared.Player;
// Arcane-End

namespace Content.Server.Administration.Commands
{
    [AdminCommand(AdminFlags.Ban)]
    public sealed partial class PardonCommand : LocalizedCommands
    {
        [Dependency] private IServerDbManager _dbManager = default!;
        // Arcane-Start
        [Dependency] private IBanManager _banManager = default!;
        [Dependency] private IAdminManager _admins = default!;
        [Dependency] private ILogManager _logs = default!;
        // Arcane-End

        public override string Command => "pardon";

        public override async void Execute(IConsoleShell shell, string argStr, string[] args)
        {
            var player = shell.Player;

            if (args.Length != 1)
            {
                shell.WriteLine(Help);
                return;
            }

            if (!int.TryParse(args[0], out var banId))
            {
                shell.WriteLine(Loc.GetString($"cmd-pardon-unable-to-parse", ("id", args[0]), ("help", Help)));
                return;
            }

            // Arcane-Start
            try
            {
                await PardonAsync(shell, player, banId);
            }
            catch (Exception e)
            {
                _logs.GetSawmill(BanManager.SawmillId).Error($"Error pardoning ban #{banId}: {e}");
                shell.WriteError(Loc.GetString("punishment-command-failed"));
            }
        }

        private async Task PardonAsync(IConsoleShell shell, ICommonSession? player, int banId)
        {
            // Arcane-End
            var ban = await _dbManager.GetBanAsync(banId);
            // Arcane-Start
            if (player != null && !_admins.HasAdminFlag(player, AdminFlags.Ban))
                return;
            // Arcane-End

            if (ban == null)
            {
                shell.WriteLine($"No ban found with id {banId}");
                return;
            }

            if (ban.Unban != null)
            {
                if (ban.Unban.UnbanningAdmin != null)
                {
                    shell.WriteLine(Loc.GetString($"cmd-pardon-already-pardoned-specific",
                        ("admin", ban.Unban.UnbanningAdmin.Value),
                        ("time", ban.Unban.UnbanTime)));
                }

                else
                    shell.WriteLine(Loc.GetString($"cmd-pardon-already-pardoned"));

                return;
            }

            // Arcane-Start
            if (ban.Type == BanType.Role)
            {
                shell.WriteLine(await _banManager.PardonRoleBan(banId, player?.UserId, DateTimeOffset.UtcNow, ban));
                return;
            }
            // Arcane-End
            var unban = new UnbanDef(banId, player?.UserId, DateTimeOffset.Now); // Arcane
            await _dbManager.AddUnbanAsync(unban); // Arcane-Edit: Inline unban > Preserve committed unban
            // Arcane-Start
            if (ban.Type is BanType.DClass or BanType.Pacifism or BanType.HardPacifism)
                _banManager.OnPunishmentBanPardoned(ban, unban);
            // Arcane-End

            shell.WriteLine(Loc.GetString($"cmd-pardon-success", ("id", banId)));
        }
    }
}
