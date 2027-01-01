# Arcane edit markers

Marking an inherited file keeps Arcane changes visible across upstream syncs. Unmarked inherited changes get silently reverted during a rebase.

First choose the [owner-local destination](architecture-and-ownership.md#owner-local-paths). Edit markers apply only to changed runs inside existing inherited files; never wrap any new file whole-file (even when an assembly boundary requires it outside `Content.Arcane.*`) or imitate legacy whole-file wrappers.

## Which form to use

Choose the form by actual `-`/`+` diff boundaries per cohesive contiguous run of one semantic change. Unchanged unrelated code or a section boundary ends the run. Never widen a block to swallow unrelated upstream code, comments, or license notices.

| Change | Form | Location |
|---|---|---|
| 1 line added | inline `Arcane` | trailing on the added line, never on a preceding line |
| 2+ lines added (or a multi-line cohesive added unit) | `Arcane-Start` / `Arcane-End` | wraps the added unit on the same indentation level |
| 1 line changed | inline `Arcane-Edit` | trailing on the changed line, never on a preceding line |
| 2+ lines changed (or cohesively rewritten region) | `Arcane-Edit-Start` / `Arcane-Edit-End` | wraps the changed region; keep active code active |
| inherited C# block removed or moved | [Deleted C# blocks](#deleted-c-blocks) | disabled in place only when no active replacement occupies that site |

- **Trailing only for single-line markers in C#/YAML:** never put `// Arcane` or `// Arcane-Edit: ...` on a separate line above the edited line. If a reason does not fit at the end of the line, shorten or omit it (preceding-line placement is for `.ftl` only).
- **Never wrap 1 line in `-Start`/`-End`, and never use `-Start`/`-End` as a trailing marker.**
- **Cohesive blocks over micro-fragmentation:** wrap one cohesive multi-line added unit (`/// <summary>` + attributes + declaration, `{ ... }` added around a new block, contiguous related fields/helpers/array entries, or 2+ added `using`s) in **one** `Arcane-Start` / `Arcane-End` rather than scattering inline markers or mini-pairs. When an inherited method or region is cohesively rewritten (including related in-block additions and 1–2 unchanged structural lines inside that rewritten span), wrap that span in **one** `Arcane-Edit-Start` / `Arcane-Edit-End` instead of alternating micro-blocks; keep standalone additions in `Arcane-Start` / `Arcane-End`, and never bridge unrelated unchanged code, YAML parents, or untouched foreign markers.

## Marker syntax as it exists

```
C#:    // Arcane
C#:    // Arcane-Edit: <old> > <new>  (or : <Short reason> for multi-token expression edits)
C#:    // Arcane-Start[: <Short reason>]  ...  // Arcane-End
C#:    // Arcane-Edit-Start[: <Short reason>]  ...  // Arcane-Edit-End
YAML:  # Arcane
YAML:  # Arcane-Edit: <old> > <new>  (or bare # Arcane-Edit for sound paths)
YAML:  # Arcane-Start[: <Short reason>]  ...  # Arcane-End
YAML:  # Arcane-Edit-Start[: <Short reason>]  ...  # Arcane-Edit-End
XML:   <!-- Arcane --> | <!-- Arcane-Edit: <old> > <new> -->  (XAML/csproj/props; never embed `--`)
XML:   <!-- Arcane-Start[: <Short reason>] --> ... <!-- Arcane-End -->  (or Arcane-Edit-Start / Arcane-Edit-End)
```

### Marker explanations, capitalization, and conciseness

- **Bare default for additions and block starts:** keep `Arcane`, `Arcane-Start`, and `Arcane-Edit-Start` bare whenever the diff is self-explanatory. Single-line `Arcane-Edit` keeps `<old> > <new>` for value replacements (self-explanatory sound-path replacements may use bare `# Arcane-Edit`; multi-token expression edits where `<old> > <new>` would be unreadable may use a concise capitalized `: <Short reason>`). Never write multi-line explanations or narrative paragraphs inside a marker—at most **one short phrase on the same line**. Neither `-End` ever takes a colon.
- **Capitalize prose after the colon:** every natural-language description after `Arcane-Edit:`, `Arcane-Start:`, or `Arcane-Edit-Start:` starts with a **capital letter**. Preserve original/lowercase casing **only** for literal values, identifiers, types, or paths in `<old> > <new>` (e.g. `false > true`, `void > bool`, `3000 > 6000`).

```csharp
// Good
enabled = true; // Arcane-Edit: false > true
// Arcane-Edit-Start: Refresh open silo UIs after pool change
...
// Arcane-Edit-End
cost: 6000 # Arcane-Edit: 3000 > 6000

// Wrong (lowercase prose, preceding-line inline Edit, or multi-line essay)
// Arcane-Edit: prefer server snapshot
var mats = _external ?? _storage.GetStoredMaterials(uid);
// Arcane-Start: the silo leaves the pool total even when it had no devices of its own, so the pool always
// refreshes and notifies detached devices after links are cleared.
```

### Special file formats

- **Inherited C# `///` XML-doc blocks:** never append `// Arcane...` to a `///` line (leaks into doc text) and never insert `//` mid-block (splits XML doc). Mark changed `///` lines with XML comments (`<!-- Arcane -->` / `<!-- Arcane-Edit: <old> > <new> -->` for 1 line; `/// <!-- Arcane-Start -->` ... `/// <!-- Arcane-End -->` or `-Edit-` for 2+ lines; place outside open tags like `<see`; never embed `--` or end text with `-` inside `<!-- ... -->`—paraphrase or use a paired block). Wrap with outer `// Arcane-Edit-Start` / `// Arcane-Edit-End` only when replacing the entire doc block (never pulling in an unchanged member).
- **Inherited `.ftl` (Fluent) files:** never place trailing `# Arcane...` on a value line (Fluent renders it to players as literal text). Place `# Arcane` / `# Arcane-Edit` on its own comment line immediately before the changed entry.
- **Metadata & sound-path exceptions:** never put `Arcane-Edit` on `copyright`/`license`/`source` entries in `attributions.yml` or `meta.json`. A self-explanatory single-line sound-path replacement may use a bare `# Arcane-Edit`; other single-line value replacements keep `<old> > <new>`.
- **Provenance vs explanation:** `# Arcane-Edit: <old> > <new>` records what was replaced (during merge conflicts it supplements, never replaces, `.agents/rules/merge-conflict-resolution.md`). Never mention donor forks (`ADT`, `Backmen`, `Corvax`) or asset origins in code markers/comments—use `attributions.yml` / `meta.json`. Use standalone `// Arcane: <Reason>` only when non-obvious context is genuinely needed; it does not mark adjacent code.

## Added usings

Keep `global using` before non-global `using` directives. Within each category, place Arcane imports in one contiguous sorted group (`System` first, then alphabetical) **after** inherited imports, with no blank lines between adjacent directives. Mark 1 added import with trailing `// Arcane`; wrap 2+ added imports in one `// Arcane-Start` / `// Arcane-End` pair. Preserve inherited order and untouched foreign markers; owner-local files sort the same way without markers. Follow [C# layout](csharp-writing-conventions.md#file-layout) for header/namespace spacing.

```csharp
using Content.Shared.Atmos;
using Robust.Shared.Map;

// Arcane-Start
using Content.Arcane.Shared.Atmos;
using Content.Arcane.Shared.Map;
// Arcane-End
```

## More than five modified lines

Even across large multi-line edits (five or more lines), line count changes the marker form, not whether working behavior stays active. Wrap modified lines in `Arcane-Edit-Start` / `Arcane-Edit-End` and keep live code/data active; add a concise single-line reason suffix only when needed.

For intentionally disabled YAML entries (when not replaced in place), preserve the exact original upstream text with `#` at column 0 and one space before the trailing marker (or wrapped in `# Arcane-Edit-Start` / `# Arcane-Edit-End`):

```yaml
#   - type: Clothing # Arcane-Edit: Removed
```

```yaml
# Arcane-Edit-Start
# FloorTileItemGrayConcrete: FloorTileItemConcrete
# AsteroidRockBananium: AsteroidRock
# Arcane-Edit-End
```

When an entry is actively replaced rather than disabled, keep the replacement active with `Arcane-Edit: <old> > <new>` (1 line) or `Arcane-Edit-Start` / `Arcane-Edit-End` (2+ lines) instead of leaving commented duplicates beside it.

## Deleted C# blocks

Keep a removed inherited C# block disabled in place between `/* // Arcane-Edit-Start` and `*/ // Arcane-Edit-End` only when there is no active replacement at that site (preserve the exact original text; if it contains `*/`, use line comments inside a normal edit pair). Moving an inherited C# block within a file counts as a removal at the old site plus a marked addition at the new site. If an active replacement occupies that site—including when the replacement also removes surrounding upstream lines—anchor `Arcane-Edit` / `Arcane-Edit-Start` at the replacement site covering the removed portion instead of marking only surviving additions.

## Merging and boundaries

- Merge adjacent pairs or adjacent inline markers of the **same change kind** within one semantic run (aligning marker indentation with the code). Never leave inner inline markers inside an enclosing `-Start`/`-End` pair; when merging inline `Arcane-Edit` markers into a block, preserve needed `<old> > <new>` sync history in a concise single-line reason suffix without inventing values:

```yaml
# Arcane-Start
itemOne: 1
itemTwo: 2
# Arcane-End
```

- Keep separate runs separate when unrelated unchanged upstream lines intervene or when change kinds differ (`Arcane-Start` vs `Arcane-Edit-Start` do not merge across distinct semantic changes; cohesively rewritten inherited blocks with intertwined edits and additions use one `Arcane-Edit-Start` / `Arcane-Edit-End`).
- Never widen a block across untouched foreign markers or unrelated methods.

## Foreign markers are upstream markers

`Trauma`, `Goobstation`, `Goob`, `DeltaV`, `Shitmed`, and `EinsteinEngines` markers record upstream authorship. **Every change we author uses Arcane markers only—never `Trauma - `, `<Trauma>`, or `/* Trauma`.**

- Untouched lines keep their upstream marker unchanged.
- Lines we modify replace the upstream marker with `Arcane-Edit` (e.g. `cost: 6000 # Arcane-Edit: 3000 > 6000`).
- `Content.Trauma.*`, `Resources/_Trauma/**`, and `*.Trauma.cs` are inherited Trauma surfaces and require Arcane markers on our edits. Arcane-owned paths from the [placement table](architecture-and-ownership.md#owner-local-paths) need none.
- Never nest an Arcane block inside another fork's block (such as `<Trauma>`); split sequentially by owner.

## Verification

Inspect the actual `-`/`+` diff per inherited file (not just balanced counts):

- Every added, changed, removed, or moved hunk (including added `using`s) is marked with the right form (`Arcane` vs `Arcane-Edit`, inline vs paired) and matches code indentation.
- No inline `Arcane`/`Arcane-Edit` placed on a preceding line in C#/YAML, no trailing `# Arcane...` on `.ftl` value lines, no multi-line prose inside markers, and all prose after `:` starts with a capital letter.
- `-Start`/`-End` counts match; no empty, nested, or cross-fork-nested pairs; no micro-fragmentation of one cohesive region.
- No ownership markers in owner-local or new files, no foreign/donor-fork markers on Arcane edits, no unrelated upstream marker rewrites, and no unauthorized `SPDX` changes (see root `AGENTS.md`). Do not repair unrelated inherited marker defects while making a scoped edit—report them separately.

Marking a divergence is not an excuse to edit an inherited file—check `.agents/rules/fork-trajectory-priority.md` first.
