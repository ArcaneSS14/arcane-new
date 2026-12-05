#!/usr/bin/env python3
"""Check Russian Fluent IDs, duplicates and coverage against Arcane's English catalog."""
import argparse
import re
from collections import Counter
from pathlib import Path
import sys

from fluent.syntax import FluentParser, ast


def parsed_entries(parser, text):
    # Linguini (the game's Fluent engine) accepts variable-valued named
    # arguments that fluent.syntax rejects. Adapt them for static indexing
    # only; the FTL bytes used by the game remain untouched.
    for node in parser.parse(text).body:
        if isinstance(node, ast.Junk) and {e.code for e in node.annotations} == {"E0014"}:
            adapted, count = re.subn(r'(:[ \t]*)\$([A-Za-z][\w-]*)(?=[ \t]*[,\)])',
                                     r'\1"__linguini_var_\2"', node.content)
            if count:
                recovered = parser.parse(adapted).body
                if len(recovered) == 1 and isinstance(recovered[0], (ast.Message, ast.Term)):
                    yield recovered[0]
                    continue
        yield node


def variable_names(node):
    if isinstance(node, ast.VariableReference):
        yield node.id.name
    elif isinstance(node, ast.StringLiteral) and node.value.startswith("__linguini_var_"):
        yield node.value.removeprefix("__linguini_var_")
    elif isinstance(node, ast.BaseNode):
        for value in vars(node).values():
            yield from variable_names(value)
    elif isinstance(node, list):
        for value in node:
            yield from variable_names(value)


def catalog(root):
    parser = FluentParser(with_spans=False)
    entries, duplicates, syntax, variables = {}, [], [], {}
    for path in sorted(root.rglob("*.ftl")):
        if not path.is_file():
            continue
        rel = path.relative_to(root)
        for node in parsed_entries(parser, path.read_text(encoding="utf-8-sig")):
            if isinstance(node, ast.Junk):
                syntax.extend(f"{rel}: {error.code} {error.message}" for error in node.annotations)
            if not isinstance(node, (ast.Message, ast.Term)):
                continue
            key = ("-" if isinstance(node, ast.Term) else "") + node.id.name
            attrs = [attr.id.name for attr in node.attributes]
            if key in entries:
                duplicates.append(f"{key}: {entries[key][0]} and {rel}")
            for attr, count in Counter(attrs).items():
                if count > 1:
                    duplicates.append(f"{key}.{attr}: repeated in {rel}")
            entries[key] = (rel, set(attrs) | ({""} if node.value is not None else set()))
            patterns = {attr.id.name: attr.value for attr in node.attributes}
            if node.value is not None:
                patterns[""] = node.value
            for attr, value in patterns.items():
                field = f"{key}.{attr}" if attr else key
                variables[field] = set(variable_names(value))
    return entries, duplicates, syntax, variables


def field_names(entries):
    return {f"{key}.{attr}" if attr else key for key, (_, attrs) in entries.items() for attr in attrs}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--engine-root", type=Path, help="Pinned engine Resources/Locale/en-US directory")
    parser.add_argument("--require-complete", action="store_true", help="Fail if any English field lacks Russian")
    parser.add_argument("--missing-report", type=Path, help="Write all missing Russian fields to a UTF-8 text file")
    args = parser.parse_args()
    base = args.root / "Resources" / "Locale"
    for name in ("en-US", "ru-RU"):
        if not (base / name).is_dir():
            parser.error(f"Required locale directory not found: {base / name}")

    source, en_duplicates, en_syntax, en_vars = catalog(base / "en-US")
    target, ru_duplicates, ru_syntax, ru_vars = catalog(base / "ru-RU")
    content_fields = field_names(source)
    engine_root = args.engine_root or args.root / "RobustToolbox" / "Resources" / "Locale" / "en-US"
    engine_fields = set()
    if (base / "ru-RU" / "_Engine").is_dir():
        if not engine_root.is_dir():
            parser.error("Engine locale overrides require the pinned RobustToolbox submodule or --engine-root")
        engine, engine_duplicates, engine_syntax, engine_vars = catalog(engine_root)
        engine_fields = field_names(engine)
        collisions = sorted(source.keys() & engine.keys())
        en_duplicates += engine_duplicates + [f"{key} in content and engine" for key in collisions]
        en_syntax += engine_syntax
        source |= engine
        en_vars |= engine_vars
    en_fields, ru_fields = field_names(source), field_names(target)
    if engine_fields:
        print(f"Content coverage: {len(content_fields & ru_fields)}/{len(content_fields)}")
        print(f"Engine coverage: {len(engine_fields & ru_fields)}/{len(engine_fields)}")
    missing = sorted(en_fields - ru_fields)
    stale = sorted((ru_fields - en_fields) | (target.keys() - source.keys()))
    wrong_vars = [f"{field}: EN={sorted(en_vars[field])}, RU={sorted(ru_vars[field])}"
                  for field in sorted(en_fields & ru_fields) if en_vars[field] != ru_vars[field]]
    if args.missing_report:
        args.missing_report.write_text("".join(f"{key}\n" for key in missing), encoding="utf-8")
    print(f"Coverage: {len(en_fields & ru_fields)}/{len(en_fields)} fields; missing: {len(missing)}")
    if en_syntax:
        print(f"Warning: {len(en_syntax)} syntax diagnostics in the English source; coverage excludes unparsed source entries.")
    for name, items in (("Duplicate English", en_duplicates), ("Duplicate Russian", ru_duplicates),
                        ("Russian syntax", ru_syntax), ("Unexpected Russian", stale),
                        ("Variable mismatches", wrong_vars)):
        print(f"{name}: {len(items)}")
        for item in items[:30]:
            print(f"  {item}")
    return int(bool(en_duplicates or ru_duplicates or ru_syntax or stale or wrong_vars
                    or (args.require_complete and (missing or en_syntax))))


if __name__ == "__main__":
    sys.exit(main())
