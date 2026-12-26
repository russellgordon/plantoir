#!/usr/bin/env python3
"""
The record of each page as Plantoir wrote it (#1194, piece S).

Runs contracts/file-formats.json -> pagesAsTheyCame, the cases both apps run
too, and then drives the REAL setup in-process, the way
scripts/test_setup_course_staging.py does (every prompt answered with Return,
no terminal and no container): after a ready-made course, a skeleton, a
course with nothing poured in, a club, the example course, a second section
and a second run, every page Plantoir wrote is known to be as it came.

Run with:

    python3 scripts/test_pages_as_they_came.py
"""
import builtins
import contextlib
import hashlib
import io
import json
import re
import shutil
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))

import contracts  # noqa: E402
import pages_as_they_came  # noqa: E402
import setup_course  # noqa: E402
import toolchain_paths  # noqa: E402

REPOSITORY = Path(__file__).resolve().parent.parent

# A run that asks more than this has stopped accepting Return somewhere.
MOST_PROMPTS = 300


def rule() -> dict:
    repo_contracts = REPOSITORY / "contracts"
    if repo_contracts.is_dir():
        toolchain_paths.CONTRACTS_DIR = repo_contracts
    contracts.reset_cache()
    return contracts.section("file-formats", "pagesAsTheyCame")


def bytes_of(case: dict) -> bytes:
    """A case's page: its text, or its bytes where no text can say them."""
    if "pageBytes" in case:
        return bytes.fromhex(case["pageBytes"])
    return case["page"].encode("utf-8")


class TheContractsCases(unittest.TestCase):

    def setUp(self):
        self.rule = rule()

    def test_the_path_is_the_contracts(self):
        self.assertEqual(self.rule["path"], "courses/<CODE>/" + pages_as_they_came.RECORD_PATH)

    def test_the_settings_that_count_are_the_contracts(self):
        self.assertEqual(self.rule["settingsThatCount"], list(pages_as_they_came.SETTINGS_THAT_COUNT))

    def test_every_digest_is_the_contracts(self):
        cases = self.rule["digestCases"]
        self.assertGreaterEqual(len(cases), 30)
        digests = {}
        for case in cases:
            with self.subTest(case["name"]):
                digest = pages_as_they_came.digest_of(bytes_of(case))
                self.assertEqual(digest, case["digest"])
                if case["digest"] is not None:
                    # The contract explains itself: what is hashed is written out.
                    self.assertEqual(
                        hashlib.sha256(case["hashed"].encode("utf-8")).hexdigest(), case["digest"])
                digests[case["name"]] = digest
        for case in cases:
            with self.subTest(case["name"]):
                if "sameAs" in case:
                    self.assertEqual(digests[case["name"]], digests[case["sameAs"]])
                if "notTheSameAs" in case:
                    self.assertNotEqual(digests[case["name"]], digests[case["notTheSameAs"]])

    def test_a_setting_is_on_exactly_when_the_page_opts_in(self):
        opt_ins = contracts.section("file-formats", "pageOptIns")
        lists = {"printable": opt_ins["readingCases"]["cases"],
                 "codeRunner": opt_ins["codeRunnerReadingCases"]["cases"]}
        for name, cases in lists.items():
            for case in cases:
                with self.subTest(name, lines=case["lines"]):
                    page = "\n".join(["---"] + case["lines"] + ["---", "Text.", ""])
                    hashed = (name + ": true\n" if case["optsIn"] else "") + "\nText."
                    self.assertEqual(pages_as_they_came.digest_of(page.encode("utf-8")),
                                     hashlib.sha256(hashed.encode("utf-8")).hexdigest())

    def test_every_record_is_read_as_the_contract_says(self):
        for case in self.rule["readingCases"]:
            with self.subTest(case["name"]):
                text = case["file"]
                read = pages_as_they_came.digests_in(None if text is None else text.encode("utf-8"))
                self.assertEqual(sorted(read), case["expect"])

    def test_every_record_is_written_as_the_contract_says(self):
        for case in self.rule["addingCases"]:
            with self.subTest(case["name"]):
                course = Path(tempfile.mkdtemp(prefix="plantoir-record-"))
                self.addCleanup(shutil.rmtree, course, True)
                place = course / pages_as_they_came.RECORD_PATH
                if case["file"] is not None:
                    place.parent.mkdir(parents=True)
                    place.write_bytes(case["file"].encode("utf-8"))
                record = pages_as_they_came.Record(course)
                for page in case["pages"]:
                    record.wrote_text(page)
                record.save()
                if case["expectFile"] is None:
                    self.assertFalse(place.exists())
                else:
                    self.assertEqual(place.read_bytes().decode("utf-8"), case["expectFile"])
                if place.parent.exists():
                    self.assertLessEqual(len(list(place.parent.iterdir())), 1, "a half-written file was left")

    def test_every_page_is_as_it_came_or_not_as_the_contract_says(self):
        for case in self.rule["asItCameCases"]:
            with self.subTest(case["name"]):
                digests = set()
                for page in case["written"]:
                    digests.add(pages_as_they_came.digest_of(page.encode("utf-8")))
                self.assertEqual(
                    pages_as_they_came.is_as_it_came(case["page"].encode("utf-8"), digests),
                    case["expect"])


class ARecordThatCannotBeKept(unittest.TestCase):

    def setUp(self):
        self.course = Path(tempfile.mkdtemp(prefix="plantoir-record-"))
        self.addCleanup(shutil.rmtree, self.course, True)

    def test_a_record_that_cannot_be_written_stops_nothing(self):
        # A file where the folder belongs: nothing can be written inside it.
        (self.course / ".internal").write_text("in the way", encoding="utf-8")
        record = pages_as_they_came.Record(self.course)
        record.wrote_text("Text.\n")
        record.save()
        self.assertEqual((self.course / ".internal").read_text(encoding="utf-8"), "in the way")

    def test_a_record_that_is_there_and_cannot_be_opened_is_not_written_over(self):
        # A folder in the file's place cannot be opened as a file anywhere.
        place = self.course / pages_as_they_came.RECORD_PATH
        place.mkdir(parents=True)
        record = pages_as_they_came.Record(self.course)
        record.wrote_text("Text.\n")
        record.save()
        self.assertTrue(place.is_dir())
        self.assertEqual(len(list(place.parent.iterdir())), 1)

    def test_a_record_another_program_holds_is_not_replaced_by_a_smaller_one(self):
        record = pages_as_they_came.Record(self.course)
        record.wrote_text("One.\n")
        record.save()
        place = self.course / pages_as_they_came.RECORD_PATH
        before = place.read_bytes()
        later = pages_as_they_came.Record(self.course)
        later.wrote_text("Two.\n")
        with mock.patch.object(Path, "read_bytes", side_effect=PermissionError("held")):
            later.save()
        self.assertEqual(place.read_bytes(), before)

    def test_a_page_that_cannot_be_read_is_left_out(self):
        record = pages_as_they_came.Record(self.course)
        record.wrote(self.course / "Not there.md")
        record.save()
        self.assertFalse((self.course / pages_as_they_came.RECORD_PATH).exists())


class WhatSetupLeaves(unittest.TestCase):

    # MARK: - Running setup

    def make_working_folder(self) -> Path:
        rule()
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-record-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        (temporary / "courses").mkdir()
        return temporary

    def write_settings(self, course: Path, **settings) -> None:
        written = {
            "course_code": course.name,
            "course_name": "A new course",
            "num_sections": len(settings.get("section_numbers", [1])),
            "section_numbers": [1],
            "deploy_target": "cloudflare_pages",
        }
        written.update(settings)
        course.mkdir(exist_ok=True)
        (course / "course_config.json").write_text(json.dumps(written, indent=2) + "\n", encoding="utf-8")

    def run_setup(self, temporary: Path, code: str) -> str:
        original = (toolchain_paths.COURSES_DIR, toolchain_paths.QUARTZ_DIR, builtins.input, setup_course.getch)
        prompts = []

        def answer(prompt: str = "") -> str:
            prompts.append(str(prompt))
            if len(prompts) > MOST_PROMPTS:
                raise RuntimeError("setup kept asking; it is looping")
            if "enter the course code" in str(prompt).lower():
                return code
            return ""

        toolchain_paths.COURSES_DIR = temporary / "courses"
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = lambda: "ENTER"
        output = io.StringIO()
        try:
            with contextlib.redirect_stdout(output):
                setup_course.setup_course(no_backup=True)
        finally:
            (toolchain_paths.COURSES_DIR, toolchain_paths.QUARTZ_DIR,
             builtins.input, setup_course.getch) = original
        return output.getvalue()

    # MARK: - What is looked at

    def pages(self, course: Path) -> list:
        return sorted(course.rglob("*.md"))

    def record_bytes(self, course: Path) -> bytes:
        return (course / pages_as_they_came.RECORD_PATH).read_bytes()

    def digests(self, course: Path) -> set:
        return pages_as_they_came.digests_in(self.record_bytes(course))

    def not_as_they_came(self, course: Path) -> list:
        digests = self.digests(course)
        changed = []
        for page in self.pages(course):
            if not pages_as_they_came.is_as_it_came(page.read_bytes(), digests):
                changed.append(page.relative_to(course).as_posix())
        # In the order of the written names: paths themselves are ordered
        # without regard to capitals on Windows, and with regard to them here.
        return sorted(changed)

    def check_every_page_is_known(self, course: Path, at_least: int) -> None:
        self.assertGreaterEqual(len(self.pages(course)), at_least)
        self.assertEqual(self.not_as_they_came(course), [])
        # Exactly the pages that are there: a digest of nothing is a mistake.
        found = set()
        for page in self.pages(course):
            found.add(pages_as_they_came.digest_of(page.read_bytes()))
        self.assertEqual(self.digests(course), found)

    # MARK: - Tests

    def test_a_ready_made_course(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=True, include_curriculum_pages=True,
                            section_numbers=[1, 2])
        output = self.run_setup(temporary, "ICS3U")
        self.assertIn("Example content installed", output)
        self.check_every_page_is_known(course, at_least=100)

    def test_a_ready_made_course_with_its_own_word_and_no_curriculum(self):
        # The installer changes the words of a page on the way in, so what is
        # kept is what was written and not what Plantoir ships.
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=True, include_curriculum_pages=False,
                            unit_word="Module")
        self.run_setup(temporary, "ICS3U")
        self.assertTrue(list(course.rglob("Module 1, Day 1.md")))
        self.check_every_page_is_known(course, at_least=80)

    def test_a_skeleton_with_the_curriculum_of_the_declined_pages(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=False, use_skeleton=True,
                            include_curriculum_pages=True)
        output = self.run_setup(temporary, "ICS3U")
        self.assertIn("Starting pages added", output)
        self.assertIn("Curriculum pages for ICS3U added", output)
        self.check_every_page_is_known(course, at_least=20)

    def test_a_course_with_nothing_poured_in(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ZZZ1Z"
        self.write_settings(course, prepopulate_example_content=False, use_skeleton=False,
                            shared_folders=["Concepts"], shared_files=["Course Outline.md"],
                            per_section_folders=["All Classes"],
                            per_section_files=["Private Notes.md", "Key Links.md"])
        self.run_setup(temporary, "ZZZ1Z")
        self.check_every_page_is_known(course, at_least=5)

    def test_a_club(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "CODING"
        self.write_settings(course, prepopulate_example_content=False, use_skeleton=False,
                            per_section_folders=["All Meetings"], class_folder="All Meetings",
                            unit_word="Week", class_page_scheme="numbered", class_noun="meeting")
        self.run_setup(temporary, "CODING")
        self.assertTrue((course / "section1" / "All Meetings" / "Week 1.md").is_file())
        self.check_every_page_is_known(course, at_least=3)

    def test_the_example_course(self):
        temporary = self.make_working_folder()
        courses = temporary / "courses"
        original = toolchain_paths.QUARTZ_DIR
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertTrue(setup_course.install_example_course_noninteractive(courses))
        finally:
            toolchain_paths.QUARTZ_DIR = original
        self.check_every_page_is_known(courses / "EXC2O", at_least=100)

    def test_a_second_section(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=True, include_curriculum_pages=True)
        self.run_setup(temporary, "ICS3U")
        first = self.digests(course)
        settings = json.loads((course / "course_config.json").read_text(encoding="utf-8"))
        settings["num_sections"] = 2
        settings["section_numbers"] = [1, 2]
        (course / "course_config.json").write_text(json.dumps(settings, indent=2) + "\n", encoding="utf-8")
        self.run_setup(temporary, "ICS3U")
        self.assertTrue((course / "section2" / "index.md").is_file())
        self.assertEqual(self.not_as_they_came(course), [])
        self.assertTrue(first <= self.digests(course), "what was known before is known still")

    def test_a_run_twice_keeps_what_the_teacher_changed_changed(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=True, include_curriculum_pages=True)
        self.run_setup(temporary, "ICS3U")
        before = self.record_bytes(course)
        changed = course / "section1" / "index.md"
        with open(changed, "a", encoding="utf-8") as handle:
            handle.write("\nA line of the teacher's own.\n")
        mine = course / "section1" / "Mine.md"
        mine.write_text("A page of the teacher's own.\n", encoding="utf-8")
        self.run_setup(temporary, "ICS3U")
        self.assertEqual(self.record_bytes(course), before)
        self.assertEqual(self.not_as_they_came(course), ["section1/Mine.md", "section1/index.md"])

    def test_a_course_from_before_the_record_gains_only_what_is_written_now(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=True, include_curriculum_pages=True)
        self.run_setup(temporary, "ICS3U")
        (course / pages_as_they_came.RECORD_PATH).unlink()
        self.run_setup(temporary, "ICS3U")
        self.assertFalse((course / pages_as_they_came.RECORD_PATH).exists(),
                         "nothing was written, so nothing is known to be as it came")

    def test_the_record_holds_digests_and_nothing_else(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ICS3U"
        self.write_settings(course, prepopulate_example_content=True, include_curriculum_pages=True)
        self.run_setup(temporary, "ICS3U")
        whole = json.loads(self.record_bytes(course).decode("utf-8"))
        self.assertEqual(list(whole), ["digests"])
        for digest in whole["digests"]:
            self.assertTrue(re.fullmatch(r"[0-9a-f]{64}", digest), digest)
        self.assertEqual(whole["digests"], sorted(set(whole["digests"])))

    def test_a_backup_holds_the_record(self):
        temporary = self.make_working_folder()
        course = temporary / "courses" / "ZZZ1Z"
        self.write_settings(course, prepopulate_example_content=False, use_skeleton=False)
        self.run_setup(temporary, "ZZZ1Z")
        with contextlib.redirect_stdout(io.StringIO()):
            backup = setup_course.backup_existing_course_dir(course, temporary / "courses" / "_backups")
        with zipfile.ZipFile(backup) as opened:
            self.assertEqual(opened.read(pages_as_they_came.RECORD_PATH), self.record_bytes(course))


if __name__ == "__main__":
    unittest.main()
