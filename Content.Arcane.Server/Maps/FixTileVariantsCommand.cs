// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Maps;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class FixTileVariantsCommand : LocalizedEntityCommands
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TileVariantNormalizationSystem _normalizer = default!;

    public override string Command => "fixtilevariants";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--check"))
        {
            shell.WriteError(Help);
            return;
        }

        var apply = args.Length == 2;
        var invalid = 0;
        var invalidDefinitions = 0;
        var grids = 0;

        switch (args[0])
        {
            case "map":
                if (!int.TryParse(args[1], out var id) || id <= 0 || !_maps.MapExists(new MapId(id)))
                {
                    shell.WriteError(Loc.GetString("cmd-fixtilevariants-invalid-map", ("id", args[1])));
                    return;
                }

                foreach (var grid in _maps.GetAllGrids(new MapId(id)).ToArray())
                    ProcessGrid(grid);

                break;
            case "grid":
                if (!NetEntity.TryParse(args[1], out var netId)
                    || !EntityManager.TryGetEntity(netId, out var uid)
                    || !EntityManager.TryGetComponent<MapGridComponent>(uid, out var component))
                {
                    shell.WriteError(Loc.GetString("cmd-fixtilevariants-invalid-grid", ("id", args[1])));
                    return;
                }

                ProcessGrid((uid.Value, component));
                break;
            default:
                shell.WriteError(Help);
                return;
        }

        shell.WriteLine(Loc.GetString(apply ? "cmd-fixtilevariants-fixed" : "cmd-fixtilevariants-checked",
            ("tiles", invalid), ("grids", grids), ("definitions", invalidDefinitions)));

        void ProcessGrid(Entity<MapGridComponent> grid)
        {
            var result = _normalizer.NormalizeGrid((grid.Owner, grid.Comp), apply);
            invalid += result.Invalid;
            invalidDefinitions += result.InvalidDefinitions;
            grids++;
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(["map", "grid"]),
            2 when args[0] == "map" => CompletionResult.FromOptions(CompletionHelper.MapIds(EntityManager)),
            2 when args[0] == "grid" => CompletionResult.FromOptions(CompletionHelper.Components<MapGridComponent>(args[1], entManager: EntityManager)),
            3 => CompletionResult.FromOptions(["--check"]),
            _ => CompletionResult.Empty,
        };
    }
}
