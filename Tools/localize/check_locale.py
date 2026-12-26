#!/usr/bin/env python3
"""Check Russian Fluent contracts against Arcane's English catalog."""
import argparse
import json
import re
from collections import Counter, defaultdict, deque
from dataclasses import dataclass
from graphlib import CycleError, TopologicalSorter
from pathlib import Path
import sys

from fluent.syntax import FluentParser, ast
from yaml import YAMLError

from prototype_fields import entity_locale_sources, missing_entity_field, yaml_entity_fields


def parsed_entries(parser, text, *, english=False):
    # Tolerate the English comments that omit Fluent's required
    # space after '#'. Only adapt standalone comments, not message content.
    if english:
        text = re.sub(r"(?m)^(#{1,3})(?=[^#\s])", r"\1 ", text)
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


PLURAL_KEYS = {"zero", "one", "two", "few", "many", "other"}
RUSSIAN_PLURAL_ADDITIONS = {"one", "few", "many", "other"}
GENDER_KEYS = {"male", "female", "neuter", "epicene", "other"}

# These calls implement grammar, not gameplay data; translations may express
# the same grammar in prose. Retained calls are still checked for arity.
GRAMMAR_ARITY = dict.fromkeys((
    "CAPITALIZE", "GENDER", "PROPER", "THE", "INDEFINITE", "SUBJECT", "OBJECT",
    "DAT-OBJ", "GENITIVE", "POSS-ADJ", "POSS-PRONOUN", "REFLEXIVE", "COUNTER",
    "CONJUGATE-BE", "CONJUGATE-HAVE", "MAKEPLURAL",
), 1) | {"CONJUGATE-BASIC": 3, "MANY": 2}
ENGLISH_ONLY = {"THE", "INDEFINITE", "MAKEPLURAL", "MANY"}

# Content formatters index these positional arguments directly. LOC alone
# forwards arbitrary named arguments to another localization message.
FIXED_ARITY = dict.fromkeys((
    "PRESSURE", "POWERWATTS", "POWERJOULES", "ENERGYWATTHOURS", "LOC",
    "SANDE_THRESHOLD", "ESCAPE", "ESCAPE-PARAM",
), 1) | dict.fromkeys(("TOSTRING", "NATURALFIXED", "NATURALPERCENT"), 2)
FUNCTION_ARITY = GRAMMAR_ARITY | FIXED_ARITY
FORMATTING_FUNCTIONS = {
    "ATTRIB", "DATETIME", "NUMBER", "PLAYTIME", "UNITS",
}

# Keep the dynamic family explicit so a typo is not mistaken for a formatter.
ION_FUNCTIONS = {"ION-" + suffix for suffix in (
    "NUMBER-BASE", "NUMBER-MOD", "ADJECTIVE", "SUBJECT", "WHO", "MUST", "THING",
    "JOB", "WHO-GENERAL", "PLURAL", "REQUIRE", "SEVERITY", "ALLERGY", "FEELING",
    "CONCEPT", "FOOD", "DRINK", "CHANGE", "WHO-RANDOM", "AREA", "PART", "OBJECT",
    "HARM-PROTECT", "VERB", "DEPARTMENT",
)}


@dataclass
class Branch:
    selectors: tuple["Select", ...]
    formatters: set[str]
    random_calls: Counter[str]


@dataclass(frozen=True)
class Select:
    expression: str
    kind: str
    argument: str | None
    variants: dict[str, Branch]
    default: str


@dataclass
class PatternContract:
    variables: set[str]
    formatters: set[str]
    random_calls: Counter[str]
    selectors: tuple[Select, ...]
    references: set[str]
    blank_or_references: bool


def ast_nodes(node):
    if isinstance(node, ast.BaseNode):
        yield node
        for value in vars(node).values():
            yield from ast_nodes(value)
    elif isinstance(node, list):
        for value in node:
            yield from ast_nodes(value)


def variable_name(node):
    if isinstance(node, ast.VariableReference):
        return node.id.name
    if isinstance(node, ast.StringLiteral) and node.value.startswith("__linguini_var_"):
        return node.value.removeprefix("__linguini_var_")
    return None


def expression_signature(node):
    var = variable_name(node)
    if var is not None:
        return "$" + var
    if isinstance(node, ast.Placeable):
        return expression_signature(node.expression)
    if isinstance(node, ast.StringLiteral):
        return json.dumps(node.parse()["value"], ensure_ascii=False)
    if isinstance(node, ast.NumberLiteral):
        return node.value
    if isinstance(node, (ast.MessageReference, ast.TermReference, ast.FunctionReference)):
        name = node.id.name
        if isinstance(node, ast.TermReference):
            name = "-" + name
        if getattr(node, "attribute", None) is not None:
            name += "." + node.attribute.name
        if (args := getattr(node, "arguments", None)) is not None:
            parts = [expression_signature(value) for value in args.positional]
            parts += sorted(f"{arg.name.name}: {expression_signature(arg.value)}" for arg in args.named)
            name += "(" + ", ".join(parts) + ")"
        return name
    # Future AST expressions should still produce a stable comparable value.
    return str(node)


def variant_key(node):
    if isinstance(node, ast.Identifier):
        return node.name
    # Fluent numeric variants compare by number, independent of precision.
    return str(node.parse()["value"])


def select_contracts(node):
    if isinstance(node, ast.SelectExpression):
        selector = node.selector
        keys = [variant_key(v.key) for v in node.variants]
        default = next(key for key, variant in zip(keys, node.variants) if variant.default)
        kind, arg = "", None
        var = variable_name(selector)
        if var is not None:
            arg = var
            # A sentinel such as [1] also makes the select numeric. “else” is
            # an existing upstream spelling of the numeric default.
            if all(isinstance(v.key, ast.NumberLiteral) or key in PLURAL_KEYS | {default}
                   for key, v in zip(keys, node.variants)) and (
                       default in PLURAL_KEYS or
                       any(key in PLURAL_KEYS or isinstance(v.key, ast.NumberLiteral)
                           for key, v in zip(keys, node.variants))):
                kind = "plural"
        elif isinstance(selector, ast.FunctionReference) and len(selector.arguments.positional) == 1:
            if selector.id.name in {"GENDER", "PROPER"}:
                kind = selector.id.name
                arg = variable_name(selector.arguments.positional[0])
        yield Select(expression_signature(selector), kind, arg,
                     {key: branch_contract(v.value) for key, v in zip(keys, node.variants)}, default)
    elif isinstance(node, ast.BaseNode):
        for value in vars(node).values():
            yield from select_contracts(value)
    elif isinstance(node, list):
        for value in node:
            yield from select_contracts(value)


def direct_formatters(node):
    if isinstance(node, ast.SelectExpression):
        # The selector itself is compared by expression_signature. Its
        # variant body will be compared against the corresponding branch.
        return
    if isinstance(node, ast.FunctionReference) and node.id.name not in GRAMMAR_ARITY:
        yield node
    if isinstance(node, ast.BaseNode):
        for value in vars(node).values():
            yield from direct_formatters(value)
    elif isinstance(node, list):
        for value in node:
            yield from direct_formatters(value)


def branch_contract(value):
    formatters, random_calls = set(), Counter()
    for node in direct_formatters(value):
        signature = expression_signature(node)
        if node.id.name in ION_FUNCTIONS:
            random_calls[signature] += 1
        else:
            formatters.add(signature)
    return Branch(tuple(select_contracts(value)), formatters, random_calls)


def compare_selectors(en, ru, source_vars, field, context=""):
    """Match selectors in any text order, but preserve their nesting and branches."""
    remaining = list(ru)
    issues = []
    for src in en:
        candidates = [(i, tgt) for i, tgt in enumerate(remaining) if src.expression == tgt.expression]
        if not candidates:
            # English-only definite-article choice may be removed in Russian.
            if src.kind != "PROPER" or any(branch.selectors or branch.formatters or branch.random_calls
                                            for branch in src.variants.values()):
                issues.append(f"{context}missing selector {src.expression}")
            continue

        def differences(tgt):
            src_keys, tgt_keys = set(src.variants), set(tgt.variants)
            missing, extra = src_keys - tgt_keys, tgt_keys - src_keys
            if src.kind == tgt.kind == "plural":
                extra -= RUSSIAN_PLURAL_ADDITIONS
            out = []
            if missing or extra or src.default != tgt.default:
                out.append(f"{context}{src.expression}: missing {sorted(missing)}, unexpected {sorted(extra)}, "
                           f"default EN={src.default}, RU={tgt.default}")
            for key, tgt_branch in tgt.variants.items():
                if key in src.variants or key not in extra:
                    src_branch = src.variants.get(key, src.variants[src.default])
                    label = f"{context}{src.expression}[{key}]"
                    if (src_branch.formatters != tgt_branch.formatters
                            or src_branch.random_calls != tgt_branch.random_calls):
                        out.append(f"{label}: function calls differ, "
                                   f"EN={sorted(src_branch.formatters | src_branch.random_calls.keys())}, "
                                   f"RU={sorted(tgt_branch.formatters | tgt_branch.random_calls.keys())}")
                    out += compare_selectors(src_branch.selectors, tgt_branch.selectors,
                                             source_vars, field, f"{label} / ")
            return out

        index, delta = min(((i, differences(tgt)) for i, tgt in candidates), key=lambda x: len(x[1]))
        remaining.pop(index)
        issues += delta

    for tgt in remaining:
        # A translator may introduce agreement with a known source variable,
        # but not a new game-state selector or a new explicit numeric case.
        keys = set(tgt.variants)
        grammatical = tgt.argument in source_vars and (
            (tgt.kind == "plural" and keys <= PLURAL_KEYS)
            or (tgt.kind == "GENDER" and keys <= GENDER_KEYS))
        # MobState is a C# enum serialized to lowercase by the pinned engine.
        mob_state = (field == "entity-condition-guidebook-mob-state-condition" and
                     tgt.expression == "$state" and tgt.default == "other" and
                     keys == {"alive", "critical", "dead", "other"})
        if not (grammatical or mob_state):
            issues.append(f"{context}unexpected selector {tgt.expression} with variants {sorted(keys)}")
        for key, branch in tgt.variants.items():
            issues += compare_selectors((), branch.selectors, source_vars, field,
                                        f"{context}{tgt.expression}[{key}] / ")
    return issues


def pattern_contract(value, field, english, errors):
    variables, formatters, random_calls = set(), set(), Counter()
    references = set()
    for node in ast_nodes(value):
        if (var := variable_name(node)) is not None:
            variables.add(var)
        if isinstance(node, (ast.MessageReference, ast.TermReference)):
            reference = ("-" if isinstance(node, ast.TermReference) else "") + node.id.name
            if node.attribute is not None:
                reference += "." + node.attribute.name
            references.add(reference)
        if isinstance(node, ast.SelectExpression):
            keys = [variant_key(v.key) for v in node.variants]
            for key, count in Counter(keys).items():
                if count > 1:
                    errors.append(f"{field}: duplicate selector variant [{key}]")
        if not isinstance(node, ast.FunctionReference):
            continue
        name = node.id.name
        call = expression_signature(node)
        arity = len(node.arguments.positional)
        named = [arg.name.name for arg in node.arguments.named]
        if len(set(named)) != len(named):
            errors.append(f"{field}: duplicate named argument in {call}")
        if name in ENGLISH_ONLY and not english:
            errors.append(f"{field}: English-only grammar function {call}")
        if name in FUNCTION_ARITY:
            expected = FUNCTION_ARITY[name]
            if arity != expected:
                errors.append(f"{field}: expected {expected} positional argument(s) for {call}")
            if named and name != "LOC":
                errors.append(f"{field}: unexpected named argument(s) in {call}")
        elif name in ION_FUNCTIONS:
            if arity != 1 or named:
                errors.append(f"{field}: expected one positional argument for {call}")
        elif name not in FORMATTING_FUNCTIONS:
            errors.append(f"{field}: unknown Fluent function {call}")
        if name in ION_FUNCTIONS:
            random_calls[call] += 1
        elif name not in GRAMMAR_ARITY:
            formatters.add(call)
    blank_or_references = all(
        (isinstance(element, ast.TextElement) and not element.value.strip())
        or (isinstance(element, ast.Placeable) and (
            (isinstance(element.expression, ast.StringLiteral)
             and not element.expression.parse()["value"].strip())
            or isinstance(element.expression, ast.MessageReference)
            or (isinstance(element.expression, ast.TermReference)
                and element.expression.arguments is None)
        ))
        for element in value.elements
    )
    return PatternContract(variables, formatters, random_calls, tuple(select_contracts(value)),
                           references, blank_or_references)


def nonblank_display_fields(contracts):
    """Exclude whitespace and references that resolve entirely to whitespace."""
    dependents = defaultdict(list)
    remaining = {}
    ready = deque()
    for field, contract in contracts.items():
        if not contract.blank_or_references:
            continue
        if not contract.references:
            ready.append(field)
            continue
        remaining[field] = len(contract.references)
        for reference in contract.references:
            dependents[reference].append(field)

    blank = set()
    while ready:
        field = ready.popleft()
        blank.add(field)
        for dependent in dependents.get(field, ()):
            remaining[dependent] -= 1
            if remaining[dependent] == 0:
                ready.append(dependent)
    return contracts.keys() - blank


def catalog(root, *, english=False, logical_prefix=Path()):
    parser = FluentParser(with_spans=False)
    entries, duplicates, syntax, contracts, calls = {}, [], [], {}, []
    for path in sorted(root.rglob("*.ftl")):
        if not path.is_file():
            continue
        rel = logical_prefix / path.relative_to(root)
        for node in parsed_entries(parser, path.read_text(encoding="utf-8-sig"), english=english):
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
                contracts[field] = pattern_contract(value, f"{rel}: {field}", english, calls)
    return entries, duplicates, syntax, contracts, calls


def field_names(entries):
    return {f"{key}.{attr}" if attr else key for key, (_, attrs) in entries.items() for attr in attrs}


def missing_references(contracts, available_fields):
    return {(field, reference)
            for field, contract in contracts.items()
            for reference in contract.references - available_fields}


def reference_cycle(contracts):
    graph = {field: sorted(contract.references & contracts.keys())
             for field, contract in sorted(contracts.items()) if contract.references}
    try:
        TopologicalSorter(graph).prepare()
    except CycleError as error:
        return [" -> ".join(error.args[1])]
    return []


def reference_label(entries, edge):
    field, reference = edge
    key = field.split(".", 1)[0]
    return f"{entries[key][0].as_posix()}: {field} -> {reference}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--engine-root", type=Path, help="Pinned engine Resources/Locale/en-US directory")
    parser.add_argument("--require-complete", action="store_true", help="Fail if any English field lacks Russian")
    parser.add_argument("--missing-report", type=Path, help="Write all missing Russian fields to a UTF-8 text file")
    parser.add_argument("--require-prototype-names", action="store_true",
                        help="Fail if a concrete entity lacks a Russian display name, including YAML-backed names")
    parser.add_argument("--require-prototype-descriptions", action="store_true",
                        help="Fail if a concrete entity lacks a Russian description present in English")
    parser.add_argument("--prototype-name-report", type=Path,
                        help="Write prototype IDs and Fluent keys without a Russian display name")
    args = parser.parse_args()
    base = args.root / "Resources" / "Locale"
    for name in ("en-US", "ru-RU"):
        if not (base / name).is_dir():
            parser.error(f"Required locale directory not found: {base / name}")

    source, en_duplicates, en_syntax, en_contracts, en_calls = catalog(base / "en-US", english=True)
    target, ru_duplicates, ru_syntax, ru_contracts, ru_calls = catalog(base / "ru-RU")
    content_fields = field_names(source)
    engine_root = args.engine_root or args.root / "RobustToolbox" / "Resources" / "Locale" / "en-US"
    engine_fields = set()
    if not engine_root.is_dir() and (args.engine_root or (base / "ru-RU" / "_Engine").is_dir()):
        parser.error("Engine locale overrides require the pinned RobustToolbox submodule or --engine-root")
    if engine_root.is_dir():
        engine, engine_duplicates, engine_syntax, engine_contracts, engine_calls = catalog(
            engine_root, english=True, logical_prefix=Path("_Engine"))
        engine_fields = field_names(engine)
        collisions = sorted(source.keys() & engine.keys())
        en_duplicates += engine_duplicates + [f"{key} in content and engine" for key in collisions]
        en_syntax += engine_syntax
        source |= engine
        en_contracts |= engine_contracts
        en_calls += engine_calls
    en_fields, ru_fields = field_names(source), field_names(target)
    if engine_fields:
        print(f"Content coverage: {len(content_fields & ru_fields)}/{len(content_fields)}")
        print(f"Engine coverage: {len(engine_fields & ru_fields)}/{len(engine_fields)}")
    missing = sorted(en_fields - ru_fields)
    en_references = missing_references(en_contracts, en_fields)
    # Fluent resolves references inside the current language bundle.
    ru_references = missing_references(ru_contracts, ru_fields)
    ru_cycles = reference_cycle(ru_contracts)
    baseline = args.root / "Tools" / "localize" / "legacy-english-references.txt"
    baseline_labels = set()
    if baseline.is_file():
        baseline_labels = {line for line in baseline.read_text(encoding="utf-8").splitlines()
                           if line and not line.startswith("#")}
    inherited = {edge for edge in en_references if reference_label(source, edge) in baseline_labels}
    en_reference_errors = sorted(reference_label(source, edge) for edge in en_references - inherited)
    ru_reference_errors = sorted(reference_label(target, edge) for edge in ru_references - inherited)
    inherited_en = sorted(reference_label(source, edge) for edge in inherited)
    inherited_ru = sorted(reference_label(target, edge) for edge in ru_references & inherited)
    # YAML fallback is a source for entity display fields, not a Fluent
    # message. Do not let it satisfy a reference from another FTL pattern.
    ru_only = ru_fields - en_fields
    yaml_backed = set()
    prototype_names, prototype_descriptions = {}, {}
    prototype_root = args.root / "Resources" / "Prototypes"
    check_names = args.require_prototype_names or args.prototype_name_report
    check_prototypes = check_names or args.require_prototype_descriptions
    if check_prototypes and not prototype_root.is_dir():
        parser.error(f"Required prototype directory not found: {prototype_root}")
    try:
        if ru_only or check_prototypes:
            all_sources = entity_locale_sources(prototype_root)
            yaml_backed = ru_only & yaml_entity_fields(all_sources)
            if check_prototypes:
                entity_sources = {key: values for key, values in all_sources.items() if not values["abstract"]}
                english_display = nonblank_display_fields(en_contracts)
                russian_display = nonblank_display_fields(ru_contracts)
                if check_names:
                    prototype_names = missing_entity_field(entity_sources, english_display, russian_display, "name")
                if args.require_prototype_descriptions:
                    prototype_descriptions = missing_entity_field(
                        entity_sources, english_display, russian_display, "description")
    except (OSError, ValueError, YAMLError) as error:
        parser.error(f"Cannot index entity localization sources: {error}")
    stale = sorted(ru_only - yaml_backed)
    yaml_variables = [f"{field}: YAML source supplies no variables"
                      for field in sorted(yaml_backed) if ru_contracts[field].variables]
    wrong_paths = [f"{key}: EN={source[key][0].as_posix()}, RU={target[key][0].as_posix()}"
                   for key in sorted(source.keys() & target.keys()) if source[key][0] != target[key][0]]
    wrong_vars, wrong_calls, wrong_selectors = [], [], []
    for field in sorted(en_fields & ru_fields):
        en, ru = en_contracts[field], ru_contracts[field]
        if en.variables != ru.variables:
            wrong_vars.append(f"{field}: EN={sorted(en.variables)}, RU={sorted(ru.variables)}")
        if en.formatters != ru.formatters or en.random_calls != ru.random_calls:
            wrong_calls.append(f"{field}: EN={sorted(en.formatters | en.random_calls.keys())}, "
                               f"RU={sorted(ru.formatters | ru.random_calls.keys())}"
                               + (f"; ION counts EN={dict(en.random_calls)}, RU={dict(ru.random_calls)}"
                                  if en.random_calls != ru.random_calls else ""))
        wrong_selectors.extend(f"{field}: {issue}"
                               for issue in compare_selectors(en.selectors, ru.selectors, en.variables, field))
    if args.prototype_name_report:
        args.prototype_name_report.write_text(
            "".join(f"{entity_id}\t{key}\n" for entity_id, key in sorted(prototype_names.items())),
            encoding="utf-8",
        )
    for enabled, label, gaps in (
        (check_names, "name", prototype_names),
        (args.require_prototype_descriptions, "description", prototype_descriptions),
    ):
        if enabled:
            print(f"Entity prototypes without a Russian {label}: {len(gaps)}")
            for entity_id, key in sorted(gaps.items())[:30]:
                print(f"  {entity_id}: {key}")
    if args.missing_report:
        args.missing_report.write_text("".join(f"{key}\n" for key in missing), encoding="utf-8")
    print(f"Coverage: {len(en_fields & ru_fields)}/{len(en_fields)} fields; missing: {len(missing)}")
    print(f"Russian fields backed by entity YAML: {len(yaml_backed)}")
    if en_syntax:
        print(f"Warning: {len(en_syntax)} syntax diagnostics in the English source; coverage excludes unparsed source entries.")
    for name, items in (("Duplicate English", en_duplicates), ("Duplicate Russian", ru_duplicates),
                        ("Russian syntax", ru_syntax), ("Unexpected Russian", stale),
                        ("Variable mismatches", wrong_vars + yaml_variables), ("File path mismatches", wrong_paths),
                        ("English call errors", en_calls), ("Russian call errors", ru_calls),
                        ("English reference errors", en_reference_errors),
                        ("Russian reference errors", ru_reference_errors),
                        ("Russian reference cycles", ru_cycles),
                        ("Inherited English reference warnings", inherited_en),
                        ("Russian copies of inherited English reference warnings", inherited_ru),
                        ("Function mismatches", wrong_calls), ("Selector mismatches", wrong_selectors)):
        print(f"{name}: {len(items)}")
        for item in items[:30]:
            print(f"  {item}")
    return int(bool(en_duplicates or ru_duplicates or ru_syntax or stale or wrong_vars
                    or yaml_variables or wrong_paths or en_calls or ru_calls or wrong_calls or wrong_selectors
                    or en_reference_errors or ru_reference_errors or ru_cycles
                    or (args.require_complete and (missing or en_syntax))
                    or (args.require_prototype_names and prototype_names) or prototype_descriptions))


if __name__ == "__main__":
    sys.exit(main())
