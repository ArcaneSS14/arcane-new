using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Console;

namespace Content.Arcane.Server.Administration.Commands;

/// <summary>
/// Parses the shared target, reason, duration and severity arguments of punishment-ban commands.
/// </summary>
public abstract partial class PunishmentBanCommand : LocalizedCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private ILogManager _logs = default!;

    protected abstract BanType Type { get; }

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 2 or > 5 || string.IsNullOrWhiteSpace(args[1]))
        {
            shell.WriteError(Loc.GetString("cmd-ban-invalid-arguments"));
            shell.WriteLine(Help);
            return;
        }

        uint minutes = 0;
        if (args.Length >= 3 && (!uint.TryParse(args[2], out minutes) || !Ban.IsDurationInRange(minutes, DateTimeOffset.Now)))
        {
            shell.WriteError(Loc.GetString("cmd-ban-invalid-minutes", ("minutes", args[2])));
            shell.WriteLine(Help);
            return;
        }

        if (!Enum.TryParse(_cfg.GetCVar(CCVars.ServerBanDefaultSeverity), true, out NoteSeverity severity) || !Enum.IsDefined(severity))
            severity = NoteSeverity.High;

        if (args.Length >= 4 && (!Enum.TryParse(args[3], true, out severity) || !Enum.IsDefined(severity)))
        {
            shell.WriteError(Loc.GetString("cmd-ban-invalid-severity", ("severity", args[3])));
            shell.WriteLine(Help);
            return;
        }

        try
        {
            await GrantAsync(shell, args, minutes, severity);
        }
        catch (Exception e)
        {
            _logs.GetSawmill(BanManager.SawmillId).Error($"Error granting {Type} punishment: {e}");
            shell.WriteError(Loc.GetString("punishment-command-failed"));
        }
    }

    private async Task GrantAsync(IConsoleShell shell, string[] args, uint minutes, NoteSeverity severity)
    {
        var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
        if (shell.Player is { } player && !_admins.HasAdminFlag(player, AdminFlags.Ban))
            return;
        if (located == null)
        {
            shell.WriteError(Loc.GetString("cmd-ban-player"));
            return;
        }

        var info = new CreateServerBanInfo(args[1]);
        info.AddUser(located.UserId, located.Username);
        info.AddHWId(located.LastHWId);
        if (!located.LastModernHWIds.IsDefaultOrEmpty)
        {
            foreach (var hwid in located.LastModernHWIds)
            {
                if (located.LastHWId is { Type: HwidType.Modern } primary && primary.Hwid.AsSpan().SequenceEqual(hwid.AsSpan()))
                    continue;
                info.AddHWId(new ImmutableTypedHwid(hwid, HwidType.Modern));
            }
        }
        if (args.Length == 5)
            info.WithWebhookReason(args[4]);
        info.WithBanningAdmin(shell.Player?.UserId);
        info.WithSeverity(severity);
        if (minutes > 0)
            info.WithMinutes(minutes);

        var ban = Type switch
        {
            BanType.DClass => await _bans.CreateDClassBan(info),
            BanType.Pacifism => await _bans.CreatePacifismBan(info),
            BanType.HardPacifism => await _bans.CreateHardPacifismBan(info),
            _ => throw new InvalidOperationException("Unsupported punishment ban command type"),
        };

        shell.WriteLine(Loc.GetString($"cmd-{Command}-success", ("target", located.Username), ("id", ban.Id ?? 0)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        switch (args.Length)
        {
            case 1:
                return CompletionResult.FromHintOptions(_players.Sessions.Select(session => session.Name).OrderBy(name => name).ToArray(),
                    Loc.GetString($"cmd-{Command}-hint"));
            case 2:
                return CompletionResult.FromHint(Loc.GetString($"cmd-{Command}-hint-reason"));
            case 3:
                var durations = new CompletionOption[]
                {
                    new("0", Loc.GetString("cmd-ban-hint-duration-1")),
                    new("1440", Loc.GetString("cmd-ban-hint-duration-2")),
                    new("4320", Loc.GetString("cmd-ban-hint-duration-3")),
                    new("10080", Loc.GetString("cmd-ban-hint-duration-4")),
                    new("20160", Loc.GetString("cmd-ban-hint-duration-5")),
                    new("43800", Loc.GetString("cmd-ban-hint-duration-6")),
                };
                return CompletionResult.FromHintOptions(durations, Loc.GetString($"cmd-{Command}-hint-duration"));
            case 4:
                var severities = new CompletionOption[]
                {
                    new("none", Loc.GetString("admin-note-editor-severity-none")),
                    new("minor", Loc.GetString("admin-note-editor-severity-low")),
                    new("medium", Loc.GetString("admin-note-editor-severity-medium")),
                    new("high", Loc.GetString("admin-note-editor-severity-high")),
                };
                return CompletionResult.FromHintOptions(severities, Loc.GetString($"cmd-{Command}-hint-severity"));
            case 5:
                return CompletionResult.FromHint(Loc.GetString("cmd-punishment-ban-hint-webhook-reason"));
            default:
                return CompletionResult.Empty;
        }
    }
}
