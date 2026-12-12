#!/usr/bin/env python3
"""
A preview the app starts (`--report-preflight-changes`, #899 U4d-4) writes
nothing into a teacher's page for the date pass (#275, #276) or the front
page's title repair (#584) either (#899 U4d-5b1). Each page either would have
rewritten joins the preflight's one report, in the preflight's page form
(`path`, `readSha`, a splice of the bytes read, U4d-5f), and a page both
change is ONE entry. The report is printed once per section build, after
the dated pages' machine line and before the links checklist.

Each case lays out the same course twice and builds its front page and
folders the way `build_section_site` does (`copy_the_section_front_page`,
`remember_vault_source`, `copy_the_per_section_folders`, the date pass and
its announcement), once without the flag and once with it: the flagged
build leaves every page as it was, and each entry's splice, applied to the
bytes read, gives exactly what the unflagged build wrote.

Needs python-frontmatter, like the date and title tests; on a Mac without
it, it says so and exits 77.
"""
# ---- runs in the image (#907) ----
import sys as _sys
if _sys.platform == "darwin":
    try:
        import frontmatter as _frontmatter  # noqa: F401
    except ModuleNotFoundError as _missing:
        print(f"{_sys.argv[0].replace(chr(92), '/').rsplit('/', 1)[-1]}: needs the module {_missing.name}, which this Python does not have; verify.sh runs it in the image, where it is installed (exit 77)")
        _sys.exit(77)
# ---- end of runs in the image ----

import contextlib
import hashlib
import io
import json
import os
import shutil
import stat
import sys
import tempfile
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

scripts_dir = Path(__file__).resolve().parent
if str(scripts_dir) not in sys.path:
    sys.path.insert(0, str(scripts_dir))

import build_site
import class_pages
import contracts
import toolchain_paths

MARKER = "PLANTOIR_PREFLIGHT_CHANGES:"
REPO = scripts_dir.parent

CLASS_DATE = "2026-09-24T07:00:00.000+0000"
OLD_DATE = "2026-09-02T08:00:00.000+0000"
CONFIG = {"course_code": "TEST", "course_name": "Physics: Mechanics", "section_numbers": [1]}

QUOTED_FRONT_PAGE = (f"---\ntitle: \"Physics: Mechanics, Section 1\"\ncreated: {OLD_DATE}\n"
                     "publish: true\n---\n\n![[Unit 1, Day 3]]\n")
UNQUOTED_FRONT_PAGE = (f"---\ntitle: Physics: Mechanics, Section 1\ncreated: {OLD_DATE}\n"
                       "publish: true\n---\n\n![[Unit 1, Day 3]]\n")
UNQUOTED_FRONT_PAGE_NO_CLASS = ("---\ntitle: Physics: Mechanics, Section 1\n"
                                "publish: true\n---\n\nWelcome.\n")


def write_exactly(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as handle:
        handle.write(text)


def every_file(folder: Path) -> dict:
    found = {}
    for path in sorted(folder.rglob("*")):
        if path.is_file():
            found[path.relative_to(folder).as_posix()] = path.read_bytes()
    return found


def spliced(read: bytes, page: dict) -> bytes:
    start = page["from"]
    remove = page["remove"]
    if start < 0 or remove < 0 or start + remove > len(read):
        raise AssertionError(f"the splice does not fit {len(read)} bytes: {page}")
    return read[:start] + page["insert"].encode("utf-8") + read[start + remove:]


class BuildPageChangesReportTests(unittest.TestCase):

    def setUp(self):
        repo_contracts = REPO / "contracts"
        if repo_contracts.is_dir():
            toolchain_paths.CONTRACTS_DIR = repo_contracts
        contracts.reset_cache()
        self.temporary = Path(tempfile.mkdtemp(prefix="page-changes-"))
        self.original_word = build_site.unit_word()
        self.original_scheme = build_site._class_page_scheme
        build_site.set_unit_word(class_pages.DEFAULT_UNIT_WORD)
        build_site.set_class_page_scheme(class_pages.UNIT_DAY_SCHEME)

    def tearDown(self):
        build_site.set_unit_word(self.original_word)
        build_site.set_class_page_scheme(self.original_scheme)
        build_site.forget_vault_sources()
        for folder, _, files in os.walk(self.temporary):
            for name in files:
                try:
                    os.chmod(os.path.join(folder, name), stat.S_IREAD | stat.S_IWRITE)
                except OSError:
                    pass
        shutil.rmtree(self.temporary, ignore_errors=True)

    # -- the course and one build of it ---------------------------------------

    def make_course(self, name: str, front_page: str, section_page_key: str = "created") -> Path:
        """A course whose class Unit 1, Day 3 is visible and dated, and links a
        course-level page and a section page, both dated otherwise."""
        course = self.temporary / name / "courses" / "TEST"
        write_exactly(course / "section1" / "index.md", front_page)
        write_exactly(course / "section1" / "All Classes" / "Unit 1, Day 3.md",
                      f"---\ntitle: Unit 1, Day 3\npublish: true\ncreated: {CLASS_DATE}\n---\n"
                      "[[Lesson 3]]\n[[Homework]]\n")
        write_exactly(course / "Unit 1" / "Lesson 3.md",
                      f"---\ntitle: Lesson 3\ncreatedSection1: {OLD_DATE}\n---\nLesson.\n")
        write_exactly(course / "section1" / "Unit 1" / "Homework.md",
                      f"---\ntitle: Homework\n{section_page_key}: {OLD_DATE}\n---\nThis section's.\n")
        write_exactly(course / "course_config.json", json.dumps(CONFIG, indent=2))
        return course

    def build(self, course: Path, flagged: bool, frozen: bool = False) -> str:
        """The front page and the folders, as `build_section_site` copies and
        dates them; returns everything printed."""
        content = course.parent.parent / "content"
        if content.exists():
            shutil.rmtree(content)
        content.mkdir()
        report = {} if flagged else None
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            build_site.forget_vault_sources(course)
            build_site.copy_the_section_front_page(course, course / "section1", content, CONFIG, 1, False,
                                                   "TEST", frozen, page_changes=report)
            for root, _dirs, files in os.walk(course / "Unit 1"):
                relative = Path(root).relative_to(course)
                (content / relative).mkdir(parents=True, exist_ok=True)
                for file in files:
                    shutil.copy2(Path(root) / file, content / relative / file)
                    build_site.remember_vault_source(content / relative / file, Path(root) / file, False)
                    build_site.process_frontmatter(content / relative / file, 1)
            build_site.copy_the_per_section_folders(course / "section1", content, ["Unit 1", "All Classes"], 1)
            dating = build_site._date_pages_from_their_classes(content, 1, write_back=not frozen,
                                                               page_changes=report)
            build_site.announce_dated_pages(dating, "TEST", 1)
            if report is not None:
                build_site.print_the_build_changes(report)
        return printed.getvalue()

    def report_lines(self, printed: str) -> list:
        lines = []
        for line in printed.splitlines():
            if line.startswith(MARKER):
                lines.append(line)
        return lines

    def other_lines(self, printed: str) -> list:
        lines = []
        for line in printed.splitlines():
            if not line.startswith(MARKER):
                lines.append(line)
        return lines

    def the_report(self, printed: str) -> dict:
        lines = self.report_lines(printed)
        self.assertEqual(len(lines), 1, printed)
        return json.loads(lines[0][len(MARKER) + 1:])

    def assert_reported_as_written(self, front_page: str, section_page_key: str = "created",
                                   expected_paths=None) -> dict:
        """Builds the course both ways; the flagged one writes nothing and
        reports exactly what the unflagged one wrote. Returns the report."""
        written = self.make_course("written", front_page, section_page_key)
        reported = self.make_course("reported", front_page, section_page_key)
        before = every_file(reported)
        start = every_file(written)
        printed_written = self.build(written, flagged=False)
        printed_reported = self.build(reported, flagged=True)
        self.assertEqual(every_file(reported), before, "a flagged build wrote into the course")
        after_writing = every_file(written)
        changed = []
        for path, data in after_writing.items():
            if start[path] != data:
                changed.append(path)
        report = self.the_report(printed_reported)
        self.assertNotIn("config", report)
        entries = {}
        for page in report["pages"]:
            self.assertNotIn(page["path"], entries, "a page is listed twice")
            entries[page["path"]] = page
        self.assertEqual(sorted(entries), sorted(changed), "the entries are the pages the build writes")
        if expected_paths is not None:
            self.assertEqual(sorted(entries), sorted(expected_paths))
        for path, page in entries.items():
            read = before[path]
            self.assertEqual(page["readSha"], hashlib.sha256(read).hexdigest(), path)
            self.assertEqual(spliced(read, page), after_writing[path], path)
        self.assertEqual(self.other_lines(printed_reported), self.other_lines(printed_written),
                         "the flagged build says something different")
        self.assertEqual(self.report_lines(printed_written), [], "an unflagged build printed the line")
        return report

    # -- 1, 2: the date pass ----------------------------------------------------

    def test_a_front_page_whose_date_differs_is_reported_not_written(self):
        self.assert_reported_as_written(QUOTED_FRONT_PAGE)

    def test_a_course_level_page_and_a_section_page_using_its_own_key_are_reported(self):
        self.assert_reported_as_written(
            QUOTED_FRONT_PAGE, section_page_key="createdSection1",
            expected_paths=["section1/index.md", "Unit 1/Lesson 3.md", "section1/Unit 1/Homework.md"])

    # -- 3: the title repair ----------------------------------------------------

    def test_an_unquoted_title_that_reads_wrong_is_reported_not_written(self):
        written = self.make_course("only-title-written", UNQUOTED_FRONT_PAGE_NO_CLASS)
        reported = self.make_course("only-title-reported", UNQUOTED_FRONT_PAGE_NO_CLASS)
        before = every_file(reported)
        printed_written = self.build(written, flagged=False)
        printed_reported = self.build(reported, flagged=True)
        self.assertEqual(every_file(reported), before)
        report = self.the_report(printed_reported)
        front = None
        for page in report["pages"]:
            if page["path"] == "section1/index.md":
                front = page
        self.assertIsNotNone(front, report)
        self.assertEqual(spliced(before["section1/index.md"], front),
                         (written / "section1" / "index.md").read_bytes())
        self.assertEqual(self.other_lines(printed_reported), self.other_lines(printed_written))
        self.assertIn("PLANTOIR_REPAIRED:", printed_reported)

    # -- 4: one page, both passes -------------------------------------------------

    def test_a_front_page_quoted_and_dated_is_one_entry(self):
        report = self.assert_reported_as_written(UNQUOTED_FRONT_PAGE)
        paths = []
        for page in report["pages"]:
            paths.append(page["path"])
        self.assertEqual(paths.count("section1/index.md"), 1)
        self.assertEqual(paths[0], "section1/index.md", "first-seen order")

    # -- 5: pages the build leaves alone today -------------------------------------

    def test_a_course_kept_for_reference_reports_nothing(self):
        written = self.make_course("frozen-written", UNQUOTED_FRONT_PAGE)
        reported = self.make_course("frozen-reported", UNQUOTED_FRONT_PAGE)
        before = every_file(reported)
        printed_written = self.build(written, flagged=False, frozen=True)
        printed_reported = self.build(reported, flagged=True, frozen=True)
        self.assertEqual(every_file(reported), before)
        self.assertEqual(self.report_lines(printed_reported), [], "a course kept for reference reported a page")
        self.assertEqual(printed_reported, printed_written)

    def test_a_hard_linked_page_and_a_locked_page_report_nothing(self):
        courses = {}
        for name in ["linked-written", "linked-reported"]:
            course = self.make_course(name, QUOTED_FRONT_PAGE)
            os.link(course / "Unit 1" / "Lesson 3.md", course.parent.parent / "Lesson 3 elsewhere.md")
            os.chmod(course / "section1" / "Unit 1" / "Homework.md", stat.S_IREAD)
            courses[name] = course
        before = every_file(courses["linked-reported"])
        printed_written = self.build(courses["linked-written"], flagged=False)
        printed_reported = self.build(courses["linked-reported"], flagged=True)
        self.assertEqual(every_file(courses["linked-reported"]), before)
        report = self.the_report(printed_reported)
        paths = []
        for page in report["pages"]:
            paths.append(page["path"])
        self.assertEqual(paths, ["section1/index.md"], "only the page the build may change is reported")
        self.assertEqual(self.other_lines(printed_reported), self.other_lines(printed_written))
        self.assertIn("lives somewhere else", printed_reported)
        self.assertIn("locked or set so it cannot be changed", printed_reported)

    # -- 6: printed once, in its place ---------------------------------------------

    def test_the_line_is_printed_once_after_the_dated_pages_and_before_the_checklist(self):
        source = (scripts_dir / "build_site.py").read_text(encoding="utf-8")
        start = source.index("def build_section_site(")
        body = source[start:source.index("\ndef ", start + 1)]
        self.assertEqual(body.count("print_the_build_changes("), 1)
        announced = body.index("announce_dated_pages(dating, course_code, section_number)")
        printed = body.index("print_the_build_changes(")
        checklist = body.index("_offer_the_links_checklist(content_root")
        self.assertLess(announced, printed)
        self.assertLess(printed, checklist)
        self.assertIn("preflight_the_build_settings(course_dir, section_dir, config_file, build_settings, "
                      "report_changes=page_changes)", body)
        self.assertIn("page_changes=page_changes", body[body.index("copy_the_section_front_page("):])
        self.assertIn("page_changes=page_changes", body[body.index("_date_pages_from_their_classes("):])

    def test_the_preflight_handed_a_report_prints_nothing_itself(self):
        course = self.temporary / "preflight" / "ICS3U"
        (course / "section1").mkdir(parents=True)
        (course / "course_config.json").write_text(json.dumps({
            "course_code": "ICS3U", "section_numbers": [1], "shared_folders": [], "shared_files": [],
            "per_section_folders": [], "per_section_files": []}), encoding="utf-8")
        write_exactly(course / "Concepts" / "Loops.md", "---\ntitle: Loops\n---\nLoops.\n")
        config = course / "course_config.json"
        settings = build_site.BuildSettings.read_from(config)
        report = {}
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            build_site.preflight_the_build_settings(course, course / "section1", config, settings,
                                                    report_changes=report)
        self.assertEqual(self.report_lines(printed.getvalue()), [])
        self.assertIn("config", report)
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            build_site.print_the_build_changes(report)
        self.assertEqual(len(self.report_lines(printed.getvalue())), 1)

    def test_a_build_with_no_change_prints_no_line(self):
        course = self.make_course("settled", QUOTED_FRONT_PAGE)
        self.build(course, flagged=False)
        settled = every_file(course)
        printed = self.build(course, flagged=True)
        self.assertEqual(self.report_lines(printed), [])
        self.assertEqual(every_file(course), settled)

    # -- 7: what is said is as today -------------------------------------------------

    def test_the_dates_machine_line_is_as_today_under_the_flag(self):
        written = self.make_course("said-written", UNQUOTED_FRONT_PAGE)
        reported = self.make_course("said-reported", UNQUOTED_FRONT_PAGE)
        printed_written = self.build(written, flagged=False)
        printed_reported = self.build(reported, flagged=True)
        self.assertIn("pagesDatedByTheBuild", json.dumps(contracts.section("shared-rules", "pagesDatedByTheBuild")))
        prefix = contracts.section("shared-rules", "pagesDatedByTheBuild", "marker", "prefix")
        dated_written = []
        for line in printed_written.splitlines():
            if line.startswith(prefix) or line.startswith("PLANTOIR_REPAIRED:") or line.startswith("📆") \
                    or line.startswith("🔧"):
                dated_written.append(line)
        dated_reported = []
        for line in printed_reported.splitlines():
            if line.startswith(prefix) or line.startswith("PLANTOIR_REPAIRED:") or line.startswith("📆") \
                    or line.startswith("🔧"):
                dated_reported.append(line)
        self.assertTrue(dated_written)
        self.assertEqual(dated_reported, dated_written)

    # -- 8: unflagged, as today -------------------------------------------------------

    def test_without_the_flag_the_pages_are_written(self):
        course = self.make_course("unflagged", UNQUOTED_FRONT_PAGE)
        before = every_file(course)
        printed = self.build(course, flagged=False)
        self.assertEqual(self.report_lines(printed), [])
        self.assertNotEqual(every_file(course)["section1/index.md"], before["section1/index.md"])
        self.assertIn(b'title: "Physics: Mechanics, Section 1"', (course / "section1" / "index.md").read_bytes())


if __name__ == "__main__":
    unittest.main()
