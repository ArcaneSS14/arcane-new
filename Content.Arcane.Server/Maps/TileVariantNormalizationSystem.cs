// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Arcane.Common.CCVar;
using Content.Shared.Maps;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Random;

namespace Content.Arcane.Server.Maps;

/// <summary>
/// Checks saved tile variants when a grid initializes or a mapper requests it.
/// </summary>
public sealed partial class TileVariantNormalizationSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TileSystem _tiles = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MapGridComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<MapGridComponent> grid, ref MapInitEvent args)
    {
        var mode = _cfg.GetCVar(ArcaneCVars.InvalidTileVariantMode);
        if (mode == "off")
            return;

        if (mode is not ("log" or "on"))
        {
            Log.Error($"Invalid tiles.invalid_variant_mode '{mode}'; expected off, log, or on.");
            return;
        }

        ScanGrid(grid, apply: mode == "on", logDetails: mode == "log", logChanges: true);
    }

    /// <summary>
    /// Counts out-of-range variants and, optionally, repairs them in-place without saving to disk.
    /// </summary>
    public (int Invalid, int InvalidDefinitions) NormalizeGrid(Entity<MapGridComponent?> grid, bool apply)
    {
        if (!Resolve(grid, ref grid.Comp))
            return default;

        return ScanGrid((grid.Owner, grid.Comp), apply, logDetails: false, logChanges: false);
    }

    private (int Invalid, int InvalidDefinitions) ScanGrid(
        Entity<MapGridComponent> grid, bool apply, bool logDetails, bool logChanges)
    {
        Dictionary<int, (string Id, byte Variants, int Count, byte MaxVariant)>? issues = null;
        List<(Vector2i, Tile)>? changes = null;
        HashSet<int>? zeroVariants = null;
        RobustRandom? random = null;
        ContentTileDefinition? definition = null;
        var lastType = -1;
        var count = 0;

        // The enumerator already skips empty tiles. Adjacent floor tiles often share one definition.
        foreach (var tileRef in _maps.GetAllTiles(grid.Owner, grid.Comp))
        {
            var tile = tileRef.Tile;
            if (definition == null || lastType != tile.TypeId)
            {
                lastType = tile.TypeId;
                definition = _turf.GetContentTileDefinition(tile);
            }

            var variants = definition.Variants;
            if (variants == 0)
            {
                (zeroVariants ??= new()).Add(tile.TypeId);
                continue;
            }

            if (tile.Variant < variants)
                continue;

            count++;
            if (logDetails)
            {
                issues ??= new();
                if (issues.TryGetValue(tile.TypeId, out var issue))
                    issues[tile.TypeId] = (issue.Id, issue.Variants, issue.Count + 1, Math.Max(tile.Variant, issue.MaxVariant));
                else
                    issues.Add(tile.TypeId, (definition.ID, variants, 1, tile.Variant));
            }

            if (!apply)
                continue;

            var indices = tileRef.GridIndices;
            // Keep the original coordinate-based seed and the tile definition's variant weights.
            var variant = (byte) 0;
            if (variants > 1)
            {
                var seed = unchecked((indices.X * 397 ^ indices.Y) * 397 ^ tile.TypeId);
                random ??= new RobustRandom();
                random.SetSeed(seed);
                variant = _tiles.PickVariant(definition, random);
            }

            (changes ??= new()).Add((indices, new Tile(tile.TypeId, tile.Flags, variant, tile.RotationMirroring)));
        }

        if (zeroVariants != null)
            Log.Error($"Grid {grid.Owner} (map {Transform(grid.Owner).MapID}) has tile definitions with zero variants: {string.Join(", ", zeroVariants)}. These tiles were not changed.");

        if (issues != null)
        {
            var details = string.Join("; ", issues.OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Value.Id}: {pair.Value.Count} cells, Variants={pair.Value.Variants}, max variant={pair.Value.MaxVariant}"));
            Log.Warning($"Found {count} invalid tile variants on grid {grid.Owner} (map {Transform(grid.Owner).MapID}). {details}");
        }

        if (changes != null)
        {
            _maps.SetTiles(grid.Owner, grid.Comp, changes);
            if (logChanges)
                Log.Warning($"Normalized {changes.Count} invalid tile variants on grid {grid.Owner} (map {Transform(grid.Owner).MapID}).");
        }

        return (count, zeroVariants?.Count ?? 0);
    }
}
