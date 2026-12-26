#!/usr/bin/env python3
"""
A NEW course's Curriculum connections start folded into a box, and a course
that is already there stays as it is (#1070, ruling 138).

Driven through the REAL wizard (`setup_course.setup_course`) in-process, as
test_setup_school_terms.py does. The ready-made pages and the starting pages
are kept in one form, listed in full, and the install turns them; the rule and
its cases are `contracts/shared-rules.json` -> `curriculumRules.connectionForms`
(`setting`, `turnCases`). Pure Python, no Docker.
"""
import builtins
import contextlib
import importlib.util
import io
import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import contracts  # noqa: E402
import setup_course  # noqa: E402
import toolchain_paths  # noqa: E402

REPO = HERE.parent
# The code the wizard offers itself, so Return accepts it.
CODE = "ICS3U"
HEADING = "## Curriculum connection"
BOX = "> [!INFO]- Curriculum connection"
MOST_PROMPTS = 200


def setUpModule():
    if (REPO / "contracts").is_dir():
        toolchain_paths.CONTRACTS_DIR = REPO / "contracts"
    contracts.reset_cache()


def forms() -> dict:
    return contracts.section("shared-rules", "curriculumRules", "connectionForms")


class SetUpACourseTests(unittest.TestCase):
    def run_setup(self, saved, pages=None):
        """The wizard, no to the Example Course and Return after that. Returns the
        settings written and every page of the course by its path."""
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-folded-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        course = temporary / "courses" / CODE
        course.mkdir(parents=True)
        config_path = course / "course_config.json"
        if saved is not None:
            config_path.write_text(json.dumps(saved), encoding="utf-8")
        for name, text in (pages or {}).items():
            (course / name).parent.mkdir(parents=True, exist_ok=True)
            (course / name).write_text(text, encoding="utf-8")

        originals = (toolchain_paths.COURSES_DIR, toolchain_paths.QUARTZ_DIR,
                     builtins.input, setup_course.getch)
        prompts = []

        def answer(prompt=""):
            prompts.append(str(prompt))
            if len(prompts) > MOST_PROMPTS:
                raise RuntimeError("the wizard kept asking; it is looping")
            return "n" if len(prompts) == 1 else ""

        toolchain_paths.COURSES_DIR = temporary / "courses"
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = lambda: "ENTER"
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                setup_course.setup_course(no_backup=True)
        finally:
            (toolchain_paths.COURSES_DIR, toolchain_paths.QUARTZ_DIR,
             builtins.input, setup_course.getch) = originals
        written = {}
        for page in sorted(course.rglob("*.md")):
            written[page.relative_to(course).as_posix()] = page.read_text(encoding="utf-8")
        return json.loads(config_path.read_text(encoding="utf-8")), written

    def answers(self, **more) -> dict:
        """The settings either app's new-course window writes before setup runs."""
        return {"course_code": CODE, "course_name": "Computer Science", "num_sections": 1,
                "section_numbers": [1], "prepopulate_example_content": True,
                "include_curriculum_pages": True, **more}

    def in_each_form(self, pages: dict) -> tuple:
        """How many pages carry the heading, and how many the box."""
        headings = boxes = 0
        for text in pages.values():
            lines = text.split("\n")
            headings += HEADING in lines
            boxes += BOX in lines
        return headings, boxes

    def assert_folded(self, settings: dict, pages: dict, at_least: int):
        self.assertEqual(settings.get(forms()["setting"]["key"]), "folded")
        headings, boxes = self.in_each_form(pages)
        self.assertEqual(headings, 0)
        self.assertGreaterEqual(boxes, at_least)

    def test_the_settings_a_window_wrote_first_are_still_a_new_course(self):
        settings, pages = self.run_setup(self.answers())
        self.assert_folded(settings, pages, 20)

    def test_a_course_made_in_the_terminal_with_no_settings_is_new(self):
        settings, pages = self.run_setup(None)
        self.assertEqual(settings.get(forms()["setting"]["key"]), "folded")
        self.assertEqual(self.in_each_form(pages)[0], 0)

    def test_a_new_course_with_starting_pages_only_has_folded_templates(self):
        settings, pages = self.run_setup(
            self.answers(prepopulate_example_content=False, use_skeleton=True))
        self.assert_folded(settings, pages, 5)
        templates = [text for name, text in pages.items()
                     if name.endswith("_DUPLICATE ME.md") and BOX in text]
        self.assertTrue(templates)
        for text in templates:
            self.assertIn("\n> ![[A1.1]]\n", text)

    def test_a_course_already_there_stays_as_it_is(self):
        mine = {"Tasks/My Own Task.md": f"---\ntitle: My Own Task\n---\n{HEADING}\n\n![[A1.1]]\n"}
        settings, pages = self.run_setup(self.answers(), mine)
        self.assertNotIn(forms()["setting"]["key"], settings)
        self.assertEqual(pages["Tasks/My Own Task.md"], mine["Tasks/My Own Task.md"])
        headings, boxes = self.in_each_form(pages)
        self.assertGreater(headings, 20)
        self.assertEqual(boxes, 0)

    def test_a_page_in_a_hidden_folder_does_not_make_a_course_an_existing_one(self):
        settings, pages = self.run_setup(
            self.answers(), {".obsidian/plugins/x/README.md": "A plugin's own words.\n"})
        self.assert_folded(settings, pages, 20)

    def test_a_course_that_names_its_form_gets_its_missing_pages_in_it(self):
        mine = {"Tasks/My Own Task.md": "Words.\n"}
        key = forms()["setting"]["key"]
        settings, pages = self.run_setup(self.answers(**{key: "folded"}), mine)
        self.assert_folded(settings, pages, 20)
        settings, pages = self.run_setup(self.answers(**{key: "listed"}))
        self.assertEqual(settings[key], "listed")
        self.assertEqual(self.in_each_form(pages)[1], 0)

    def test_a_new_course_without_its_curriculum_has_no_part_of_a_box(self):
        _, pages = self.run_setup(self.answers(include_curriculum_pages=False))
        self.assertEqual(self.in_each_form(pages), (0, 0))


class TurningAPageTests(unittest.TestCase):
    def test_every_turn_case(self):
        for case in forms()["turnCases"]:
            with self.subTest(case=case["name"]):
                turned = setup_course.fold_curriculum_connections(case["text"])
                self.assertEqual(turned, case["folded"])
                self.assertEqual(setup_course.fold_curriculum_connections(turned), turned)

    def test_every_shipped_connection_is_turned(self):
        connections = 0
        for kind in ("example_content", "skeletons"):
            for page in sorted((REPO / "support" / kind).rglob("*.md")):
                text = page.read_text(encoding="utf-8")
                turned = setup_course.fold_curriculum_connections(text)
                connections += turned.split("\n").count(BOX)
                self.assertNotIn(HEADING, turned.split("\n"), page)
        self.assertGreater(connections, 2900)


class TheLintTests(unittest.TestCase):
    """A shipped page whose connection the install could not turn is refused."""

    def lint(self, name="lint_payload"):
        path = REPO / ".claude" / "skills" / "example-content" / f"{name}.py"
        if not path.is_file():
            self.skipTest("the example-content linter is not in this copy")
        spec = importlib.util.spec_from_file_location(f"{name}_for_1070", path)
        module = importlib.util.module_from_spec(spec)
        sys.path.insert(0, str(path.parent))
        self.addCleanup(sys.path.remove, str(path.parent))
        spec.loader.exec_module(module)
        return module

    def test_the_one_form_passes_and_others_do_not(self):
        refuses = self.lint().connection_the_install_cannot_fold
        good = f"%%curriculum-start%%\n{HEADING}\n\n![[A1.1]]\n%%curriculum-end%%\n"
        self.assertFalse(refuses(good))
        self.assertFalse(refuses("%%curriculum-start%%\n## In the Ministry's words\n\n![[A1.1]]\n%%curriculum-end%%\n"))
        self.assertTrue(refuses(good.replace(HEADING, "### Curriculum connection")))
        self.assertTrue(refuses(good.replace(HEADING, "## Curriculum Connections")))
        self.assertTrue(refuses(good.replace(HEADING, "Words first.\n\n" + HEADING)))
        self.assertTrue(refuses(f"{HEADING}\n\n![[A1.1]]\n"))
        self.assertTrue(refuses(good.replace(HEADING, BOX)))

    def test_a_start_marker_with_no_end_is_refused_in_a_skeleton(self):
        lint = self.lint("lint_skeletons")
        with tempfile.TemporaryDirectory() as temporary:
            skeletons = Path(temporary)
            shutil.copytree(REPO / "support" / "skeletons" / "general", skeletons / "general")
            lint.SKELETONS = skeletons
            template = skeletons / "general" / "shared" / "Concepts" / "_DUPLICATE ME.md"
            text = template.read_text(encoding="utf-8")
            self.assertEqual(lint.check("general"), [])
            template.write_text(text.replace("%%curriculum-end%%\n", ""), encoding="utf-8")
            problems = lint.check("general")
        self.assertTrue([line for line in problems if "unbalanced curriculum markers" in line], problems)


if __name__ == "__main__":
    unittest.main()
