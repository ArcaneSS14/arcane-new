using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Arcane.Server.PdaMessenger;

/// <summary>
/// Admin command that blocks a player from sending PDA messenger messages for the current round.
/// </summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class PdaMuteCommand : PdaMuteCommandBase
{
    /// <inheritdoc />
    public override string Command => "pdamute";

    /// <inheritdoc />
    protected override bool Muted => true;

    /// <inheritdoc />
    protected override LocId SuccessMessage => "cmd-pdamute-success";

    /// <inheritdoc />
    protected override LocId UnchangedMessage => "cmd-pdamute-unchanged";
}

/// <summary>
/// Admin command that lifts a round-scoped PDA messenger mute from a player.
/// </summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class PdaUnmuteCommand : PdaMuteCommandBase
{
    /// <inheritdoc />
    public override string Command => "pdaunmute";

    /// <inheritdoc />
    protected override bool Muted => false;

    /// <inheritdoc />
    protected override LocId SuccessMessage => "cmd-pdaunmute-success";

    /// <inheritdoc />
    protected override LocId UnchangedMessage => "cmd-pdaunmute-unchanged";
}

/// <summary>
/// Shared implementation for <c>pdamute</c> and <c>pdaunmute</c>.
/// </summary>
public abstract partial class PdaMuteCommandBase : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private PdaMessengerCartridgeSystem _messenger = default!;
    [Dependency] private IPlayerManager _players = default!;

    /// <summary>
    /// Target mute state applied by this command.
    /// </summary>
    protected abstract bool Muted { get; }

    /// <summary>
    /// Localization key printed when the mute state changes.
    /// </summary>
    protected abstract LocId SuccessMessage { get; }

    /// <summary>
    /// Localization key printed when the target player is already in the requested state.
    /// </summary>
    protected abstract LocId UnchangedMessage { get; }

    /// <inheritdoc />
    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_players.TryGetSessionByUsername(args[0], out var target))
        {
            shell.WriteError(Loc.GetString("shell-target-player-does-not-exist"));
            return;
        }

        if (!_messenger.SetMuted(target.UserId, Muted))
        {
            shell.WriteLine(Loc.GetString(UnchangedMessage, ("player", target.Name)));
            return;
        }

        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium,
            $"{shell.Player?.Name ?? "Console"} used {Command} on {target.Name}");
        shell.WriteLine(Loc.GetString(SuccessMessage, ("player", target.Name)));
    }

    /// <inheritdoc />
    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(
                CompletionHelper.SessionNames(players: _players),
                Loc.GetString("cmd-pdamute-hint"))
            : CompletionResult.Empty;
    }
}
