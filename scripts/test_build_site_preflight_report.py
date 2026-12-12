#!/usr/bin/env python3
"""
#899 U4d-4: a preview build reports its settings changes and writes none.

With `--report-preflight-changes`, the build's preflight writes nothing
inside the course (not course_config.json, not its backup, not an
excluded-folder note in an index.md), builds with exactly the settings its
write would have produced, and prints ONE line,
`PLANTOIR_PREFLIGHT_CHANGES: <json>`, shortened by `machine_line.listed`, naming every change it would have made.
No change, no line. Without the flag every run is as before.

Runs preflight directly, as test_preflight_exclusions.py does: no container.
"""
import contextlib
import hashlib
import io
import json
import re
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import contracts
import toolchain_paths

scripts_dir = Path(__file__).resolve().parent
if str(scripts_dir) not in sys.path:
    sys.path.insert(0, str(scripts_dir))

import build_site
import machine_line

MARKER = "PLANTOIR_PREFLIGHT_CHANGES:"
REPO = Path(__file__).resolve().parent.parent


def every_file(folder: Path) -> dict:
    """Every file under `folder`, by path inside it, with its bytes."""
    found = {}
    for path in sorted(folder.rglob("*")):
        if path.is_file():
            found[path.relative_to(folder).as_posix()] = path.read_bytes()
    return found


def spliced(read: bytes, page: dict) -> bytes:
    """The bytes a page holds once its splice is applied to the bytes read,
    as the app applies it (#899 U4d-5f). Fails the test when it does not fit."""
    start = page["from"]
    remove = page["remove"]
    if start < 0 or remove < 0 or start + remove > len(read):
        raise AssertionError(f"the splice does not fit {len(read)} bytes: {page}")
    return read[:start] + page["insert"].encode("utf-8") + read[start + remove:]


class PreflightReportTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        repo_contracts = REPO / "contracts"
        if repo_contracts.is_dir():
            toolchain_paths.CONTRACTS_DIR = repo_contracts
        contracts.reset_cache()

    def setUp(self):
        self.temp_dir = tempfile.TemporaryDirectory()
        self.base = Path(self.temp_dir.name)

    def tearDown(self):
        self.temp_dir.cleanup()

    # -- helpers --------------------------------------------------------------

    def make_course(self, name: str, settings: dict) -> Path:
        course = self.base / name / "ICS3U"
        (course / "section1").mkdir(parents=True)
        (course / "course_config.json").write_bytes(
            json.dumps(settings, indent=2).encode("utf-8") + b"\n")
        return course

    def put(self, course: Path, relative: str, text: str):
        path = course / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(text.encode("utf-8"))

    def run_preflight(self, course: Path, report: bool):
        """Runs the build's preflight; returns (settings it goes on with,
        everything it printed)."""
        config = course / "course_config.json"
        settings = build_site.BuildSettings.read_from(config)
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            if report:
                after = build_site.preflight_the_build_settings(
                    course, course / "section1", config, settings, report_changes=True)
            else:
                after = build_site.preflight_the_build_settings(
                    course, course / "section1", config, settings)
        return after, printed.getvalue()

    def report_lines(self, printed: str) -> list:
        lines = []
        for line in printed.splitlines():
            if line.startswith(MARKER):
                lines.append(line)
        return lines

    def the_report(self, printed: str) -> dict:
        lines = self.report_lines(printed)
        self.assertEqual(len(lines), 1, printed)
        self.assertTrue(lines[0].startswith(MARKER + " "), lines[0])
        return json.loads(lines[0][len(MARKER) + 1:])

    def a_course_missing_a_folder(self, name: str) -> Path:
        course = self.make_course(name, {
            "course_code": "ICS3U",
            "section_numbers": [1],
            "shared_folders": [],
            "shared_files": [],
            "per_section_folders": [],
            "per_section_files": [],
        })
        self.put(course, "Concepts/Loops.md", "---\ntitle: Loops\n---\nLoops.\n")
        return course

    def a_course_with_notes_to_change(self, name: str) -> Path:
        course = self.make_course(name, {
            "course_code": "ICS3U",
            "section_numbers": [1],
            "shared_folders": ["Tasks"],
            "shared_files": [],
            "per_section_folders": [],
            "per_section_files": [],
            "expandable": ["Tasks"],
            "excluded_items": {"shared": ["Old"], "per_section": ["Labs"]},
        })
        start, end, body = build_site._get_excluded_note_config()
        self.put(course, "Old/index.md", "---\ntitle: Old\n---\nOld body.\n")
        self.put(course, "section1/Labs/index.md", "Labs body.\n")
        self.put(course, "Tasks/index.md", f"---\ntitle: Tasks\n---\n{start}\n{body}\n{end}\nTasks body.\n")
        return course

    # -- 1: a settings change is reported, not written ----------------------

    def test_a_found_folder_is_reported_and_nothing_is_written(self):
        course = self.a_course_missing_a_folder("one")
        config_bytes = (course / "course_config.json").read_bytes()
        before = every_file(self.base)

        settings, printed = self.run_preflight(course, report=True)

        self.assertEqual(every_file(self.base), before, "a reporting preflight wrote inside the course")
        self.assertFalse((course / "course_config.backup.json").exists(), "a backup was made")
        self.assertIn("Concepts", settings.config["shared_folders"])
        report = self.the_report(printed)
        self.assertNotIn("pages", report)
        self.assertEqual(report["config"]["readSha"], hashlib.sha256(config_bytes).hexdigest())
        self.assertEqual(report["config"]["members"]["shared_folders"], {"before": [], "after": ["Concepts"]})
        self.assertEqual(report["config"]["members"]["expandable"], {"absentBefore": True, "after": ["Concepts"]})

    # -- 2: without the flag, today's write ----------------------------------

    def test_without_the_flag_the_write_and_backup_are_as_today(self):
        written = self.a_course_missing_a_folder("written")
        reported = self.a_course_missing_a_folder("reported")
        config_bytes = (written / "course_config.json").read_bytes()

        settings_written, printed = self.run_preflight(written, report=False)
        settings_reported, _ = self.run_preflight(reported, report=True)

        self.assertEqual(self.report_lines(printed), [], "a run without the flag printed a report")
        self.assertEqual((written / "course_config.backup.json").read_bytes(), config_bytes)
        self.assertEqual((written / "course_config.json").read_bytes(),
                         build_site._settings_file_bytes(settings_written.config))
        self.assertEqual(settings_written.file_bytes, (written / "course_config.json").read_bytes())
        self.assertEqual(settings_reported.config, settings_written.config,
                         "the reporting build goes on with other settings than the write leaves")
        self.assertEqual(settings_reported.file_bytes, settings_written.file_bytes)

    # -- 3: folder notes are reported, not written --------------------------

    def expected_note_texts(self, course: Path) -> dict:
        """What today's note functions write, run on a copy."""
        copy = self.base / "copy-of-notes"
        shutil.copytree(course, copy)
        start, end, body = build_site._get_excluded_note_config()
        with contextlib.redirect_stdout(io.StringIO()):
            build_site._apply_sentinel_note(copy / "Old" / "index.md", start, end, body)
            build_site._apply_sentinel_note(copy / "section1" / "Labs" / "index.md", start, end, body)
            build_site._remove_sentinel_note(copy / "Tasks" / "index.md", start, end)
        texts = {}
        for relative in ("Old/index.md", "section1/Labs/index.md", "Tasks/index.md"):
            texts[relative] = (copy / relative).read_text(encoding="utf-8")
        shutil.rmtree(copy)
        return texts

    def test_folder_notes_are_reported_and_no_page_is_written(self):
        course = self.a_course_with_notes_to_change("notes")
        expected = self.expected_note_texts(course)
        before = every_file(self.base)

        _, printed = self.run_preflight(course, report=True)

        self.assertEqual(every_file(self.base), before, "a reporting preflight wrote a folder note")
        report = self.the_report(printed)
        self.assertNotIn("config", report)
        found = {}
        for page in report["pages"]:
            found[page["path"]] = page
        self.assertEqual(sorted(found), sorted(expected))
        for relative, text in expected.items():
            read = (course / relative).read_bytes()
            self.assertEqual(sorted(found[relative]), ["from", "insert", "path", "readSha", "remove"], relative)
            self.assertEqual(spliced(read, found[relative]), text.encode("utf-8"), relative)
            self.assertEqual(found[relative]["readSha"],
                             hashlib.sha256((course / relative).read_bytes()).hexdigest(), relative)

    def test_without_the_flag_the_folder_notes_are_written_as_today(self):
        course = self.a_course_with_notes_to_change("notes-written")
        expected = self.expected_note_texts(course)

        _, printed = self.run_preflight(course, report=False)

        self.assertEqual(self.report_lines(printed), [])
        for relative, text in expected.items():
            self.assertEqual((course / relative).read_text(encoding="utf-8"), text, relative)

    # -- 3b: every page reaches the app, however long (#899 U4d-5f) ---------

    def a_course_excluding(self, name: str, pages: dict) -> Path:
        """A course whose settings exclude each shared folder in `pages`
        (folder name: its index.md text), so preflight notes each one."""
        course = self.make_course(name, {
            "course_code": "ICS3U",
            "section_numbers": [1],
            "shared_folders": [],
            "shared_files": [],
            "per_section_folders": [],
            "per_section_files": [],
            "expandable": [],
            "excluded_items": {"shared": sorted(pages), "per_section": []},
        })
        for folder, text in pages.items():
            self.put(course, f"{folder}/index.md", text)
        return course

    def written_texts(self, course: Path, folders) -> dict:
        """What today's writing preflight leaves in each folder's index.md,
        run on a copy, by path inside the course, as bytes."""
        copy = self.base / ("written-" + course.parent.name)
        shutil.copytree(course, copy)
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.preflight_the_build_settings(
                copy, copy / "section1", copy / "course_config.json",
                build_site.BuildSettings.read_from(copy / "course_config.json"))
        written = {}
        for folder in folders:
            written[f"{folder}/index.md"] = (copy / folder / "index.md").read_bytes()
        shutil.rmtree(copy)
        return written

    def assert_every_page_lands(self, course: Path, folders):
        expected = self.written_texts(course, folders)
        before = every_file(course)
        _, printed = self.run_preflight(course, report=True)
        self.assertEqual(every_file(course), before, "a reporting preflight wrote inside the course")
        report = self.the_report(printed)
        self.assertNotIn("more", report, "a page was left out of the line")
        found = {}
        for page in report["pages"]:
            found[page["path"]] = page
        self.assertEqual(sorted(found), sorted(expected))
        for relative, written in expected.items():
            read = (course / relative).read_bytes()
            self.assertEqual(found[relative]["readSha"], hashlib.sha256(read).hexdigest(), relative)
            self.assertEqual(spliced(read, found[relative]), written, relative)
        return report

    def test_a_long_page_and_a_short_page_both_reach_the_app(self):
        heading = "---\ntitle: Unit overview\n---\n"
        long_page = heading + ("Lesson notes for the unit. " * 160)[:4055 - len(heading)]
        self.assertEqual(len(long_page), 4055)
        course = self.a_course_excluding("long", {"A Unit": long_page, "B Short": "Short.\n"})
        report = self.assert_every_page_lands(course, ["A Unit", "B Short"])
        for page in report["pages"]:
            self.assertLess(len(page["insert"]), 1000, "the splice carries the note, not the page")

    def test_an_accented_page_name_in_both_spellings_is_spliced_in_bytes(self):
        composed = "\u00c9valuations"
        decomposed = "Re\u0301visions"
        course = self.a_course_excluding("accents", {
            composed: "---\ntitle: \u00c9valuations \u00e9t\u00e9\n---\nCaf\u00e9.\n",
            decomposed: "---\ntitle: Re\u0301visions\n---\nNo\u0308tes.\n",
        })
        report = self.assert_every_page_lands(course, [composed, decomposed])
        paths = []
        for page in report["pages"]:
            paths.append(page["path"])
        self.assertIn(composed + "/index.md", paths)
        self.assertIn(decomposed + "/index.md", paths)

    def test_a_note_taken_out_is_a_splice_that_removes_it(self):
        start, end, body = build_site._get_excluded_note_config()
        course = self.make_course("removed", {
            "course_code": "ICS3U", "section_numbers": [1], "shared_folders": ["Tasks"],
            "shared_files": [], "per_section_folders": [], "per_section_files": [],
            "expandable": ["Tasks"],
        })
        self.put(course, "Tasks/index.md",
                 "---\ntitle: T\u00e2ches\n---\n" + f"{start}\n{body}\n{end}\n" + "Body. " * 900)
        report = self.assert_every_page_lands(course, ["Tasks"])
        self.assertEqual(report["pages"][0]["insert"], "")
        self.assertGreater(report["pages"][0]["remove"], 0)

    # -- 3c: the note changes only its own bytes (#899 U4d-fixW) -------------

    def written_and_spliced(self, page: Path, body):
        """The bytes the ordinary write leaves in `page` (a body: the note
        put in; None: taken out), and the bytes the reported splice gives
        from the same bytes read. The page itself is left as it was."""
        start, end, _ = build_site._get_excluded_note_config()
        read = page.read_bytes()
        report = {}
        with contextlib.redirect_stdout(io.StringIO()):
            build_site._report_sentinel_note(page, page.parent, start, end, body, report)
            if body is not None:
                build_site._apply_sentinel_note(page, start, end, body)
            else:
                build_site._remove_sentinel_note(page, start, end)
        written = page.read_bytes()
        page.write_bytes(read)
        spliced_bytes = read
        for entry in build_site._pages_the_build_changes(report):
            spliced_bytes = spliced(read, entry)
        return written, spliced_bytes

    def test_a_page_with_crlf_line_ends_keeps_them_around_the_note(self):
        start, end, body = build_site._get_excluded_note_config()
        heading = b"---\r\ntitle: Unit overview\r\n---\r\n"
        rest = "Lesson one.\r\n\r\nCafé notes.\r\n".encode("utf-8")
        note = f"{start}\n{body}\n{end}".encode("utf-8") + b"\n\n"
        page = self.base / "Unit" / "index.md"
        page.parent.mkdir(parents=True)

        page.write_bytes(heading + rest)
        written, spliced_bytes = self.written_and_spliced(page, body)
        self.assertEqual(written, heading + note + rest, "putting the note in changed the page's own bytes")
        self.assertEqual(spliced_bytes, written, "the splice and the ordinary write differ")

        page.write_bytes(heading + note + rest)
        written, spliced_bytes = self.written_and_spliced(page, None)
        self.assertEqual(written, heading + rest, "taking the note out changed the page's own bytes")
        self.assertEqual(spliced_bytes, written, "the splice and the ordinary write differ")

    def test_the_ordinary_write_never_translates_line_ends(self):
        """A text-mode write turns every LF into CR LF on Windows. Here every
        text-mode write through `Path.write_text` does so on any platform, so
        a note write that goes through one is caught on the Mac too."""
        _, _, body = build_site._get_excluded_note_config()
        page = self.base / "Plain" / "index.md"
        page.parent.mkdir(parents=True)
        page.write_bytes(b"---\ntitle: Plain\n---\nBody.\n")
        original_write_text = Path.write_text

        def write_text_as_windows_does(path, text, *arguments, **keywords):
            return original_write_text(path, text.replace("\n", "\r\n"), *arguments, **keywords)

        with mock.patch.object(Path, "write_text", write_text_as_windows_does):
            written, spliced_bytes = self.written_and_spliced(page, body)
            self.assertNotIn(b"\r", written, "the ordinary write translated the page's line ends")
            self.assertEqual(spliced_bytes, written, "the splice and the ordinary write differ")
            page.write_bytes(written)
            removed, spliced_bytes = self.written_and_spliced(page, None)
            self.assertEqual(removed, b"---\ntitle: Plain\n---\nBody.\n")
            self.assertEqual(spliced_bytes, removed, "the splice and the ordinary write differ")

    # -- 4: nothing to change ------------------------------------------------

    def test_nothing_to_change_prints_no_line_and_writes_nothing(self):
        course = self.a_course_missing_a_folder("settled")
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.preflight_the_build_settings(
                course, course / "section1", course / "course_config.json",
                build_site.BuildSettings.read_from(course / "course_config.json"))
        before = every_file(self.base)

        settings, printed = self.run_preflight(course, report=True)

        self.assertEqual(self.report_lines(printed), [], printed)
        self.assertEqual(every_file(self.base), before)
        self.assertEqual(settings.file_bytes, (course / "course_config.json").read_bytes())

    # -- 5: the line --------------------------------------------------------

    def test_the_line_is_one_line_of_json_naming_the_settings_the_build_uses(self):
        course = self.a_course_missing_a_folder("line")
        (course / "notes.md").write_bytes(b"---\ntitle: Notes\n---\n")

        settings, printed = self.run_preflight(course, report=True)

        lines = self.report_lines(printed)
        self.assertEqual(len(lines), 1)
        payload = lines[0][len(MARKER) + 1:]
        report = json.loads(payload)
        self.assertEqual(lines[0], machine_line.text(MARKER, report), "machine_line's one form")
        self.assertRegex(MARKER, r"^PLANTOIR_[A-Z_]+:$", "a machine line the console never shows")
        members = report["config"]["members"]
        self.assertEqual(sorted(members), ["expandable", "shared_files", "shared_folders"])
        for key, change in members.items():
            self.assertEqual(change["after"], settings.config[key], key)

    def test_a_report_too_long_for_the_cap_keeps_the_first_pages_that_fit(self):
        pages = []
        for number in range(1, 41):
            pages.append({"path": f"Folder {number}/index.md", "readSha": "a" * 64,
                          "from": 27, "remove": 0, "insert": "> [!NOTE]\n> " + "x" * 300 + "\n\n"})
        report = {"config": {"readSha": "b" * 64, "members": {"expandable": {"before": [], "after": ["Folder 1"]}}},
                  "pages": pages}
        limit = 4000
        line = build_site.preflight_changes_line(report, limit)
        self.assertLessEqual(len(line), limit)
        payload = json.loads(line[len(MARKER) + 1:])
        kept = len(payload["pages"])
        self.assertGreater(kept, 0)
        self.assertLess(kept, 40)
        self.assertEqual(payload["pages"], pages[:kept], "the FIRST pages are kept")
        self.assertEqual(payload["count"], 40)
        self.assertEqual(payload["more"], 40 - kept)
        self.assertEqual(payload["config"], report["config"], "the settings are carried whole")
        short = build_site.preflight_changes_line({"pages": pages[:2]}, limit)
        self.assertNotIn("count", json.loads(short[len(MARKER) + 1:]), "a line that fits is whole")

    def test_a_page_too_long_to_carry_never_holds_back_the_pages_after_it(self):
        # A page's splice carries only the note (#899 U4d-fixW), so here the
        # long entry is a note put into a folder with a very long name, and
        # the cap is set just below that entry alone. The short entries are
        # notes taken out (an empty insert), which fit together under it.
        start, end, body = build_site._get_excluded_note_config()
        # About 100 characters: long enough to stand out from the short
        # entries, short enough that the page's path under a Windows temporary
        # folder stays well under 240 characters (no long-path setting needed).
        long_name = "Long " + "unit name " * 9 + "end"
        # Shared folders are reported before section folders, so the long page
        # (shared) is listed first and the short ones (in section1) after it.
        course = self.make_course("long-name", {
            "course_code": "ICS3U", "section_numbers": [1], "shared_folders": [],
            "shared_files": [], "per_section_folders": ["B", "C", "D"], "per_section_files": [],
            "expandable": ["B", "C", "D"],
            "excluded_items": {"shared": [long_name], "per_section": []},
        })
        self.put(course, f"{long_name}/index.md", "---\ntitle: Unit\n---\nLesson notes.\n")
        short_folders = []
        for name in ["B", "C", "D"]:
            self.put(course, f"section1/{name}/index.md", f"{start}\n{body}\n{end}\n{name}.\n")
            short_folders.append(f"section1/{name}")
        expected = self.written_texts(course, short_folders)

        _, printed = self.run_preflight(course, report=True)
        whole = self.the_report(printed)
        self.assertNotIn("more", whole)
        long_entry = whole["pages"][0]
        self.assertEqual(long_entry["path"], f"{long_name}/index.md")
        base = {}
        if "config" in whole:
            base["config"] = whole["config"]
        alone = dict(base)
        alone["pages"] = [long_entry]
        cap = len(build_site.machine_line.text(MARKER, alone)) - 1
        shorts = dict(base)
        shorts["pages"] = whole["pages"][1:]
        shorts["count"] = 4
        shorts["more"] = 1
        self.assertLess(len(build_site.machine_line.text(MARKER, shorts)), cap,
                        "the test's short pages must fit together under the cap")

        with mock.patch.object(build_site.machine_line, "max_characters", lambda: cap):
            _, printed = self.run_preflight(course, report=True)
        report = self.the_report(printed)
        carried = {}
        for page in report["pages"]:
            carried[page["path"]] = page
        self.assertEqual(sorted(carried), sorted(expected), "the short pages after it are carried")
        self.assertEqual(report["count"], 4)
        self.assertEqual(report["more"], 1, "the long page is counted, not carried")
        for relative, written in expected.items():
            read = (course / relative).read_bytes()
            self.assertEqual(spliced(read, carried[relative]), written, relative)

    def test_an_entry_that_alone_cannot_fit_goes_to_the_end_of_the_list(self):
        short_pages = []
        for number in range(1, 4):
            short_pages.append({"path": f"Folder {number}/index.md", "readSha": "a" * 64,
                                "from": 0, "remove": 0, "insert": "note"})
        too_long = {"path": "Long/index.md", "readSha": "c" * 64,
                    "from": 0, "remove": 9000, "insert": "y" * 9000}
        limit = 4000
        line = build_site.preflight_changes_line({"pages": [too_long] + short_pages}, limit)
        self.assertLessEqual(len(line), limit)
        payload = json.loads(line[len(MARKER) + 1:])
        self.assertEqual(payload["pages"], short_pages)
        self.assertEqual(payload["count"], 4)
        self.assertEqual(payload["more"], 1)

    def test_an_entry_that_fits_only_without_count_and_more_goes_to_the_end(self):
        # The 5g review's LOW 1: a page whose own line is exactly the cap
        # without `count` and `more` cannot be carried in a shortened line,
        # which always holds them; it must not hold back the pages after it.
        limit = 4000
        edge = {"path": "Edge/index.md", "readSha": "d" * 64, "from": 0, "remove": 0, "insert": ""}
        bare = len(machine_line.text(MARKER, {"pages": [edge]}))
        edge["insert"] = "y" * (limit - bare)
        self.assertEqual(len(machine_line.text(MARKER, {"pages": [edge]})), limit)
        short_pages = []
        for number in range(1, 4):
            short_pages.append({"path": f"Folder {number}/index.md", "readSha": "a" * 64,
                                "from": 0, "remove": 0, "insert": "note"})
        too_long = {"path": "Long/index.md", "readSha": "c" * 64,
                    "from": 0, "remove": 9000, "insert": "y" * 9000}
        line = build_site.preflight_changes_line({"pages": [edge] + short_pages + [too_long]}, limit)
        self.assertLessEqual(len(line), limit)
        payload = json.loads(line[len(MARKER) + 1:])
        self.assertEqual(payload["pages"], short_pages, "the short pages are carried")
        self.assertEqual(payload["count"], 5)
        self.assertEqual(payload["more"], 2)

    # -- 6: preview.sh passes the flag through -------------------------------

    def test_preview_sh_passes_the_flag_to_the_build(self):
        script = (REPO / "preview.sh").read_text(encoding="utf-8")
        self.assertTrue("--report-preflight-changes)" in script, "preview.sh's argument loop does not take the flag")
        self.assertRegex(script, r'\n    --report-preflight-changes\)\n      REPORT_PREFLIGHT_CHANGES="--report-preflight-changes"\n      ;;\n')
        self.assertIn('REPORT_PREFLIGHT_CHANGES=""\n', script)
        call = re.search(r"/opt/scripts/build_site\.py \\\n(.*?)\$MODE_FLAG", script, re.DOTALL)
        self.assertIsNotNone(call)
        self.assertIn("  $REPORT_PREFLIGHT_CHANGES \\\n", call.group(1))

    def test_the_builder_reads_the_flag(self):
        source = (scripts_dir / "build_site.py").read_text(encoding="utf-8")
        self.assertTrue('parser.add_argument("--report-preflight-changes", action="store_true"' in source,
                        "build_site.py's arguments do not take the flag")
        self.assertTrue("report_preflight_changes=args.report_preflight_changes" in source,
                        "main does not hand the flag to the build")


if __name__ == "__main__":
    unittest.main()
