using Content.Server.Chat.Systems;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components;
using Robust.Shared.Console;
using Robust.Shared.Enums;

namespace Content.Arcane.Server.Chat;

/// <summary>Sends a single binder line through native IC chat without interpreting radio prefixes.</summary>
[AnyCommand]
public sealed partial class RpBinderLocalCommand : LocalizedEntityCommands
{
    [Dependency] private ChatSystem _chat = default!;

    public override string Command => "arcane-rp-local";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || shell.Player is not { Status: SessionStatus.InGame, AttachedEntity: { } actor } player ||
            EntityManager.HasComponent<GhostComponent>(actor) || string.IsNullOrWhiteSpace(args[1]))
            return;

        var type = args[0] switch
        {
            "say" => InGameICChatType.Speak,
            "me" => InGameICChatType.Emote,
            _ => (InGameICChatType?) null,
        };

        if (type is { } channel)
            _chat.TrySendInGameICMessage(actor, args[1].Trim(), channel, ChatTransmitRange.Normal,
                shell: shell, player: player, checkRadioPrefix: false);
    }
}
