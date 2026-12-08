# Check the Russian Fluent locale

Use Python 3.11 or newer from the repository root:

```sh
git submodule update --init RobustToolbox
python3 -m pip install -r Tools/localize/requirements.txt
python3 -m unittest discover -s Tools/localize -p 'test_*.py'
python3 Tools/localize/check_locale.py --require-complete
```

The validator uses the pinned **English** engine files for Russian overrides
under `Resources/Locale/ru-RU/_Engine`. If those engine locale files have already
been obtained elsewhere, `--engine-root <path-to-engine-en-US>` can use that copy.

`en-US` defines IDs, value/attribute presence, variables, relative file paths and
selector contracts. Preserve source selectors and their default and explicit
numeric variants. Russian can add plural variants or selectors for grammatical
agreement, and it should replace English-only article and pluralization
functions with natural wording. Keep non-grammar function names and arguments
intact.

An entity's plain name, description or editor suffix can come from its YAML
prototype (including inheritance). Add the Russian override in `ru-RU` without
copying that English text into Fluent. The validator verifies the prototype and
the specific YAML field. YAML-backed fields are reported separately and are not
valid targets for Fluent references from other messages.

When a new custom formatter is registered in the game and used in FTL,
update its validator contract and tests alongside it.

CI runs the validator and its regression tests when content locales, prototypes,
the RobustToolbox pin, or the validation tools change. CI reports untranslated
English fields without failing on coverage alone, so English-only changes do
not force a translation. Use `--require-complete` to verify a full Russian update
before publishing it, and `--missing-report <path>` if you need all missing IDs.

New references to unknown messages, terms, or attributes fail validation even
without `--require-complete`. Exact unresolved references inherited from English
are recorded in `legacy-english-references.txt` and reported separately. Remove
an entry when the underlying reference is fixed.

These are static checks. For new runtime functions, also exercise the affected
message in both language bundles, including English fallback from Russian.
