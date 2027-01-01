using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;

namespace Content.Arcane.Server.EntityCloner;

/// <summary>
/// Админ-команда: клонирует сущность по UID рядом с персонажем.
/// Называется cloneitem, потому что команда clone в Arcane уже занята Toolshed-командой клонирования гуманоидов.
/// </summary>
[AdminCommand(AdminFlags.Spawn)]
public sealed partial class EntityClonerCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entities = default!;

    public string Command => "cloneitem";
    public string Description => Loc.GetString("cmd-cloneitem-desc");
    public string Help => Loc.GetString("cmd-cloneitem-help", ("command", Command));

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (shell.Player?.AttachedEntity is not { } player)
        {
            shell.WriteError(Loc.GetString("entity-cloner-command-player-only"));
            return;
        }

        if (!NetEntity.TryParse(args[0], out var netEntity)
            || !_entities.TryGetEntity(netEntity, out var targetUid)
            || targetUid is not { } target)
        {
            shell.WriteError(Loc.GetString("shell-could-not-find-entity-with-uid", ("uid", args[0])));
            return;
        }

        if (target == player)
        {
            shell.WriteError(Loc.GetString("entity-cloner-command-self"));
            return;
        }

        var clonerSystem = _entities.System<EntityClonerSystem>();
        if (clonerSystem.IsCloneRestricted(target))
        {
            shell.WriteError(Loc.GetString("entity-cloner-command-restricted"));
            return;
        }

        if (!clonerSystem.TryClone(target, out var clone))
        {
            shell.WriteError(Loc.GetString("entity-cloner-command-failed"));
            return;
        }

        // IConsoleCommand создаётся корневым IoC, поэтому EntitySystem получаем через IEntityManager.
        var transform = _entities.System<SharedTransformSystem>();
        transform.SetCoordinates(clone, transform.GetMoverCoordinates(player));
        shell.WriteLine(Loc.GetString("entity-cloner-command-success", ("uid", _entities.GetNetEntity(clone))));
    }
}
