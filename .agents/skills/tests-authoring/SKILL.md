---
name: tests-authoring
description: Author deterministic owner-correct tests that prove observable contracts through valid APIs.
---

# tests-authoring

## Когда применять

Use when authoring or reviewing a focused regression test for a caller-visible contract.

## До изменения

Establish the owner, assembly, runtime side, access boundary, production entry point, original failing behavior, and expected observable outcome. Locate the existing owner test project and nearby test pattern before writing setup. Place focused root tests in `Content.Tests` (note: `Content.Tests.csproj` does not reference `Content.Arcane.Server`, only `Content.Arcane.Client` and core/Trauma assemblies) and root integration tests in `Content.IntegrationTests` (place Arcane integration tests under `Content.IntegrationTests/Tests/_Arcane/` so the `suite: arcane` CI matrix runs them).

## Правила и границы

- Commit a new permanent test only when breakage risks server/client crashes, load/performance regressions, authority/data corruption, or fragile code likely to break on upstream syncs. Keep CI overhead negligible (target ≤10 s added CI runtime): prefer `Content.Tests` or an existing lightweight fixture over extra maps, rounds, or heavy loops, name tests by domain/contract (not PR title), combine related assertions into one setup, and keep temporary exploratory checks out of the repo.
- A regression test must fail specifically on the original defect/invariant (not an unrelated name, visibility, or setup mismatch) and prove a caller-visible contract. Act through the production public API, real event, command, UI message, or lifecycle entry point.
- Verify declarations, access modifiers, assemblies, runtime sides, and project references before using a symbol. Do not use private reflection.
- Use controlled simulation time, deterministic randomness, and explicit setup/cleanup. Do not depend on wall-clock sleep, machine locale, live services, test order, or leaked global state.
- Cover boundary, permission, deletion, cancellation, reconnect, stale state, or provider-specific behavior when it belongs to the defect. Test Russian behavior only when Russian is in scope.
- Do not create duplicate projects, fixtures, CI steps, MSBuild targets, or `module.yml` entries.

### Source ledger

Claim: Focused root tests use `Content.Tests`, root integration tests use `Content.IntegrationTests`, and owner selection comes from current project/catalog evidence.
Source: `Modules/CATALOG.md`, current `.csproj` files, and neighboring owner tests.
Source type: Arcane
Checked against branch: `66cf1fb0a7`
Volatility: branch-bound
Recheck trigger: Changing test project layout, catalog ownership, or test infrastructure.

### Minimal examples

Correct: make a deterministic test fail on the original caller-visible defect. Prohibited: reflect private state or sleep on wall clock. Stop: report inaccessible production entry point.

## Выбор подхода

Use a focused root test for a local contract and integration coverage only for a real cross-layer production path. Prefer the nearest existing owner fixture and deterministic control point over a broader asynchronous test harness.

## Антипаттерны

- Do not bloat CI with permanent tests for trivial YAML/loadout/text/style changes, unnecessary `Fresh`/`Destructive` pairs, `GC.Collect` in parallel suites, long simulated-second loops instead of stepping timers, brittle snapshots of balance numbers/catalog sizes/RSI frames/compressed PNG hashes, `TestContext.WriteLine` (`NUnit1033`), or nullable annotations outside `#nullable enable` (`CS8632`). When trimming tests, keep unique failure branches and test config hooks with non-default values.
- Do not test inaccessible private state instead of observable behavior, mask the defect with setup shortcuts, or rely on timing/order coincidence.
- Do not claim regression coverage exists until the test is added and run.
- Do not expand to a full suite by default when the authored focused test and its affected build establish the contract.

## Проверка

Run the authored focused test and directly needed build when appropriate. Report the exact command/result and any check not run; never state that a test passed or coverage exists without executing it.

## References

- [Regression test design](references/regression-test-design.md): Read this when designing regression coverage or interpreting before/after evidence, including when the old revision cannot run the test.
