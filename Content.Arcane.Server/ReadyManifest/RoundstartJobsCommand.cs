using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// Opens the pre-round roster without going through the public manifest.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class RoundstartJobsCommand : LocalizedEntityCommands
{
    [Dependency] private RoundstartJobsSystem _jobs = default!;

    public override string Command => "roundstartjobs";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player || !_jobs.TryOpen(player))
            shell.WriteError(Loc.GetString("roundstart-jobs-unavailable"));
    }
}
