#!/usr/bin/env python3
"""
The command-line set-up asks about Grove-specific terminology under a label
that does not name the school, and a course that answered it keeps everything
it had (GitHub #891).

`setup_course.py` asks whether a new course starts with one school's own
folder and file names. Russell removed the question on 2026-11-13 and kept it
the next day under the label "Use Grove-specific terminology" (his ruling of
2026-12-23). Measured here by driving the REAL wizard
(`setup_course.setup_course`) in-process, as test_graded_folders_rerun.py does:

- the question is asked once, in the words of `wizard.terminologySwitchLabel`;
- Return leaves a new course school-neutral and records the answer;
- yes gives a new course Grove's names, and records it;
- a re-run over a course that has the key, that school's file names and the
  colour scheme's old id keeps all three exactly, whatever is offered.

The setting keeps its older name, `use_lcs_terminology`. The old scheme id is
read from support/colour_schemes.json, never typed here. Pure Python, so
Windows' PythonToolchainTests runs it too.
"""
import builtins
import contextlib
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

COURSE_CODE = "ICS3U"
MOST_PROMPTS = 200
OLD_KEY = "use_lcs_terminology"

# A course made with the old question answered yes: its own folder and file
# names, as such a course's settings hold them.
EARLIER_SHARED_FOLDERS = [
    "Concepts", "Discussions", "Examples", "Exercises",
    "Ontario Curriculum", "College Board Curriculum", "Portfolios",
    "Recaps", "Setup", "Style", "Tasks", "Tutorials",
]
EARLIER_SHARED_FILES = ["SIC Drop-In Sessions.md", "Grove Time.md", "Learning Goals.md"]


def old_grove_id():
    schemes = json.loads((HERE.parent / "support" / "colour_schemes.json").read_text(encoding="utf-8"))
    for scheme in schemes:
        if scheme.get("listed", True) is False and scheme.get("sameAs") == "grove-colours":
            return scheme["id"]
    raise AssertionError("the scheme list holds no unlisted twin of grove-colours")


class SetupAsksAboutGroveTerminology(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        repo_contracts = HERE.parent / "contracts"
        if repo_contracts.is_dir():
            toolchain_paths.CONTRACTS_DIR = repo_contracts
        contracts.reset_cache()

    def run_setup(self, saved, terminology=""):
        """Run the wizard: `terminology` at that question, no to ready-made
        pages (they name their own files, so the question is not asked with
        them), Return at every other prompt. Returns (file, prompts,
        everything printed)."""
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-terms-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        courses = temporary / "courses"
        course = courses / COURSE_CODE
        course.mkdir(parents=True)
        config_path = course / "course_config.json"
        if saved is not None:
            config_path.write_text(json.dumps(saved), encoding="utf-8")

        original_courses = toolchain_paths.COURSES_DIR
        original_quartz = toolchain_paths.QUARTZ_DIR
        original_input = builtins.input
        original_getch = setup_course.getch
        prompts = []

        def answer(prompt=""):
            prompts.append(str(prompt))
            if len(prompts) > MOST_PROMPTS:
                raise RuntimeError("the wizard kept asking; it is looping")
            if len(prompts) == 1:
                return COURSE_CODE
            if "with example content" in str(prompt):
                return "n"
            if "terminology" in str(prompt).lower():
                return terminology
            return ""

        def press_return():
            return "ENTER"

        toolchain_paths.COURSES_DIR = courses
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = press_return
        shown = io.StringIO()
        try:
            with contextlib.redirect_stdout(shown):
                setup_course.setup_course(no_backup=True)
        finally:
            toolchain_paths.COURSES_DIR = original_courses
            toolchain_paths.QUARTZ_DIR = original_quartz
            builtins.input = original_input
            setup_course.getch = original_getch
        return json.loads(config_path.read_text(encoding="utf-8")), prompts, shown.getvalue()

    def assert_asked_once_under_its_label(self, prompts, shown):
        label = contracts.load("shared-rules.json")["wizard"]["terminologySwitchLabel"]
        self.assertEqual(setup_course.TERMINOLOGY_QUESTION, label + "?")
        asked = [prompt for prompt in prompts if "terminology" in prompt.lower()]
        self.assertEqual(len(asked), 1, asked)
        self.assertIn(setup_course.TERMINOLOGY_QUESTION, asked[0])
        self.assertNotIn("LCS", asked[0] + shown)

    def test_a_new_course_is_neutral_unless_told_otherwise(self):
        written, prompts, shown = self.run_setup(None)
        self.assert_asked_once_under_its_label(prompts, shown)
        self.assertIs(written[OLD_KEY], False)
        self.assertNotIn("Grove Time.md", written["shared_files"])
        self.assertNotIn("College Board Curriculum", written["shared_folders"])

    def test_yes_gives_a_new_course_groves_names(self):
        written, _, _ = self.run_setup(None, terminology="y")
        self.assertIs(written[OLD_KEY], True)
        self.assertIn("Grove Time.md", written["shared_files"])
        self.assertIn("SIC Drop-In Sessions.md", written["shared_files"])

    def test_a_rerun_keeps_an_earlier_course_exactly(self):
        old_id = old_grove_id()
        saved = {
            "course_code": COURSE_CODE,
            "course_name": "Introduction to Computer Science",
            "num_sections": 1,
            "section_numbers": [1],
            "shared_folders": list(EARLIER_SHARED_FOLDERS),
            "shared_files": list(EARLIER_SHARED_FILES),
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
            "use_skeleton": False,
            "prepopulate_example_content": False,
            OLD_KEY: True,
            "include_curriculum_coverage": False,
            "include_curriculum_pages": False,
            "include_coverage_notes": False,
            "color_schemes": {"section1": old_id},
        }
        written, prompts, shown = self.run_setup(saved)
        self.assert_asked_once_under_its_label(prompts, shown)
        self.assertEqual(written["shared_folders"], EARLIER_SHARED_FOLDERS)
        self.assertEqual(written["shared_files"], EARLIER_SHARED_FILES)
        self.assertIs(written[OLD_KEY], True)
        self.assertEqual(written["color_schemes"], {"section1": old_id})


if __name__ == "__main__":
    unittest.main()
