using Content.Server.Chat.Systems;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Enums;

namespace Content.Server.Chat.Commands;

[AnyCommand]
internal sealed partial class NearbyEmoteCommand : LocalizedEntityCommands
{
    [Dependency] private ChatSystem _chat = default!;

    public override string Command => "nearbyemote";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { Status: SessionStatus.InGame } player || args.Length == 0)
            return;

        var text = string.Join(" ", args).Trim();
        if (text.Length != 0)
            _chat.TrySendNearbyEmote(player, text, shell);
    }
}
