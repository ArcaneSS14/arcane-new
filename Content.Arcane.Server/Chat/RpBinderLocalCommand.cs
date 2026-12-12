using Content.Server.Chat.Systems;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Console;
using Robust.Shared.Enums;

namespace Content.Arcane.Server.Chat;

/// <summary>
/// Sends a line only while the original actor and department still match the session.
/// </summary>
[AnyCommand]
public sealed partial class RpBinderLocalCommand : LocalizedEntityCommands
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;

    public override string Command => "arcane-rp-local";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 4 || shell.Player is not { Status: SessionStatus.InGame, AttachedEntity: { } actor } player ||
            !NetEntity.TryParse(args[1], out var expectedActor) || EntityManager.GetNetEntity(actor) != expectedActor ||
            EntityManager.HasComponent<GhostComponent>(actor) || string.IsNullOrWhiteSpace(args[3]))
            return;

        var type = args[0] switch
        {
            "say" => InGameICChatType.Speak,
            "me" => InGameICChatType.Emote,
            _ => (InGameICChatType?) null,
        };

        if (type is not { } channel || args[2] != DepartmentToken(actor))
            return;

        _chat.TrySendInGameICMessage(actor, args[3].Trim(), channel, ChatTransmitRange.Normal,
            shell: shell, player: player, checkRadioPrefix: false);
    }

    private string DepartmentToken(EntityUid actor)
    {
        if (_minds.TryGetMind(actor, out var mind, out _) &&
            _jobs.MindTryGetJob(mind, out var job) &&
            (_jobs.TryGetPrimaryDepartment(job.ID, out var department) || _jobs.TryGetDepartment(job.ID, out department)))
            return "department:" + department.ID;

        return "general";
    }
}
