cmd-fixtilevariants-desc = Repairs out-of-range saved tile variants on a map or grid.
cmd-fixtilevariants-help = Usage: {$command} <map|grid> <map ID or grid entity ID> [--check]
    --check reports invalid variants without changing tiles. Fixes are not saved to disk automatically.
cmd-fixtilevariants-invalid-map = No loaded map with ID {$id}.
cmd-fixtilevariants-invalid-grid = No loaded grid with entity ID {$id}.
cmd-fixtilevariants-fixed = Repaired {$tiles} tile variants across {$grids} grids. Unfixable tile definitions (counted per grid): {$definitions}. Save the map or grid to keep the changes.
cmd-fixtilevariants-checked = Found {$tiles} repairable tile variants across {$grids} grids. Unfixable tile definitions (counted per grid): {$definitions}. No tiles changed.
