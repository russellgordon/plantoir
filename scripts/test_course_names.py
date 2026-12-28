#!/usr/bin/env python3
"""
A course's name is cleaned of control characters where it is read (GitHub #780).

`course_config.json` -> `course_name` can carry a NUL, a line break or a
right-to-left override, written as a JSON escape by a script, a hand edit or
another tool. The rule is `contracts/shared-rules.json` ->
`courseNameCharacters`: C0, DEL, C1, U+2028 and U+2029 become one space, the
bidirectional embeddings, overrides and isolates are removed, and nothing is
trimmed or collapsed. The macOS app runs the same cases in
`CourseNameCharactersTests`, and Windows in its own suite.

Pinned here:

  * every contract case through `course_names.cleaned`, and the rule applied
    twice changes nothing more;
  * the contract's two lists of ranges are exactly what the module answers,
    for every code point in the Basic Multilingual Plane;
  * the three shared readers: `build_site.computed_landing_title` (the front
    page heading, the page title and a printed page's footer),
    `social_card.generate_card`'s title (skipped without Pillow), and
    `setup_course.setup_course`, driven in-process over a saved course whose
    name holds a NUL, a tab and an override.

Pure stdlib apart from the card; no Docker, no network. Windows'
PythonToolchainTests discovers and runs it. Run with:

    python3 scripts/test_course_names.py
"""
import builtins
import contextlib
import io
import json
import os
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY_ROOT / "contracts"))
os.environ.setdefault("PLANTOIR_SUPPORT_DIR", str(REPOSITORY_ROOT / "support"))

import contracts  # noqa: E402
import course_names  # noqa: E402
import toolchain_paths  # noqa: E402

try:
    import PIL  # noqa: F401
    HAS_PILLOW = True
except ImportError:
    HAS_PILLOW = False

# A name holding a NUL, a line feed and a right-to-left override, and what
# every reader must make of it before any trimming of its own.
DIRTY_NAME = "Phys\u0000ics\n\u202eGrade 11"
CLEAN_NAME = "Phys ics Grade 11"


def the_rule() -> dict:
    repo_contracts = REPOSITORY_ROOT / "contracts"
    if repo_contracts.is_dir():
        toolchain_paths.CONTRACTS_DIR = repo_contracts
    contracts.reset_cache()
    return contracts.section("shared-rules", "courseNameCharacters")


def code_points(text: str) -> list:
    """The text as code points, so a failure shows exactly what differs."""
    values = []
    for character in text:
        values.append(ord(character))
    return values


def ranges_named(rule: dict, key: str) -> list:
    pairs = []
    for low, high in rule[key]:
        pairs.append((int(low, 16), int(high, 16)))
    return pairs


def is_inside(code_point: int, ranges: list) -> bool:
    for low, high in ranges:
        if low <= code_point <= high:
            return True
    return False


class TheRule(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        cls.rule = the_rule()

    def test_every_case_cleans_as_the_contract_says(self):
        cases = self.rule["cases"]
        self.assertGreaterEqual(len(cases), 41, "the contract lost cases")
        self.assertIs(self.rule["idempotent"], True)
        for case in cases:
            with self.subTest(case=case["name"]):
                cleaned = course_names.cleaned(case["raw"])
                self.assertEqual(code_points(cleaned), code_points(case["expect"]))
                self.assertEqual(code_points(course_names.cleaned(cleaned)), code_points(cleaned))

    def test_the_ranges_are_the_contracts_ranges(self):
        spaced_out = ranges_named(self.rule, "spacedOut")
        removed = ranges_named(self.rule, "removed")
        mismatches = []
        for code_point in range(0x10000):
            if course_names.is_spaced_out(code_point) != is_inside(code_point, spaced_out):
                mismatches.append(f"spacedOut U+{code_point:04X}")
            if course_names.is_removed(code_point) != is_inside(code_point, removed):
                mismatches.append(f"removed U+{code_point:04X}")
        self.assertEqual(mismatches, [])
        for code_point in (0x1F469, 0xE0067, 0xE0100, 0x10FFFF):
            self.assertFalse(course_names.is_spaced_out(code_point))
            self.assertFalse(course_names.is_removed(code_point))

    def test_what_is_kept_on_purpose_is_kept(self):
        for entry in self.rule["keptOnPurpose"]:
            text = "A" + chr(int(entry["codePoint"], 16)) + "B"
            self.assertEqual(course_names.cleaned(text), text, entry["codePoint"])


class TheReaders(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        the_rule()

    def test_the_landing_title_is_cleaned_then_trimmed(self):
        import build_site
        config = {"course_code": "SPH3U", "course_name": DIRTY_NAME + "\u0000",
                  "show_grade_in_title": False}
        title = build_site.computed_landing_title(config, 1, True)
        self.assertEqual(code_points(title), code_points(CLEAN_NAME + ", Section 1"))

    def test_an_empty_name_is_the_short_title_of_a_known_code(self):
        """Russell, 2026-12-22 and 2026-12-23 (#986): "A title looked up from
        known codes is what I meant. Otherwise it defaults to the course
        code." The same title Course Settings and its previews show."""
        import build_site
        for raw in ("", "\u0000", "\n\u202e", "   ", None):
            for code in ("SPH3U", "  sph3u "):
                config = {"course_code": code, "course_name": raw, "show_grade_in_title": False}
                self.assertEqual(build_site.computed_landing_title(config, 1, True), "Physics, Section 1", repr(raw))
        config = {"course_code": "ICS3U", "course_name": ""}
        self.assertEqual(build_site.computed_landing_title(config, 1, True), "Grade 11 Intro to Comp Sci, Section 1")

    def test_an_empty_name_with_a_code_no_list_knows_is_the_code(self):
        import build_site
        for code in ("CODING", "EXB3U"):
            config = {"course_code": code, "course_name": "", "show_grade_in_title": False}
            self.assertEqual(build_site.computed_landing_title(config, 1, True), code + ", Section 1")

    def test_an_emptied_name_is_what_the_contract_says(self):
        import build_site
        emptied = contracts.load("course-management.json")["defaultCourseName"]["whenEmptied"]
        for case in emptied["cases"]:
            config = {"course_code": case["code"], "course_name": case["typed"], "show_grade_in_title": False}
            self.assertEqual(build_site.computed_landing_title(config, 1, False), case["expect"], case)

    def test_the_title_is_the_code_when_the_lists_are_missing_or_broken(self):
        import build_site
        original = toolchain_paths.SUPPORT_DIR
        config = {"course_code": "SPH3U", "course_name": "", "show_grade_in_title": False}
        try:
            with tempfile.TemporaryDirectory() as folder:
                toolchain_paths.SUPPORT_DIR = Path(folder)
                self.assertEqual(build_site.computed_landing_title(config, 1, True), "SPH3U, Section 1", "missing")
                for broken in ("not json", "[]", '{"SPH3U": "Physics"}', '{"SPH3U": {"short_name": 3}}'):
                    (Path(folder) / "ontario_secondary_courses.json").write_text(broken, encoding="utf-8")
                    self.assertEqual(build_site.computed_landing_title(config, 1, True), "SPH3U, Section 1", broken)
        finally:
            toolchain_paths.SUPPORT_DIR = original

    def test_the_unit_word_is_shown_cleaned(self):
        import setup_course
        saved = {"unit_word": "Mod\u001b[2Jule\u202e", "class_page_scheme": "unit_day"}
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            word = setup_course.prompt_unit_word(saved, True)
        self.assertEqual(word, saved["unit_word"], "the word itself is returned as saved")
        self.assertIn("Mod [2Jule", printed.getvalue())
        self.assertNotIn("\u001b", printed.getvalue())
        self.assertNotIn("\u202e", printed.getvalue())

        shown = []
        original_input = builtins.input

        def answer(prompt: str = "") -> str:
            shown.append(prompt)
            return ""

        builtins.input = answer
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                setup_course.prompt_unit_word(saved, False)
        finally:
            builtins.input = original_input
        self.assertEqual(len(shown), 1)
        self.assertIn("[Default: Mod [2Jule]", shown[0])

    def card_title(self, config: dict) -> str:
        """The title the sharing card lays out for section 1 of `config`."""
        import social_card
        seen = []

        class Stop(Exception):
            pass

        def record(text, *arguments, **keywords):
            seen.append(text)
            raise Stop()

        original = social_card._title_layout
        social_card._title_layout = record
        try:
            with tempfile.TemporaryDirectory() as folder:
                with contextlib.redirect_stdout(io.StringIO()):
                    try:
                        social_card.generate_card(config, 1, Path(folder) / "card.png")
                    except Stop:
                        pass
        finally:
            social_card._title_layout = original
        self.assertEqual(len(seen), 1, "the card never laid out its title")
        return seen[0]

    @unittest.skipUnless(HAS_PILLOW, "the sharing card needs Pillow")
    def test_an_unnamed_courses_card_has_the_sites_own_title(self):
        """Russell, 2026-12-23 (Round 43 ruling 55): "Yes, the same title".
        The section is not in it: the card shows that beneath."""
        import build_site
        for raw in ("", "\u0000", "\n\u202e", "   ", None):
            for code, expected in (("ICS3U", "Grade 11 Intro to Comp Sci"), ("CODING", "CODING")):
                config = {"course_code": code, "course_name": raw}
                self.assertEqual(self.card_title(config), expected, repr(raw))
                self.assertEqual(self.card_title(config), build_site.computed_landing_title(config, 1, False))
        without_grade = {"course_code": "ICS3U", "course_name": "", "show_grade_in_title": False}
        self.assertEqual(self.card_title(without_grade), "Intro to Comp Sci")

    @unittest.skipUnless(HAS_PILLOW, "the sharing card needs Pillow")
    def test_an_unnamed_courses_card_is_what_the_contract_says(self):
        emptied = contracts.load("course-management.json")["defaultCourseName"]["whenEmptied"]
        for case in emptied["cases"]:
            config = {"course_code": case["code"], "course_name": case["typed"], "show_grade_in_title": False}
            self.assertEqual(self.card_title(config), case["expect"], case)

    @unittest.skipUnless(HAS_PILLOW, "the sharing card needs Pillow")
    def test_a_named_courses_card_has_the_sites_own_title(self):
        """Russell, 2026-12-23 (Round 43 ruling 85): "Yes, same as the site's
        title". The grade is in it when the site's title has it."""
        import build_site
        named = {"course_code": "ICS3U", "course_name": "Computer Science"}
        self.assertEqual(self.card_title(named), "Grade 11 Computer Science")
        self.assertEqual(self.card_title(named), build_site.computed_landing_title(named, 1, False))
        without_grade = dict(named, show_grade_in_title={"sections": {"section1": False}})
        self.assertEqual(self.card_title(without_grade), "Computer Science")
        self.assertEqual(self.card_title({"course_code": "CODING", "course_name": "Coding Club"}), "Coding Club")

    @unittest.skipUnless(HAS_PILLOW, "the sharing card needs Pillow")
    def test_a_card_with_no_name_and_no_code_still_has_a_title(self):
        self.assertEqual(self.card_title({}), "My Course")

    @unittest.skipUnless(HAS_PILLOW, "the sharing card needs Pillow")
    def test_the_sharing_cards_title_is_cleaned(self):
        import social_card
        seen = []

        class Stop(Exception):
            pass

        def record(text, *arguments, **keywords):
            seen.append(text)
            raise Stop()

        original = social_card._title_layout
        social_card._title_layout = record
        try:
            with tempfile.TemporaryDirectory() as folder:
                with contextlib.redirect_stdout(io.StringIO()):
                    try:
                        social_card.generate_card(
                            {"course_code": "SPH3U", "course_name": DIRTY_NAME}, 1,
                            Path(folder) / "card.png")
                    except Stop:
                        pass
        finally:
            social_card._title_layout = original
        self.assertEqual(len(seen), 1, "the card never laid out its title")
        self.assertEqual(code_points(seen[0]), code_points("Grade 11 " + CLEAN_NAME))

    def test_setup_keeps_an_empty_saved_name_empty(self):
        """Russell, 2026-12-23 (Round 43 ruling 84): a course made with the
        name left empty has no name. The front page starts from the name
        shown instead."""
        for code, expected in (("ICS3U", "Grade 11 Intro to Comp Sci, Section 1"), ("ZZZ3U", "Grade 11 ZZZ3U, Section 1")):
            for saved_name in ("", "  "):
                written, _, front_page = self.setup_run_over("course_name", saved_name, code)
                self.assertEqual(written["course_name"], "", (code, saved_name))
                self.assertIn(f"title: {expected}\n", front_page, (code, saved_name))

    def test_setup_still_names_a_course_whose_file_holds_no_name_at_all(self):
        """No key is a course made at the command line, where Return takes
        the name the prompt offers, as before."""
        written, prompts, _ = self.setup_run_over("course_name", None, "ICS3U")
        self.assertTrue(written["course_name"])
        self.assertTrue(any(f"[Default: {written['course_name']}]" in prompt for prompt in prompts), prompts)

    def setup_run_over(self, key: str, value: str | None, code: str, also: dict | None = None,
                       nothing_saved: bool = False, replies: dict | None = None) -> tuple:
        """Runs setup with Return at every prompt, except one holding a key of
        `replies`, over a saved file whose
        `key` is `value` (None: absent), and `also` beside it; gives the file it writes, its
        prompts and section 1's front page."""
        import setup_course
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-empty-name-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        course = temporary / "courses" / code
        course.mkdir(parents=True)
        saved = {
            "course_code": code, "num_sections": 1, "section_numbers": [1],
            "shared_folders": [], "per_section_folders": [], "shared_files": [],
            "per_section_files": [], "hidden": [], "expandable": [],
            "use_skeleton": False, "prepopulate_example_content": False,
            "use_lcs_terminology": False, "include_curriculum_coverage": False,
            "include_curriculum_pages": False, "include_coverage_notes": False,
        }
        saved.update(also or {})
        if value is not None:
            saved[key] = value
        config_path = course / "course_config.json"
        if not nothing_saved:
            config_path.write_text(json.dumps(saved), encoding="utf-8")
        prompts = []

        def answer(prompt: str = "") -> str:
            prompts.append(prompt)
            if len(prompts) > 200:
                raise RuntimeError("the wizard kept asking; it is looping")
            if setup_course.COURSE_CODE_PROMPT in prompt:
                return code
            for words, reply in (replies or {}).items():
                if words in prompt:
                    return reply
            return ""

        kept = (toolchain_paths.COURSES_DIR, toolchain_paths.QUARTZ_DIR, builtins.input, setup_course.getch)
        toolchain_paths.COURSES_DIR = temporary / "courses"
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = lambda: "ENTER"
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                setup_course.setup_course(no_backup=True)
        finally:
            toolchain_paths.COURSES_DIR, toolchain_paths.QUARTZ_DIR, builtins.input, setup_course.getch = kept
        front_page = course / "section1" / "index.md"
        return (json.loads(config_path.read_text(encoding="utf-8")), prompts, front_page.read_text(encoding="utf-8"))

    def grade_switches(self, code: str, saved: dict | None) -> tuple:
        """What setup saves about the grade in the title for `code` over
        `saved` (None: no settings yet), and the title section 1's
        website then has."""
        if saved is None:
            written, _, _ = self.setup_run_over("", None, code, nothing_saved=True)
        else:
            written, _, _ = self.setup_run_over("", None, code, also=saved)
        return written.get("show_grade_in_title"), course_names.computed_landing_title(written, 1, True)

    def test_a_new_clubs_title_has_no_grade(self):
        """Ruling 238.6 (#1185): the switch starts off for a new club, and a
        club already made, or any course, is as it was."""
        switches, title = self.grade_switches("ROBOT12", None)
        self.assertTrue(switches and switches["sections"])
        self.assertEqual(set(switches["sections"].values()), {False})
        self.assertNotIn("Grade", title)

        switches, title = self.grade_switches("XYZ3U", None)
        self.assertIsNone(switches)
        self.assertIn("Grade 11", title)

        switches, title = self.grade_switches("ROBOT12", {"course_name": "Robotics Club"})
        self.assertIsNone(switches)
        self.assertIn("Grade 12 Robotics Club", title)

        off = {"sections": {"section1": False}}
        switches, title = self.grade_switches(
            "FRC2026", {"course_name": "Robotics Club", "class_page_scheme": "numbered", "show_grade_in_title": off}
        )
        self.assertEqual(switches, off)
        self.assertNotIn("Grade", title)

    def test_a_section_added_to_a_new_club_has_no_grade_either(self):
        """Ruling 238.6 (#1185): setup run again with one more section."""
        the_rule()
        rule = contracts.section("shared-rules", "wizard")["clubToggle"]["gradeInTitle"]["addingASection"]
        self.assertEqual(len(rule["cases"]), 7)
        for case in rule["cases"]:
            with self.subTest(case=case["name"]):
                adding = case["adding"]
                sections = sorted(case["sections"] + [adding])
                also = {
                    "course_name": "Robotics Club", "num_sections": len(case["sections"]),
                    "section_numbers": case["sections"],
                }
                replies = {
                    "How many sections": str(len(sections)),
                    f"> [Default: {','.join(str(number) for number in case['sections'])}]":
                        ",".join(str(number) for number in sections),
                }
                written, _, _ = self.setup_run_over(
                    "show_grade_in_title", case["saved"], "FRC2026", also=also, replies=replies
                )
                self.assertEqual(written["section_numbers"], sections)
                expected = case["saved"]
                if case["saves"] is not None:
                    expected = {"sections": dict(expected["sections"], **{f"section{adding}": case["saves"]})}
                    title = course_names.computed_landing_title(written, adding, True)
                    self.assertEqual(title, f"Robotics Club, Section {adding}")
                self.assertEqual(written.get("show_grade_in_title"), expected)

    def test_an_empty_short_label_stays_empty(self):
        """Ruling 237.5 (#1185): setup never makes a label up."""
        the_rule()
        cases = contracts.section("shared-rules", "clubShortLabel")["leftEmpty"]["cases"]
        self.assertEqual(len(cases), 8)
        for case in cases:
            with self.subTest(case=case["name"]):
                config = dict(case["config"])
                code = config.pop("course_code")
                label = config.pop("custom_short_name", None)
                written, _, _ = self.setup_run_over("custom_short_name", label, code, also=config)
                self.assertEqual(written["custom_short_name"], case["saved"])

    def test_setup_writes_the_saved_name_cleaned(self):
        import setup_course
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-course-name-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        courses = temporary / "courses"
        # ICS3U is the wizard's default code, so Return at every prompt
        # reaches this course whichever prompt comes first.
        course = courses / "ICS3U"
        course.mkdir(parents=True)
        saved = {
            "course_code": "ICS3U",
            "course_name": "Physics\t11\u202e\u0000\u001b[2J",
            "num_sections": 1,
            "section_numbers": [1],
            "shared_folders": [],
            "per_section_folders": [],
            "shared_files": [],
            "per_section_files": [],
            "hidden": [],
            "expandable": [],
            "use_skeleton": False,
            "prepopulate_example_content": False,
            "use_lcs_terminology": False,
            "include_curriculum_coverage": False,
            "include_curriculum_pages": False,
            "include_coverage_notes": False,
        }
        config_path = course / "course_config.json"
        config_path.write_text(json.dumps(saved), encoding="utf-8")

        original_courses = toolchain_paths.COURSES_DIR
        original_quartz = toolchain_paths.QUARTZ_DIR
        original_input = builtins.input
        original_getch = setup_course.getch
        prompts_seen = [0]

        prompts_shown = []

        def answer(prompt: str = "") -> str:
            prompts_shown.append(prompt)
            prompts_seen[0] += 1
            if prompts_seen[0] > 200:
                raise RuntimeError("the wizard kept asking; it is looping")
            return ""

        def press_return() -> str:
            return "ENTER"

        toolchain_paths.COURSES_DIR = courses
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = press_return
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                setup_course.setup_course(no_backup=True)
        finally:
            toolchain_paths.COURSES_DIR = original_courses
            toolchain_paths.QUARTZ_DIR = original_quartz
            builtins.input = original_input
            setup_course.getch = original_getch

        written = json.loads(config_path.read_text(encoding="utf-8"))
        self.assertEqual(code_points(written["course_name"]), code_points("Physics 11  [2J"))

        # The saved name is shown as the prompt's default CLEANED: an ESC or
        # a line break from the file never reaches the terminal (#780 review
        # M1). No prompt the run showed carries the name's NUL, override or
        # ESC; the prompts' own line breaks are theirs and stay.
        name_prompts = []
        for prompt in prompts_shown:
            if "course name" in prompt:
                name_prompts.append(prompt)
            for unwanted in ("\u0000", "\u202e", "\u001b[2J", "\t"):
                self.assertNotIn(unwanted, prompt)
        self.assertEqual(len(name_prompts), 1)
        self.assertIn("[Default: Physics 11  [2J]", name_prompts[0])
        front_page = course / "section1" / "index.md"
        if front_page.exists():
            text = front_page.read_text(encoding="utf-8")
            self.assertNotIn("\t", text)
            self.assertNotIn("\u202e", text)
            self.assertNotIn("\u0000", text)


class TheLabels(unittest.TestCase):
    """`custom_short_name` and each section's label (#822), by the same rule."""

    @classmethod
    def setUpClass(cls):
        cls.rule = the_rule()

    def test_every_label_case_reads_as_the_contract_says(self):
        import build_site
        cases = self.rule["labelCases"]
        self.assertGreaterEqual(len(cases), 9, "the contract lost label cases")
        checked = 0
        for case in cases:
            with self.subTest(case=case["name"]):
                config = case["config"]
                if "expectHeaderLabel" in case:
                    label = build_site.resolve_header_label(config, config["course_code"])
                    self.assertEqual(code_points(label), code_points(case["expectHeaderLabel"]))
                    checked += 1
                if "expectSectionLabel" in case:
                    label = build_site.resolve_section_emoji(config, case["section"])
                    self.assertEqual(code_points(label), code_points(case["expectSectionLabel"]))
                    checked += 1
        self.assertEqual(checked, len(cases), "a case that checks nothing")

    @staticmethod
    def short_label_rule() -> dict:
        the_rule()
        return contracts.section("shared-rules", "clubShortLabel")

    def test_the_website_shows_the_label_the_contract_says(self):
        """Ruling 237.4 (#1185): a club's label shows whatever its code."""
        import build_site
        cases = self.short_label_rule()["onTheWebsite"]["cases"]
        self.assertEqual(len(cases), 17)
        for case in cases:
            with self.subTest(case=case["name"]):
                config = case["config"]
                self.assertEqual(build_site.resolve_header_label(config, config["course_code"]), case["expect"])

    def test_the_box_is_where_the_website_shows_what_is_in_it(self):
        """Rulings 233.6 and 237.6 (#1185): a label in the box shows on the
        website, and a label with no box does not."""
        import build_site
        labels_seen = 0
        for case in self.short_label_rule()["shownWhen"]["cases"]:
            config = case["config"]
            label = config.get("custom_short_name", "").strip()
            if not label:
                continue
            with self.subTest(case=case["name"]):
                shown = build_site.resolve_header_label(config, config["course_code"])
                self.assertEqual(shown == label, case["expect"])
                labels_seen += 1
        self.assertEqual(labels_seen, 8)

    def test_whatever_is_typed_in_a_box_shows_on_the_website(self):
        """Ruling 239.9 (#1185): no course has a box that does nothing."""
        import build_site
        boxes_seen = 0
        for case in self.short_label_rule()["shownWhen"]["cases"]:
            if not case["expect"]:
                continue
            with self.subTest(case=case["name"]):
                config = dict(case["config"], custom_short_name="Typed here")
                shown = build_site.resolve_header_label(config, config["course_code"])
                self.assertEqual(shown, "Typed here")
                boxes_seen += 1
        self.assertEqual(boxes_seen, 10)

    def test_a_club_is_what_the_apps_say_it_is(self):
        """The apps' own cases of what a club's code is, asked here too."""
        the_rule()
        cases = contracts.section("course-management", "courseCode")["clubDetection"]["cases"]
        self.assertGreaterEqual(len(cases), 11)
        for case in cases:
            with self.subTest(code=case["code"]):
                self.assertEqual(course_names.is_a_club({}, case["code"]), case["expectClub"])

    def test_the_page_title_line_stays_one_line(self):
        import build_site
        with tempfile.TemporaryDirectory() as folder:
            config_path = Path(folder) / "quartz.config.ts"
            config_path.write_text('const config = {\n  pageTitle: "x",\n}\n', encoding="utf-8")
            config = {"course_code": "CODING", "custom_short_name": "Code\nClub\u202e",
                      "emojis": {"sections": {"section1": "\U0001F4DA\r\n"}}}
            label = build_site.resolve_header_label(config, "CODING")
            emoji = build_site.resolve_section_emoji(config, 1)
            with contextlib.redirect_stdout(io.StringIO()):
                build_site.update_page_title(config_path, label, 1, emoji, True)
            lines = config_path.read_text(encoding="utf-8").split("\n")
        self.assertIn('  pageTitle: "\U0001F4DA Code Club S1",', lines)
        self.assertEqual(len(lines), 4)

    @unittest.skipUnless(HAS_PILLOW, "the sharing card needs Pillow")
    def test_the_cards_section_label_is_cleaned(self):
        import social_card
        seen = []

        class Stop(Exception):
            pass

        def record(emoji, *arguments, **keywords):
            seen.append(emoji)
            raise Stop()

        if not hasattr(social_card, "_emoji_image"):
            self.skipTest("the card draws its label through another function")
        original = social_card._emoji_image
        social_card._emoji_image = record
        try:
            with tempfile.TemporaryDirectory() as folder:
                with contextlib.redirect_stdout(io.StringIO()):
                    try:
                        social_card.generate_card(
                            {"course_code": "SPH3U", "course_name": "Physics",
                             "emojis": {"sections": {"section1": "\u202e\U0001F52C\n"}}}, 1,
                            Path(folder) / "card.png")
                    except Stop:
                        pass
        finally:
            social_card._emoji_image = original
        self.assertEqual(len(seen), 1, "the card never drew its label")
        self.assertEqual(code_points(seen[0]), code_points("\U0001F52C"))

    def test_setup_offers_and_writes_the_labels_cleaned(self):
        import setup_course
        temporary = Path(tempfile.mkdtemp(prefix="plantoir-labels-"))
        self.addCleanup(shutil.rmtree, temporary, True)
        courses = temporary / "courses"
        course = courses / "CODING"
        course.mkdir(parents=True)
        saved = {
            "course_code": "CODING",
            "course_name": "Coding Club",
            "custom_short_name": "Code\nClub\u202e",
            "emojis": {"sections": {"section1": "\u0000\U0001F4DA\n"}},
            "num_sections": 1,
            "section_numbers": [1],
            "shared_folders": [],
            "per_section_folders": [],
            "shared_files": [],
            "per_section_files": [],
            "hidden": [],
            "expandable": [],
            "use_skeleton": False,
            "prepopulate_example_content": False,
            "use_lcs_terminology": False,
            "include_curriculum_coverage": False,
            "include_curriculum_pages": False,
            "include_coverage_notes": False,
        }
        config_path = course / "course_config.json"
        config_path.write_text(json.dumps(saved), encoding="utf-8")

        original_courses = toolchain_paths.COURSES_DIR
        original_quartz = toolchain_paths.QUARTZ_DIR
        original_input = builtins.input
        original_getch = setup_course.getch
        prompts_shown = []

        def answer(prompt: str = "") -> str:
            prompts_shown.append(prompt)
            if len(prompts_shown) > 200:
                raise RuntimeError("the wizard kept asking; it is looping")
            if prompt.startswith(setup_course.COURSE_CODE_PROMPT):
                return "CODING"
            return ""

        def press_return() -> str:
            return "ENTER"

        toolchain_paths.COURSES_DIR = courses
        toolchain_paths.QUARTZ_DIR = temporary / "no-quartz-here"
        builtins.input = answer
        setup_course.getch = press_return
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                setup_course.setup_course(no_backup=True)
        finally:
            toolchain_paths.COURSES_DIR = original_courses
            toolchain_paths.QUARTZ_DIR = original_quartz
            builtins.input = original_input
            setup_course.getch = original_getch

        written = json.loads(config_path.read_text(encoding="utf-8"))
        self.assertEqual(code_points(written["custom_short_name"]), code_points("Code Club"))
        self.assertEqual(code_points(written["emojis"]["sections"]["section1"]), code_points("\U0001F4DA"))
        for prompt in prompts_shown:
            for unwanted in ("\u0000", "\u202e", "Code\nClub"):
                self.assertNotIn(unwanted, prompt)


if __name__ == "__main__":
    unittest.main()
