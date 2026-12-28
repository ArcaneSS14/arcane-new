<!--
SPDX-FileCopyrightText: 2026 PuroSlavKing <103608145+PuroSlavKing@users.noreply.github.com>
SPDX-FileCopyrightText: 2026 PuroSlavKing <puroslavking@yahoo.com>

SPDX-License-Identifier: AGPL-3.0-or-later
-->

# Arcane module guidance

This file is guidance for Arcane code and resources. In this checkout, runtime code is in the root-level `Content.Arcane.*` projects and resources are under existing `_Arcane` directories in root `Resources`. Root hard rules remain in force.

## Owner-local paths and edit markers

Treat `Content.Arcane.*` projects and verified `_Arcane` resource paths as owner-local.

Do not add `// Arcane`, `// Arcane-Edit`, `# Arcane`, `# Arcane-Edit`, or equivalent Arcane markers inside owner-local paths. These markers are only for Arcane changes to inherited files outside Arcane-owned paths.

Inherited paths—including `Content.Trauma.*`, `Resources/_Trauma/**`, `*.Trauma.cs` partials, other fork paths, and vanilla root paths—are upstream conflict surface, not Arcane owner-local paths, so an Arcane change in them must carry an Arcane marker.

When a line we change carries an upstream marker (for example `cost: 3000 # Trauma - was 1800` changed to `6000`), the resolved line becomes ours and records the replaced current value on the left (`cost: 6000 # Arcane-Edit: 3000 > 6000`). Leaving the upstream marker on our line would claim someone else's authorship and hide our divergence from the next sync. Upstream markers on lines we did not touch stay as they are.

When an inherited file must change, mark the smallest changed block according to `.agents/rules/arcane-edit-markers.md`. Never put a bare `-Start` or `-End` on a line instead of a pair, and do not comment out active code merely to mark a large change.

Before editing a vanilla root path or a Trauma-owned path, look for an owner-local home instead. Syncs arrive along the Trauma trajectory, so both are the conflict surface. See `.agents/rules/fork-trajectory-priority.md` and `.agents/rules/arcane-edit-markers.md`.

## Dependency direction

- Common may depend on root `Content.Common`, but not Arcane Shared, Server, or Client.
- Shared may depend on Arcane Common and root `Content.Shared`.
- Server may depend on Arcane Common, Arcane Shared, and root `Content.Server`.
- Client may depend on Arcane Common, Arcane Shared, and root `Content.Client`.
- Arcane resources belong in the existing `_Arcane` directories under root `Resources`.

Do not add root-to-Arcane dependencies or Arcane-to-foreign-module references for convenience.

## Core access

Arcane projects are separate assemblies from root Content. Verify declarations, modifiers, assemblies, and project references before using root symbols.

A matching namespace, extension method, or partial declaration does not make Arcane code part of core. If Arcane requires inaccessible core state, STOP and identify the smallest reusable core hook.

## Localization structure

New Arcane player-visible text requires `en-US`, plus CI-required nonblank `ru-RU` `name`/`description` entries for new or newly named/described concrete `entity` prototypes (see `.agents/rules/content-and-localization.md`). Add or update other `ru-RU` entries only when the user explicitly requests Russian localization.

Keep `en-US` as the structural source of truth. Do not mirror unrelated English additions, removals, renames, moves, or reordering into Russian automatically.

When Russian localization is in scope, place entries consistently with the existing English structure and source YAML family.

Before selecting a file, inspect only the affected English owner file and search exact and competing keys. Inspect Russian files only when Russian is explicitly requested, required for concrete entity prototypes, or the reported issue is Russian-specific.

The established module-local locale namespace directory is `_Arcane` (exact casing matters on Linux CI). Do not create `arcane`, `_arcane`, or derive a new hierarchy from the module name.

Preserve exact paths, underscores, casing, attributes, variables, selectors, and ordering. When Russian is in scope, use natural wording and do not use `THE(...)` wrappers.

## Existing infrastructure

Prefer Arcane-local systems, components, prototypes, locale, UI, and assets. Use `Content.Tests` or `Content.IntegrationTests` when the existing test ownership covers the behavior.

Do not create a separate Arcane integration-test project or duplicate test fixtures, PoolManager setup, or CI steps without a demonstrated need.

## Current source map

Inspect the actual `Content.Arcane.*` `.csproj` files, `Resources/**/_Arcane/**`, and [`CATALOG.md`](../CATALOG.md) for current file locations, build dependencies, and resource ownership rather than relying on a static file count.

## Verification

Follow `.agents/rules/verification.md` and `.agents/skills/tests-authoring/SKILL.md`: run the smallest affected project build and targeted validator/test for changed behavior; do not run `dotnet restore`, full Release builds, or the global YAML linter by default for local edits.
