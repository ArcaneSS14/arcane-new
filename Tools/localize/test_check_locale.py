"""Regression tests for the locale validator's command-line entry point."""

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


VALIDATOR = Path(__file__).with_name("check_locale.py")


class CheckLocaleTest(unittest.TestCase):
    def check_locale(self, en, ru, *, en_file="sample.ftl", ru_file="sample.ftl",
                     engine=None, engine_ru=None, require_complete=True, reference_baseline=None,
                     prototypes=None, require_prototype_names=False, require_prototype_descriptions=False):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            base = root / "Resources" / "Locale"
            for locale, name, text in (("en-US", en_file, en), ("ru-RU", ru_file, ru)):
                path = base / locale / name
                path.parent.mkdir(parents=True)
                path.write_text(text, encoding="utf-8")
            cmd = [sys.executable, str(VALIDATOR), "--root", str(root)]
            if engine is not None:
                engine_root = root / "engine"
                engine_root.mkdir()
                (engine_root / "command.ftl").write_text(engine, encoding="utf-8")
                cmd += ["--engine-root", str(engine_root)]
            if engine_ru is not None:
                path = base / "ru-RU" / "_Engine" / "command.ftl"
                path.parent.mkdir()
                path.write_text(engine_ru, encoding="utf-8")
            if reference_baseline is not None:
                baseline = root / "Tools" / "localize" / "legacy-english-references.txt"
                baseline.parent.mkdir(parents=True)
                baseline.write_text(reference_baseline, encoding="utf-8")
            for name, text in (prototypes or {}).items():
                path = root / "Resources" / "Prototypes" / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(text, encoding="utf-8")
            if require_prototype_names:
                cmd.append("--require-prototype-names")
            if require_prototype_descriptions:
                cmd.append("--require-prototype-descriptions")
            if require_complete:
                cmd.append("--require-complete")
            result = subprocess.run(cmd, capture_output=True, text=True)
            return result.returncode, result.stdout + result.stderr

    def test_yaml_fields_accept_variants_inheritance_and_partial_overrides(self):
        prototypes = {
            "entities.yml": """- type: entity
  id: BaseFixture
  abstract: true
  name: Fixture
  description: Default description
- type: entity
  parent: !type:CreateVariants
    sequences: [[BaseFixture], [BaseFixture]]
  id: !type:CreateVariants
    values: [Fixture, FixtureAlt]
  localizationId: !type:CreateVariants
    values: [ent-Fixture, fixture-custom-id]
""",
            "_Arcane/Partials/entities.yml": """- type: entity
  id: FixtureAlt
  suffix: Alternate
""",
        }
        status, output = self.check_locale("", """ent-Fixture = Предмет
    .desc = Описание
fixture-custom-id = Другой предмет
    .desc = Другое описание
    .suffix = Вариант
""", prototypes=prototypes)
        self.assertEqual(status, 0, output)
        self.assertIn("Russian fields backed by entity YAML: 5", output)

    def test_yaml_does_not_hide_typo_missing_field_or_wrong_kind(self):
        prototypes = {
            "entities.yml": """- type: entity
  id: Fixture
  localizationId: fixture-display
  name: Fixture
  description: Removed description
- type: construction
  id: Unrelated
  name: Not an entity
""",
            "_Arcane/Partials/entities.yml": """- type: entity
  id: Fixture
  description: !Remove
""",
        }
        status, output = self.check_locale("", """ent-Fixture = Неверный ключ
fixture-display = Предмет
    .desc = Неверное описание
    .gender = masculine
ent-Unrelated = Не сущность
ordinary-ui-typo = Опечатка
""", prototypes=prototypes)
        self.assertNotEqual(status, 0, output)
        self.assertIn("Unexpected Russian: 5", output)
        self.assertIn("fixture-display.desc", output)

    def test_yaml_fields_are_not_fluent_references_or_variable_sources(self):
        status, output = self.check_locale(
            "message = { ent-Fixture }",
            "message = Сообщение\nent-Fixture = { $name }",
            prototypes={"entities.yml": "- type: entity\n  id: Fixture\n  name: Fixture\n"})
        self.assertNotEqual(status, 0, output)
        self.assertIn("message -> ent-Fixture", output)
        self.assertIn("ent-Fixture: YAML source supplies no variables", output)

    def test_plural_extensions_and_removing_the(self):
        en = """notice = { $count ->
    [one] { THE($target) } counted once
   *[other] { THE($target) } counted { $count } times
    }"""
        ru = """notice = { $count ->
    [one] { $target } учтён { $count } раз
    [few] { $target } учтён { $count } раза
    [many] { $target } учтён { $count } раз
   *[other] { $target } учтён { $count } раза
    }"""
        status, output = self.check_locale(en, ru)
        self.assertEqual(status, 0, output)

    def test_lost_selector_is_not_hidden_by_unchanged_variables(self):
        en = """notice = { $count ->
    [one] one item
   *[other] { $count } items
    }"""
        status, output = self.check_locale(en, "notice = Предметы: { $count }")
        self.assertNotEqual(status, 0)
        self.assertIn("missing selector $count", output)

    def test_moved_nested_selector(self):
        en = """notice = { $enabled ->
    [true] { $level ->
        [basic] Basic
       *[other] Advanced
        }
   *[false] Disabled
    }"""
        ru = """notice = { $enabled ->
    [true] Включено
   *[false] { $level ->
        [basic] Базовый
       *[other] Дополнительный
        }
    }"""
        status, output = self.check_locale(en, ru)
        self.assertNotEqual(status, 0)
        self.assertIn("$enabled[true] / missing selector $level", output)

    def test_explicit_numeric_variant_and_default_are_canonical(self):
        en = """notice = { $count ->
    [0] None
    [one] One
   *[other] { $count } left
    }"""
        ru = """notice = { $count ->
    [one] Один
   *[few] Осталось { $count }
    [other] Осталось { $count }
    }"""
        status, output = self.check_locale(en, ru)
        self.assertNotEqual(status, 0)
        self.assertIn("missing ['0.0']", output)
        self.assertIn("default EN=other, RU=few", output)

    def test_file_placement_and_engine_prefix(self):
        status, output = self.check_locale("notice = Hello", "notice = Привет",
                                           en_file="moved/sample.ftl")
        self.assertNotEqual(status, 0)
        self.assertIn("EN=moved/sample.ftl, RU=sample.ftl", output)
        status, output = self.check_locale("", "command = Команда", ru_file="_Engine/command.ftl",
                                           engine="command = Command")
        self.assertEqual(status, 0, output)

    def test_strict_check_detects_missing_engine_catalog(self):
        status, output = self.check_locale("notice = Hello", "notice = Привет",
                                           engine="command = Command")
        self.assertNotEqual(status, 0)
        self.assertIn("Engine coverage: 0/1", output)

    def test_named_arguments_can_reorder_but_not_rename(self):
        en = 'notice = { LOC("inner", name: $subject, amount: 2) }'
        ru = 'notice = { LOC("inner", amount: 2, name: $subject) }'
        status, output = self.check_locale(en, ru)
        self.assertEqual(status, 0, output)
        status, output = self.check_locale(en, ru.replace("amount:", "quantity:"))
        self.assertNotEqual(status, 0)
        self.assertIn("Function mismatches: 1", output)

    def test_function_argument_order_and_arity(self):
        en = "item = { NATURALPERCENT($value, 1) }"
        status, output = self.check_locale(en, "item = { NATURALPERCENT(1, $value) }")
        self.assertNotEqual(status, 0)
        self.assertIn("Function mismatches: 1", output)
        status, output = self.check_locale(en, "item = { NATURALPERCENT($value) }")
        self.assertNotEqual(status, 0)
        self.assertIn("expected 2 positional argument(s)", output)

    def test_function_calls_cannot_switch_branches(self):
        en = """item = { $ratio ->
    [true] { NATURALPERCENT($value, 1) }
   *[false] { NATURALFIXED($value, 1) }
    }"""
        ru = """item = { $ratio ->
    [true] { NATURALFIXED($value, 1) }
   *[false] { NATURALPERCENT($value, 1) }
    }"""
        status, output = self.check_locale(en, ru)
        self.assertNotEqual(status, 0)
        self.assertIn("$ratio[true]: function calls differ", output)
        self.assertIn("$ratio[false]: function calls differ", output)

    def test_unknown_function_even_if_both_locales_use_it(self):
        message = "item = { ION-SUBJET($value) }"
        status, output = self.check_locale(message, message)
        self.assertNotEqual(status, 0)
        self.assertIn("unknown Fluent function ION-SUBJET($value)", output)

    def test_the_not_permitted_in_russian(self):
        status, output = self.check_locale("item = { THE($target) }",
                                           "item = { CAPITALIZE(THE($target)) }")
        self.assertNotEqual(status, 0)
        self.assertIn("English-only grammar function THE($target)", output)

    def test_a_variable_without_dollar_is_not_a_valid_message_reference(self):
        message = "scale = ({ $x }, { y })"
        status, output = self.check_locale(message, message)
        self.assertNotEqual(status, 0)
        self.assertIn("English reference errors: 1", output)
        self.assertIn("Russian reference errors: 1", output)
        self.assertIn("sample.ftl: scale -> y", output)
        fixed = message.replace("{ y }", "{ $y }")
        status, output = self.check_locale(fixed, fixed)
        self.assertEqual(status, 0, output)

    def test_known_english_reference_does_not_hide_new_russian_reference(self):
        en = "item = { lost }\nnotice = Notice"
        ru = "item = { lost }\nnotice = { lost }"
        status, output = self.check_locale(en, ru, reference_baseline="sample.ftl: item -> lost\n")
        self.assertNotEqual(status, 0)
        self.assertIn("English reference errors: 0", output)
        self.assertIn("Russian reference errors: 1", output)
        self.assertIn("Inherited English reference warnings: 1", output)
        self.assertIn("sample.ftl: notice -> lost", output)

    def test_valid_engine_and_term_attribute_references(self):
        item = "item = { command.title } { -label }"
        en, ru = f"{item}\n-label = Subject", f"{item}\n-label = Подлежащее"
        engine = "command = Command\n    .title = Title"
        status, output = self.check_locale(en, ru, engine=engine, engine_ru="command = Команда\n    .title = Заголовок")
        self.assertEqual(status, 0, output)
        status, output = self.check_locale(en, ru, engine=engine, require_complete=False)
        self.assertNotEqual(status, 0)
        self.assertIn("sample.ftl: item -> command.title", output)

    def test_prototype_name_coverage_includes_yaml_only_and_inherited_names(self):
        prototypes = {"entities.yml": """- type: entity
  id: Helper
  abstract: true
  name: helper
- type: entity
  id: Tool
  parent: Helper
  name: tool
  suffix: Test
- type: entity
  id: Inherited
  parent: Tool
- type: entity
  id: Custom
  localizationId: custom-item
"""}
        en = "custom-item = Custom"
        ru = """custom-item = Предмет
ent-Tool =
    .suffix = Опытный
"""
        status, output = self.check_locale(en, ru, prototypes=prototypes, require_prototype_names=True)
        self.assertNotEqual(status, 0)
        self.assertIn("Entity prototypes without a Russian name: 2", output)
        self.assertIn("Inherited: ent-Inherited", output)
        self.assertIn("Tool: ent-Tool", output)
        self.assertNotIn("Helper: ent-Helper", output)

        ru = ru.replace("ent-Tool =", "ent-Tool = Инструмент") + "ent-Inherited = { ent-Tool }"
        status, output = self.check_locale(en, ru, prototypes=prototypes, require_prototype_names=True)
        self.assertEqual(status, 0, output)
        self.assertIn("Entity prototypes without a Russian name: 0", output)

    def test_prototype_display_fields_follow_chains_to_blank_text(self):
        prototypes = {"entities.yml": "- type: entity\n  id: Fixture\n  name: Fixture\n  description: Test\n"}
        en = """-leaf = Visible
-shared = { -leaf }
label =
    .primary = { -shared }
ent-Fixture = { label.primary }
    .desc = { -shared } { label.primary }
"""
        ru = en.replace("= Visible", '= { " " }')
        kwargs = dict(prototypes=prototypes, require_prototype_names=True, require_prototype_descriptions=True)
        status, output = self.check_locale(en, ru, **kwargs)
        self.assertEqual(status, 1, output)
        self.assertIn("Entity prototypes without a Russian name: 1", output)
        self.assertIn("Entity prototypes without a Russian description: 1", output)

        status, output = self.check_locale(en, ru.replace("{ -shared }", "{ -shared } Текст"), **kwargs)
        self.assertEqual(status, 0, output)

    def test_prototype_descriptions_use_explicit_parent_reference_and_partial_fields(self):
        prototypes = {
            "entities.yml": """- type: entity
  id: BaseFixture
  abstract: true
  description: Default description
- type: entity
  id: Inherited
  parent: BaseFixture
  name: EX-12
- type: entity
  id: Own
  parent: BaseFixture
  description: An explicit override
- type: entity
  id: Cleared
  parent: BaseFixture
- type: entity
  id: FluentOnly
""",
            "_Arcane/Partials/entities.yml": """- type: entity
  id: Cleared
  description: ""
""",
        }
        en = 'ent-FluentOnly =\n    .desc = English description'
        ru = """ent-BaseFixture =
    .desc = Описание
ent-Inherited = EX-12
    .desc = { ent-BaseFixture.desc }
ent-Own =
    .desc = Другое описание
ent-FluentOnly =
    .desc = Текст
"""
        checks = dict(prototypes=prototypes, require_prototype_names=True,
                      require_prototype_descriptions=True, require_complete=False)
        status, output = self.check_locale(en, ru, **checks)
        self.assertEqual(status, 0, output)
        self.assertIn("Entity prototypes without a Russian description: 0", output)
        broken = ru.replace("Другое описание", '{ " " }').replace("    .desc = Текст", "    .suffix = Вариант")
        status, output = self.check_locale(en, broken, **checks)
        self.assertNotEqual(status, 0, output)
        self.assertIn("Entity prototypes without a Russian description: 2", output)
        self.assertIn("Own: ent-Own.desc", output)
        self.assertIn("FluentOnly: ent-FluentOnly.desc", output)

    def test_russian_references_must_resolve_without_a_cycle(self):
        en = "item = Item\nlabel = Label"
        ru = "item = { label }\nlabel = { item }"
        status, output = self.check_locale(en, ru, require_complete=False)
        self.assertNotEqual(status, 0, output)
        self.assertIn("Russian reference cycles: 1", output)

    def test_incomplete_coverage_and_english_comment_tolerance(self):
        en = "#Legacy comment\na = Hello\nb = World"
        status, output = self.check_locale(en, "a = Привет", require_complete=False)
        self.assertEqual(status, 0, output)
        self.assertIn("missing: 1", output)
        status, output = self.check_locale(en, "a = Привет")
        self.assertNotEqual(status, 0)
        status, output = self.check_locale("not-a-comment\na = Hello", "a = Привет")
        self.assertNotEqual(status, 0)
        self.assertIn("syntax diagnostics in the English source", output)


if __name__ == "__main__":
    unittest.main()
