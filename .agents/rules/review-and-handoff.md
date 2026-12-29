
A completed agent task must leave an evidence-based handoff.

Report:

- what behavior changed and which owner contains it;
- important authority, networking, prediction, persistence, or resource decisions;
- files changed by category;
- exact validation commands and results;
- checks not run and why;
- migration or compatibility risks;
- follow-up work intentionally excluded.

Do not hide uncertainty behind confident wording. Distinguish verified behavior, code inspection, and inference. Separate subjective style preferences from explicit repository conventions (Arcane markers, XML docs, comments, EOF newlines, ownership)—report convention violations clearly without mislabeling them as runtime bugs.

Before committing, inspect `git diff --check`, `git status`, unexpected generated files, and unrelated local changes.
