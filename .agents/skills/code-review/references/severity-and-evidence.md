
Use severity from impact, reachability, and recoverability.

- Critical: privilege compromise, widespread data loss, or repository-breaking behavior.
- High: exploitable authority bug, common crash, severe desync, or irreversible state corruption.
- Medium: reproducible incorrect behavior, compatibility break, or meaningful operational failure.
- Low: localized maintenance issue with a credible future failure mode.
- Convention: explicit repository-rule violation (missing/wrong Arcane markers, new partial prototypes, unjustified/heavy CI tests, single-line XML `<summary>`, unauthorized SPDX edits) — report exact rule and scope without mislabeling it as a runtime bug.

Support findings with code paths, tests, logs, or a concrete execution sequence. Do not label hypothetical style concerns as defects.
