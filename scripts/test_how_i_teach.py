#!/usr/bin/env python3
"""
The teacher's How I Teach page is never on the website (#209) — the build's
half, against the CONTRACT.

The name cases are not retyped here: they are read from
`contracts/shared-rules.json` -> `howITeachPage.nameCases`, the list the macOS
suite runs against `HowITeachPage` and the Windows suite will run against its
own listing. The build's rule is shared Python, so this file is the Windows
gate for it too — `PythonToolchainTests` discovers every `scripts/test_*.py`.

Stdlib only. `build_site` imports without python-frontmatter (it is optional
at import time), and nothing here calls `process_frontmatter`, so these run
on a machine without it rather than skipping. The copy loops themselves run
only inside a real build, so `verify.sh` covers them against the real image
(its "How I Teach page never reaches the site" block); what is tested here is
what each function can actually be made to fail.
"""
import io
import json
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest import mock

scripts_dir = Path(__file__).resolve().parent
if str(scripts_dir) not in sys.path:
    sys.path.insert(0, str(scripts_dir))

import contracts
import toolchain_paths


def use_the_repository_contract():
    repo_contracts = Path(__file__).resolve().parent.parent / "contracts"
    if repo_contracts.is_dir():
        toolchain_paths.CONTRACTS_DIR = repo_contracts
    contracts.reset_cache()


use_the_repository_contract()

import build_site
import how_i_teach
import test_embeds_and_watcher  # noqa: E402


def rule(*keys):
    return contracts.section("shared-rules", "howITeachPage", *keys)


class NameCaseTests(unittest.TestCase):
    """Every `nameCases` case, as the build reads it."""

    def setUp(self):
        use_the_repository_contract()

    def test_there_are_cases_to_run(self):
        self.assertGreaterEqual(len(rule("nameCases")), 10)

    def test_every_name_case(self):
        for case in rule("nameCases"):
            with self.subTest(path=case["path"]):
                self.assertEqual(
                    how_i_teach.is_reserved_place(case["path"]), case["reserved"],
                    f"{case['path']!r}: {case['why']}",
                )

    def test_the_fallback_name_is_the_contracts(self):
        # Edit either and this goes red: the fallback exists only for a
        # contract that cannot be read, and must never be a second answer.
        self.assertEqual(how_i_teach._FALLBACK_FILE_NAME, rule("fileName"))
        self.assertEqual(how_i_teach._FALLBACK_KEPT_OFF_LINE, rule("keptOffTheWebsiteLine"))
        self.assertEqual(how_i_teach._FALLBACK_LOOK_ALIKE_LINE, rule("lookAlikeLine"))
        self.assertEqual(how_i_teach._FALLBACK_MARKER_PREFIX, rule("keptOffMarker", "prefix"))

    def test_a_look_alike_is_named_and_the_page_is_not(self):
        self.assertTrue(how_i_teach.looks_like_the_page("How I Teach 1.md"))
        self.assertTrue(how_i_teach.looks_like_the_page("how i teach ICS4U.md"))
        self.assertFalse(how_i_teach.looks_like_the_page("How I Teach.md"))
        self.assertFalse(how_i_teach.looks_like_the_page("HOW I TEACH.MD"))
        self.assertFalse(how_i_teach.looks_like_the_page("How I Teach 1.txt"))
        self.assertFalse(how_i_teach.looks_like_the_page("Teaching Notes.md"))


class CourseOnDisk(unittest.TestCase):
    """A scratch course with the page at both reserved places and one near-miss."""

    def setUp(self):
        use_the_repository_contract()
        self.temp = tempfile.TemporaryDirectory()
        self.course_dir = Path(self.temp.name) / "ICS4U"
        self.section_dir = self.course_dir / "section1"
        self.section_dir.mkdir(parents=True)
        (self.course_dir / "Concepts").mkdir()
        (self.course_dir / "How I Teach.md").write_text("course page\n", encoding="utf-8")
        (self.section_dir / "HOW I TEACH.md").write_text("section page\n", encoding="utf-8")
        (self.course_dir / "Concepts" / "How I Teach.md").write_text("ordinary\n", encoding="utf-8")
        (self.course_dir / "How I Teach 1.md").write_text("duplicate\n", encoding="utf-8")
        (self.course_dir / "Key Links.md").write_text("links\n", encoding="utf-8")
        (self.section_dir / "index.md").write_text("front\n", encoding="utf-8")
        self.config_path = self.course_dir / "course_config.json"

    def tearDown(self):
        self.temp.cleanup()

    def write_config(self, config):
        self.config_path.write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")


class DiscoveryTests(CourseOnDisk):

    def test_discovery_never_lists_the_page_at_the_top_of_the_course(self):
        folders, files = build_site.discover_shared_items(self.course_dir)
        self.assertNotIn("How I Teach.md", files)
        self.assertIn("How I Teach 1.md", files, "a look-alike is an ordinary page")
        self.assertIn("Key Links.md", files)
        self.assertIn("Concepts", folders)

    def test_discovery_never_lists_the_page_at_the_top_of_a_section(self):
        _, files = build_site.discover_section_items(self.section_dir)
        self.assertNotIn("HOW I TEACH.md", files)


class PreflightTests(CourseOnDisk):

    def test_an_already_listed_page_is_dropped_and_written_back(self):
        # A course whose page predates the rule: discovery used to list it.
        self.write_config({
            "shared_folders": ["Concepts"],
            "shared_files": ["Key Links.md", "How I Teach.md"],
            "per_section_folders": [],
            "per_section_files": ["HOW I TEACH.md"],
        })
        with redirect_stdout(io.StringIO()):
            returned = build_site.preflight_update_course_config(
                self.course_dir, self.section_dir, self.config_path
            )
        written = json.loads(self.config_path.read_text(encoding="utf-8"))
        for config in (returned, written):
            self.assertNotIn("How I Teach.md", config["shared_files"])
            self.assertNotIn("HOW I TEACH.md", config["per_section_files"])
            self.assertIn("Key Links.md", config["shared_files"])

    def test_the_config_a_build_is_handed_without_a_write_drops_it_too(self):
        corrected = build_site._dropping_excluded_items({
            "shared_files": ["how i teach.md", "Key Links.md"],
            "per_section_files": ["How I Teach.md"],
        })
        self.assertEqual(corrected["shared_files"], ["Key Links.md"])
        self.assertEqual(corrected["per_section_files"], [])

    def test_the_copy_lists_are_filtered_where_they_are_read(self):
        kept, dropped = how_i_teach.keep_off_the_site(["A.md", "HOW I TEACH.MD", "How I Teach 1.md"])
        self.assertEqual(kept, ["A.md", "How I Teach 1.md"])
        self.assertEqual(dropped, ["HOW I TEACH.MD"])


class SweepTests(CourseOnDisk):

    def test_the_sweep_removes_the_page_from_the_top_of_the_content_only(self):
        content = Path(self.temp.name) / "content"
        (content / "Concepts").mkdir(parents=True)
        (content / "How I Teach.md").write_text("x", encoding="utf-8")
        (content / "Concepts" / "How I Teach.md").write_text("y", encoding="utf-8")
        (content / "index.md").write_text("z", encoding="utf-8")
        removed = build_site.how_i_teach.remove_from_content_root(content)
        self.assertEqual(removed, ["How I Teach.md"])
        self.assertFalse((content / "How I Teach.md").exists())
        self.assertTrue((content / "Concepts" / "How I Teach.md").exists(),
                        "inside a folder it is an ordinary page — the sweep is not recursive")
        self.assertTrue((content / "index.md").exists())
        # The teacher's own folder is never touched by the sweep.
        self.assertTrue((self.course_dir / "How I Teach.md").exists())


class AnnouncementTests(unittest.TestCase):

    def setUp(self):
        use_the_repository_contract()

    def said(self, **arguments):
        lines = []
        how_i_teach.announce(printer=lines.append, **arguments)
        return lines

    def test_a_page_found_is_said_once_with_no_marker(self):
        lines = self.said(course="ICS4U", section_number=1, found_here=True,
                          look_alikes=[], dropped_places=[])
        self.assertEqual(lines, [rule("keptOffTheWebsiteLine")])

    def test_nothing_found_says_nothing(self):
        self.assertEqual(self.said(course="ICS4U", section_number=1, found_here=False,
                                   look_alikes=[], dropped_places=[]), [])

    def test_a_look_alike_is_named(self):
        lines = self.said(course="ICS4U", section_number=1, found_here=False,
                          look_alikes=["How I Teach 1.md"], dropped_places=[])
        self.assertEqual(lines, [rule("lookAlikeLine").replace("{name}", "How I Teach 1")])

    def test_a_listed_page_dropped_prints_the_marker_the_app_reads(self):
        lines = self.said(course="ICS4U", section_number=2, found_here=True,
                          look_alikes=[], dropped_places=["How I Teach", "section2/How I Teach"])
        self.assertEqual(lines[0], rule("keptOffTheWebsiteLine"))
        prefix = rule("keptOffMarker", "prefix")
        self.assertTrue(lines[-1].startswith(prefix + " "), lines[-1])
        payload = json.loads(lines[-1][len(prefix):])
        self.assertEqual(payload, {"course": "ICS4U", "section": 2,
                                   "pages": ["How I Teach", "section2/How I Teach"]})

    def test_a_version_kept_by_undo_is_kept_off_the_website(self):
        """#1068: every case of howITeachPage.keptByUndo, through the copy
        list, the final sweep and what is said of a look-alike."""
        cases = rule("keptByUndo", "cases")
        self.assertGreaterEqual(len(cases), 8)
        for case in cases:
            name = case["name"]
            kept, dropped = how_i_teach.keep_off_the_site([name])
            self.assertEqual(dropped == [name], case["keptOffTheWebsite"], name)
            with tempfile.TemporaryDirectory() as folder:
                (Path(folder) / name).write_text("My own words.", encoding="utf-8")
                removed = how_i_teach.remove_from_content_root(Path(folder))
                self.assertEqual(removed == [name], case["keptOffTheWebsite"], name)
            if case["keptOffTheWebsite"]:
                self.assertFalse(how_i_teach.looks_like_the_page(name), name)
                self.assertFalse(how_i_teach.is_the_how_i_teach_page(name), name)

    def test_the_marker_matches_the_contracts_own_example(self):
        example = rule("keptOffMarker", "examples")[0]
        lines = self.said(course="ICS4U", section_number=1, found_here=True,
                          look_alikes=[], dropped_places=["How I Teach"])
        self.assertEqual(lines[-1], example)


def kept_rule(*keys):
    return contracts.section("shared-rules", "keptByUndoOffTheWebsite", *keys)


class TheCopyingIsDone(Exception):
    """The real build has copied everything a section's site is made from."""


class CopiesKeptByUndoTests(unittest.TestCase):
    """`keptByUndoOffTheWebsite` (#1068, rulings 211.11 and 218.1): a page or
    a folder kept by Undo is never on a class website, by any way of building,
    and stays where it is."""

    def setUp(self):
        use_the_repository_contract()
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.course = self.root / "courses" / "ICS3U"
        # The one Quartz file a build stops without (#1174).
        transformers = self.root / "quartz" / "quartz" / "plugins" / "transformers"
        transformers.mkdir(parents=True)
        (transformers / "ofm.ts").write_text(test_embeds_and_watcher.STOCK_OFM, encoding="utf-8")

    def write(self, place: str, text: str = "Half-typed words.\n") -> None:
        path = self.course / place
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def settings(self, **changes) -> None:
        settings = {"course_code": "ICS3U", "section_numbers": [1, 2], "shared_folders": ["Handouts"],
                    "per_section_folders": ["Classes"], "shared_files": [], "per_section_files": []}
        settings.update(changes)
        self.write("course_config.json", json.dumps(settings))
        self.write("section1/index.md", "---\ntitle: Home\n---\n")

    def build(self, build_only: bool) -> tuple:
        """The names in the site's pages, and what was said, from the REAL
        build_section_site as far as the end of its copying."""
        in_the_site = set()
        self.folders_in_the_site = set()

        def the_copying_is_done(content_root, *_):
            for path in content_root.rglob("*"):
                if path.is_file():
                    in_the_site.add(path.relative_to(content_root).as_posix())
                elif path.is_dir():
                    self.folders_in_the_site.add(path.relative_to(content_root).as_posix())
            raise TheCopyingIsDone()

        said = io.StringIO()
        with mock.patch.object(toolchain_paths, "COURSES_DIR", self.root / "courses"), \
                mock.patch.object(toolchain_paths, "WORK_DIR", self.root / "work"), \
                mock.patch.object(toolchain_paths, "QUARTZ_DIR", self.root / "quartz"), \
                mock.patch.object(build_site, "refuse_when_the_preview_address_is_another_previews"), \
                mock.patch.object(build_site, "process_frontmatter"), \
                mock.patch.object(build_site, "copy_the_section_front_page"), \
                mock.patch.object(build_site, "plan_coverage_maps", the_copying_is_done), \
                redirect_stdout(said):
            with self.assertRaises(TheCopyingIsDone):
                build_site.build_section_site("ICS3U", 1, False, False, True, build_only, host_os="mac")
        return in_the_site, said.getvalue()

    def markers(self, output: str) -> list:
        prefix = kept_rule("marker", "prefix")
        return [json.loads(line[len(prefix):]) for line in output.splitlines() if line.startswith(prefix)]

    def test_every_name_case(self):
        cases = kept_rule("nameCases")
        self.assertGreaterEqual(len(cases), 27)
        folders = 0
        for case in cases:
            is_a_folder = case.get("isAFolder", False)
            folders += 1 if is_a_folder else 0
            answer = how_i_teach.is_a_folder_kept_by_undo if is_a_folder else how_i_teach.is_a_copy_kept_by_undo
            with self.subTest(name=case["name"], is_a_folder=is_a_folder):
                self.assertEqual(answer(case["name"]), case["keptOffTheWebsite"])
        self.assertGreaterEqual(folders, 13)

    def test_the_fallbacks_are_the_contracts(self):
        self.assertEqual(how_i_teach._FALLBACK_KEPT_BY_UNDO_LINE, kept_rule("line"))
        self.assertEqual(how_i_teach._FALLBACK_KEPT_BY_UNDO_PREFIX, kept_rule("marker", "prefix"))

    def test_the_marker_is_the_contracts_own_example(self):
        for count, section, example in ((1, 1, 0), (3, 2, 1)):
            said = []
            how_i_teach.announce_copies_kept_by_undo("ICS3U", section, count, printer=said.append)
            self.assertEqual(said, [kept_rule("line"), kept_rule("marker", "examples")[example]])
        said = []
        how_i_teach.announce_copies_kept_by_undo("ICS3U", 1, 0, printer=said.append)
        self.assertEqual(said, [])

    def test_no_build_puts_a_kept_copy_in_the_site_wherever_it_is(self):
        kept = ["Outline (kept by Undo).md", "course_config (kept by Undo).json",
                "section1/index (kept by Undo).md", "section1/index (kept by Undo) 2.md",
                "Handouts/Lab (kept by Undo).md", "Handouts/Term 1/Lab (KEPT BY UNDO).MD",
                "section1/Classes/Unit 1, Day 3 (kept by Undo).md",
                "section1/Classes/Unit 1/Unit 1, Day 4 (kept by Undo) 2.md"]
        for build_only in (True, False):
            with self.subTest(build_only=build_only):
                self.settings()
                for place in kept:
                    self.write(place)
                for place in ("Outline.md", "Handouts/Lab.md", "section1/Notes.md",
                              "section1/Classes/Unit 1, Day 3.md"):
                    self.write(place, "Words.\n")
                in_the_site, said = self.build(build_only)
                for name in in_the_site:
                    self.assertNotIn("(kept by undo)", name.lower())
                for name in ("Outline.md", "Handouts/Lab.md", "Notes.md", "Classes/Unit 1, Day 3.md"):
                    self.assertIn(name, in_the_site)
                for place in kept:
                    self.assertEqual((self.course / place).read_text(encoding="utf-8"), "Half-typed words.\n")
                self.assertEqual(self.markers(said), [{"course": "ICS3U", "section": 1, "count": len(kept)}])
                self.assertEqual(said.count(kept_rule("line")), 1)
                self.assertNotIn("(kept by undo)", said.replace(kept_rule("line"), "").lower(), "no page is named")
                self.assertNotIn(rule("keptOffTheWebsiteLine"), said)
                self.assertNotIn(rule("keptOffMarker", "prefix"), said)

    def test_no_build_puts_a_kept_folder_in_the_site_wherever_it_is(self):
        """Ruling 218.1: the folder, with everything in it, each counted once."""
        kept = ["Labs (kept by Undo)", "section1/Labs (kept by Undo) 2", "Handouts/Term 1 (kept by Undo)",
                "Handouts/Term 2/Week 1 (KEPT BY UNDO)", "section1/Classes/Unit 1 (kept by Undo)",
                "section1/Classes/Unit 2/Notes (kept by Undo) 12", "section1 (kept by Undo)"]
        inside = ["index.md", "Old Page.md", "Diagrams/figure.svg", "Again (kept by Undo).md"]
        published = ["Outline.md", "Handouts/Term 1/Lab.md", "section1/Notes.md",
                     "section1/Classes/Unit 1/Unit 1, Day 3.md", "Unit 1 (kept by Undo) and more/Page.md"]
        for build_only in (True, False):
            with self.subTest(build_only=build_only):
                self.settings()
                for folder in kept:
                    for place in inside:
                        self.write(folder + "/" + place)
                for place in published:
                    self.write(place, "Words.\n")
                in_the_site, said = self.build(build_only)
                for name in in_the_site:
                    self.assertNotIn("(kept by undo)/", name.lower())
                    self.assertNotIn("(kept by undo) 2/", name.lower())
                    self.assertNotIn("(kept by undo) 12/", name.lower())
                    self.assertNotIn(name.split("/")[-1], ("Old Page.md", "figure.svg"))
                for place in published:
                    self.assertIn(place.removeprefix("section1/"), in_the_site)
                for folder in kept:
                    for place in inside:
                        self.assertEqual((self.course / folder / place).read_text(encoding="utf-8"),
                                         "Half-typed words.\n")
                self.assertEqual(self.markers(said), [{"course": "ICS3U", "section": 1, "count": len(kept)}])
                self.assertEqual(said.count(kept_rule("line")), 1)
                for word in ("Labs (", "Term 1 (", "Week 1 (", "Notes (", "section1 ("):
                    self.assertNotIn(word, said, "no folder is named")

    def test_the_folders_made_in_the_site_leave_no_empty_one_for_a_kept_folder(self):
        self.write("Handouts/Term 1 (kept by Undo)/Old Page.md")
        self.write("section1/Classes/Unit 1 (kept by Undo)/Old Page.md")
        self.settings()
        self.build(True)
        self.assertGreater(len(self.folders_in_the_site), 0)
        for name in self.folders_in_the_site:
            self.assertNotIn("kept by undo", name.lower())

    def test_a_kept_folder_the_settings_list_is_left_out_and_taken_off_every_list(self):
        self.write("Labs (kept by Undo)/Old Page.md")
        self.write("section1/Labs (kept by Undo)/Old Page.md")
        self.settings(shared_folders=["Handouts", "Labs (kept by Undo)"],
                      per_section_folders=["Classes", "Labs (kept by Undo)"],
                      expandable=["Handouts", "Labs (kept by Undo)"],
                      hidden=["Labs (kept by Undo)"])
        in_the_site, _ = self.build(True)
        self.assertNotIn("Labs (kept by Undo)/Old Page.md", in_the_site)
        path = self.course / "course_config.json"
        settings = json.loads(path.read_text(encoding="utf-8"))
        self.assertEqual(settings["shared_folders"], ["Handouts"])
        self.assertEqual(settings["per_section_folders"], ["Classes"])
        self.assertEqual(settings["expandable"], ["Handouts"])
        self.assertEqual(settings["hidden"], ["Labs (kept by Undo)"], "`hidden` is the teacher's")
        after_one_build = path.read_bytes()
        self.build(True)
        self.assertEqual(path.read_bytes(), after_one_build, "it is not found again")

    def test_a_kept_folder_only_expandable_lists_is_taken_off_it(self):
        self.settings(expandable=["Handouts", "Labs (kept by Undo)"])
        self.build(True)
        settings = json.loads((self.course / "course_config.json").read_text(encoding="utf-8"))
        self.assertEqual(settings["expandable"], ["Handouts"])

    def test_settings_the_preflight_gave_up_on_still_leave_a_kept_folder_out(self):
        corrected = build_site._dropping_excluded_items({
            "shared_folders": ["Handouts", "Labs (kept by Undo)"],
            "per_section_folders": ["Labs (kept by Undo) 2", "Classes"], "expandable": ["Labs (kept by Undo)"]})
        self.assertEqual(corrected, {"shared_folders": ["Handouts"], "per_section_folders": ["Classes"],
                                     "expandable": []})

    def test_a_kept_folder_an_earlier_build_copied_goes_at_the_next_build(self):
        self.write("Labs (kept by Undo)/Old Page.md")
        self.settings()
        with mock.patch.object(how_i_teach, "is_a_folder_kept_by_undo", return_value=False):
            before, _ = self.build(True)
        self.assertIn("Labs (kept by Undo)/Old Page.md", before)
        after, _ = self.build(True)
        self.assertNotIn("Labs (kept by Undo)/Old Page.md", after)

    def test_the_build_writes_no_note_in_a_kept_folder(self):
        """Its front page may still hold the note of the excluded folder it was."""
        start, end, note = build_site._get_excluded_note_config()
        words = f"---\ntitle: Labs\n---\n{start}\n{note}\n{end}\n"
        kept = ["Labs (kept by Undo)/index.md", "section1/Labs (kept by Undo)/index.md"]
        for place in kept + ["Labs/index.md"]:
            self.write(place, words)
        self.settings()
        self.build(True)
        self.assertNotIn(start, (self.course / "Labs/index.md").read_text(encoding="utf-8"),
                         "without this the check below proves nothing")
        for place in kept:
            self.assertEqual((self.course / place).read_text(encoding="utf-8"), words)

    def test_a_kept_copy_the_settings_list_is_left_out_and_taken_off_the_list(self):
        self.write("Outline (kept by Undo).md")
        self.write("section1/index (kept by Undo).md")
        self.settings(shared_files=["Outline (kept by Undo).md"],
                      per_section_files=["index (kept by Undo).md"])
        in_the_site, said = self.build(True)
        self.assertNotIn("Outline (kept by Undo).md", in_the_site)
        self.assertNotIn("index (kept by Undo).md", in_the_site)
        settings = json.loads((self.course / "course_config.json").read_text(encoding="utf-8"))
        self.assertEqual(settings["shared_files"], [])
        self.assertEqual(settings["per_section_files"], [])
        self.assertNotIn(rule("keptOffMarker", "prefix"), said, "it is no How I Teach page")

    def test_how_i_teachs_own_kept_version_is_said_in_its_own_words_only(self):
        self.write("How I Teach (kept by Undo).md")
        self.settings()
        in_the_site, said = self.build(True)
        self.assertNotIn("How I Teach (kept by Undo).md", in_the_site)
        self.assertIn(rule("keptOffTheWebsiteLine"), said)
        self.assertEqual(self.markers(said), [])

    def test_what_a_restore_keeps_is_beside_the_backups_and_never_built(self):
        self.write("../_backups/ICS3U/ICS3U before a restore 2026-12-24/Outline.md")
        self.write("../_backups/ICS3U/Section 1 before a restore 2026-12-24/index.md")
        self.write("Outline.md", "Words.\n")
        self.settings()
        in_the_site, _ = self.build(True)
        self.assertIn("Outline.md", in_the_site)
        for name in in_the_site:
            self.assertNotIn("before a restore", name)


if __name__ == "__main__":
    unittest.main()
