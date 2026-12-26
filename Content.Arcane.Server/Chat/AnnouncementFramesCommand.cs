using Content.Arcane.Common.CCVar;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Configuration;
using Robust.Shared.Console;

namespace Content.Arcane.Server.Chat;

/// <summary>
/// Lets staff change the default icon frame for automatic broadcasts without general CVar access.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class AnnouncementFramesCommand : LocalizedCommands
{
    [Dependency] private IConfigurationManager _configuration = default!;

    public override string Command => "announcementframes";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) =>
        args.Length == 1
            ? CompletionResult.FromOptions(CompletionHelper.Booleans)
            : CompletionResult.Empty;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !bool.TryParse(args[0], out var enabled))
        {
            shell.WriteError(Help);
            return;
        }

        _configuration.SetCVar(ArcaneCVars.AnnouncementIconFrames, enabled);
        shell.WriteLine(Loc.GetString(enabled ? "cmd-announcementframes-on" : "cmd-announcementframes-off"));
    }
}
