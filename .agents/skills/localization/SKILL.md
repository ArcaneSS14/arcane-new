---
name: localization
description: Maintain English-source localization and required concrete-entity or requested Russian entries.
---
# localization

## Когда применять

Use for player-visible FTL keys and locale contracts.

## До изменения

Find owner locale path, exact key, callers and alternatives; for rename/delete search old, new and related keys with consumers.
Confirm the owner path so a new file cannot shadow an existing locale file. Leave `ru-RU` untouched unless requested, Russian-specific, or required by CI for concrete `entity` prototypes.

## Правила и границы

### Source ledger

Claim: `en-US` is the structural localization source; `ru-RU` changes require an explicit request or CI concrete-entity prototype coverage.
Source: Root `AGENTS.md` and `.agents/rules/content-and-localization.md`.
Source type: Arcane
Checked against branch: `9ccc40e374`
Volatility: branch-bound
Recheck trigger: Changing repository localization policy or locale-root ownership.
`en-US` is structural truth. Update `ru-RU` only on explicit request or for CI-required nonblank `name`/`description` on new or newly named/described concrete `entity` prototypes (`.agents/rules/content-and-localization.md`). Preserve attributes, variables, selectors, markup, placeholders and ordering.
Preserve line breaks and control hints. When Russian is in scope use natural Russian; do not retain English placeholders or THE wrappers.

### Minimal examples

Correct: change the existing English owner file for visible text (plus required concrete-entity `ru-RU` override). Prohibited: update unrelated Russian strings during an English-only task. Stop: report unknown key owner or locale contract.

## Выбор подхода

Use localization-in-code when code/UI resolves text and prototype-localization when a prototype field resolves a key. Never use a prototype ID as display fallback.

## Антипаттерны

Do not invent uncertain translations, flatten selectors, or leave stale key consumers.

## Проверка

Inspect affected en-US structure and final FTL diff; run a targeted validator only when it exists.
Do not run restore, a full build or global YAML lint for FTL-only work.

## References

- [Localization workflow](references/localization-workflow.md): Read this when adding, moving, renaming, or reviewing player-visible locale keys and their usage.
