#!/usr/bin/env python3
"""
#899 U4d-4: a preview build reports its settings changes and writes none.

With `--report-preflight-changes <file>`, the build's preflight writes
nothing inside the course (not course_config.json, not its backup, not an
excluded-folder note in an index.md), builds with exactly the settings its
write would have produced, writes its whole report (every change it would
have made, nothing left out) as one JSON file at exactly `<file>`, and
prints ONE short line, `PLANTOIR_PREFLIGHT_CHANGES: {"sha256": <hex>}`,
whose length does not depend on the report (#899 U4d-P1). No change, no
file, no line. Without the flag every run is as before.

Runs preflight directly, as test_preflight_exclusions.py does: no container.
"""
import contextlib
import hashlib
import io
import json
import os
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
import launcher_test_trail  # noqa: E402,F401  every launcher run here keeps its trail in a temp folder (#738)
import machine_line
from test_deploy_sh_questions import HAS_BASH  # noqa: E402
from test_port_blocks import BASH  # noqa: E402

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
        # The builds folder the app names the report in: outside the course
        # and outside `base`, whose files several tests hold unchanged.
        self.builds_dir = tempfile.TemporaryDirectory()

    def tearDown(self):
        self.temp_dir.cleanup()
        self.builds_dir.cleanup()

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

    def report_file(self) -> Path:
        """Where the app names the report: a builds folder outside the course."""
        return Path(self.builds_dir.name) / "preview-report.json"

    def run_preflight(self, course: Path, report: bool, report_file: Path = None):
        """Runs the build's preflight; returns (settings it goes on with,
        everything it printed)."""
        config = course / "course_config.json"
        settings = build_site.BuildSettings.read_from(config)
        printed = io.StringIO()
        if report and report_file is None:
            report_file = self.report_file()
        with contextlib.redirect_stdout(printed):
            if report:
                after = build_site.preflight_the_build_settings(
                    course, course / "section1", config, settings, report_changes=report_file)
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

    def the_report(self, printed: str, report_file: Path = None) -> dict:
        """The one line's file, read whole: the line names the file's SHA-256."""
        lines = self.report_lines(printed)
        self.assertEqual(len(lines), 1, printed)
        self.assertTrue(lines[0].startswith(MARKER + " "), lines[0])
        line = json.loads(lines[0][len(MARKER) + 1:])
        self.assertEqual(sorted(line), ["sha256"], lines[0])
        if report_file is None:
            report_file = self.report_file()
        data = report_file.read_bytes()
        self.assertEqual(line["sha256"], hashlib.sha256(data).hexdigest(), "the line names the file's bytes")
        return json.loads(data.decode("utf-8"))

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
        self.assertNotIn("more", report, "a page was left out of the report")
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

        report_file = self.report_file()
        before = every_file(self.base)
        settings, printed = self.run_preflight(course, report=True, report_file=report_file)

        self.assertEqual(self.report_lines(printed), [], printed)
        self.assertFalse(report_file.exists(), "no change, but a report file was written")
        self.assertEqual(every_file(self.base), before)
        self.assertEqual(settings.file_bytes, (course / "course_config.json").read_bytes())

    # -- 5: the line --------------------------------------------------------

    def test_the_line_is_one_line_of_json_naming_the_settings_the_build_uses(self):
        course = self.a_course_missing_a_folder("line")
        (course / "notes.md").write_bytes(b"---\ntitle: Notes\n---\n")

        settings, printed = self.run_preflight(course, report=True)

        report = self.the_report(printed)
        lines = self.report_lines(printed)
        self.assertEqual(lines[0], machine_line.text(MARKER, {"sha256": hashlib.sha256(
            self.report_file().read_bytes()).hexdigest()}), "machine_line's one form")
        self.assertRegex(MARKER, r"^PLANTOIR_[A-Z_]+:$", "a machine line the console never shows")
        members = report["config"]["members"]
        self.assertEqual(sorted(members), ["expandable", "shared_files", "shared_folders"])
        for key, change in members.items():
            self.assertEqual(change["after"], settings.config[key], key)

    # -- 5b: the whole report goes to the file; the line stays short (#899 U4d-P1)

    def a_report_of(self, count: int) -> dict:
        """A build's report as the build fills it: `count` pages, each read
        as one text and left as another, the settings, and one console
        sentence."""
        pending = {}
        for number in range(1, count + 1):
            read = f"---\ntitle: Caf\u00e9 {number}\n---\nBody.\n".encode("utf-8")
            text = f"---\ntitle: Caf\u00e9 {number}\n---\n> [!NOTE]\n> Caf\u00e9 is not on the website.\n\nBody.\n"
            pending[f"Folder {number}/index.md"] = {"read": read, "text": text}
        return {"config": {"readSha": "b" * 64, "members": {"expandable": {"before": [], "after": ["Folder 1"]}}},
                "pending": pending,
                "console": ["\U0001f4c6 Gave 3 of your page(s) the date of the first class that links to them."]}

    def write_report(self, report: dict, report_file: Path):
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            build_site.print_the_build_changes(report, report_file)
        return printed.getvalue()

    def test_the_file_holds_every_page_and_the_line_only_its_sha(self):
        lengths = []
        for count in (1, 72):
            report_file = self.base / "builds" / f"report-{count}.json"
            report_file.parent.mkdir(exist_ok=True)
            printed = self.write_report(self.a_report_of(count), report_file)
            lines = self.report_lines(printed)
            self.assertEqual(len(lines), 1, printed)
            self.assertEqual(printed, lines[0] + "\n", "the line is all that is printed")
            data = report_file.read_bytes()
            digest = hashlib.sha256(data).hexdigest()
            self.assertEqual(lines[0], machine_line.text(MARKER, {"sha256": digest}))
            self.assertEqual(lines[0], MARKER + " " + json.dumps({"sha256": digest}))
            whole = json.loads(data.decode("utf-8"))
            self.assertEqual(len(whole["pages"]), count, "every page is in the file")
            self.assertEqual(whole["config"]["readSha"], "b" * 64)
            self.assertEqual(whole["console"], self.a_report_of(count)["console"])
            for word in ("count", "more"):
                self.assertNotIn(word, whole)
                self.assertNotIn(word, lines[0])
            for number in range(1, count + 1):
                self.assertEqual(whole["pages"][number - 1]["path"], f"Folder {number}/index.md", "in order")
            lengths.append(len(lines[0]))
        self.assertEqual(lengths[0], lengths[1], "the line's length does not depend on the report")

    def test_the_file_is_utf_8_bytes_written_under_a_temporary_name_and_renamed(self):
        report_file = self.base / "builds" / "report.json"
        report_file.parent.mkdir()
        renames = []
        original_replace = build_site.os.replace
        original_write_text = Path.write_text

        def replace_and_record(source, target):
            renames.append((Path(source).name, Path(target)))
            return original_replace(source, target)

        def write_text_as_windows_does(path, text, *arguments, **keywords):
            return original_write_text(path, text.replace("\n", "\r\n"), *arguments, **keywords)

        report = self.a_report_of(2)
        with mock.patch.object(build_site.os, "replace", replace_and_record), \
                mock.patch.object(Path, "write_text", write_text_as_windows_does):
            self.write_report(report, report_file)
        self.assertEqual(renames, [(f"report.json.tmp-{os.getpid()}", report_file)])
        whole = json.loads(report_file.read_bytes().decode("utf-8"))
        self.assertEqual(report_file.read_bytes(), json.dumps(whole, ensure_ascii=False).encode("utf-8"),
                         "the file is json.dumps(ensure_ascii=False) as UTF-8 bytes, line ends untouched")
        self.assertIn("\u00e9", report_file.read_bytes().decode("utf-8"))
        self.assertEqual(sorted(path.name for path in report_file.parent.iterdir()), ["report.json"])

    def test_a_file_that_cannot_be_written_gives_no_line_and_the_build_goes_on(self):
        course = self.a_course_missing_a_folder("unwritable")
        missing = self.base / "no such folder" / "report.json"
        settings, printed = self.run_preflight(course, report=True, report_file=missing)
        self.assertEqual(self.report_lines(printed), [], printed)
        self.assertFalse(missing.parent.exists())
        self.assertIn("Concepts", settings.config["shared_folders"], "the build goes on with its settings")

        builds = self.base / "builds"
        builds.mkdir()
        a_folder = builds / "report.json"
        a_folder.mkdir()
        printed = self.write_report(self.a_report_of(3), a_folder)
        self.assertEqual(self.report_lines(printed), [], printed)
        self.assertEqual(printed, "", "the failure path says nothing")
        self.assertEqual(sorted(path.name for path in builds.iterdir()), ["report.json"],
                         "the temporary file is not left behind")

    # -- 6: preview.sh passes the flag through -------------------------------

    def test_preview_sh_passes_the_flag_to_the_build(self):
        script = (REPO / "preview.sh").read_text(encoding="utf-8")
        self.assertTrue("--report-preflight-changes)" in script, "preview.sh's argument loop does not take the flag")
        self.assertIn(
            '\n    --report-preflight-changes)\n'
            '      if [[ $# -lt 2 ]]; then echo "\u274c --report-preflight-changes requires a value"; exit 1; fi\n'
            '      REPORT_PREFLIGHT_ARGS=("--report-preflight-changes" "$2")\n'
            '      shift\n'
            '      ;;\n', script)
        self.assertIn('REPORT_PREFLIGHT_ARGS=()\n', script)
        self.assertNotIn("$REPORT_PREFLIGHT_CHANGES", script, "the path would split at its space")
        call = re.search(r"/opt/scripts/build_site\.py \\\n(.*?)\$MODE_FLAG", script, re.DOTALL)
        self.assertIsNotNone(call)
        self.assertIn('  ${REPORT_PREFLIGHT_ARGS[@]+"${REPORT_PREFLIGHT_ARGS[@]}"} \\\n', call.group(1))

    @unittest.skipUnless(HAS_BASH, "no bash here to run the launcher's argument loop")
    def test_preview_sh_hands_the_build_the_flag_and_the_path_as_two_words(self):
        """The argument loop and the expansion, run by bash itself (macOS's
        bash 3.2 included) under `set -u`: a path with a space arrives as
        one word, no value is refused, and no flag passes nothing."""
        # The .sh launchers run on a Mac only; Windows runs preview.ps1, so
        # this is skipped off POSIX, as test_launcher_tests_keep_their_trail
        # skips its run of a launcher's function.
        if os.name != "posix":
            self.skipTest("the .sh launchers run on a Mac only")
        import subprocess
        script = (REPO / "preview.sh").read_text(encoding="utf-8")
        case = re.search(r"\n(    --report-preflight-changes\)\n.*?\n      ;;\n)", script, re.DOTALL).group(1)
        expansion = '${REPORT_PREFLIGHT_ARGS[@]+"${REPORT_PREFLIGHT_ARGS[@]}"}'
        probe = ("set -u\nREPORT_PREFLIGHT_ARGS=()\nwhile [[ $# -gt 0 ]]; do\n  case \"$1\" in\n" + case
                 + "  esac\n  shift\ndone\nfor word in " + expansion + "; do printf '<%s>' \"$word\"; done\necho\n")
        def run(*arguments):
            return subprocess.run([BASH, "-c", probe, "probe"] + list(arguments),
                                  capture_output=True, text=True)
        path = "/Users/t/Library/Application Support/Plantoir/builds/x/report.json"
        taken = run("--report-preflight-changes", path)
        self.assertEqual(taken.returncode, 0, taken.stderr)
        self.assertEqual(taken.stdout, f"<--report-preflight-changes><{path}>\n")
        refused = run("--report-preflight-changes")
        self.assertEqual(refused.returncode, 1)
        self.assertIn("--report-preflight-changes requires a value", refused.stdout)
        nothing = run()
        self.assertEqual(nothing.returncode, 0, nothing.stderr)
        self.assertEqual(nothing.stdout, "\n")

    def test_the_builder_reads_the_flag(self):
        source = (scripts_dir / "build_site.py").read_text(encoding="utf-8")
        self.assertTrue('parser.add_argument("--report-preflight-changes", metavar="FILE", default=None' in source,
                        "build_site.py's arguments do not take the flag")
        self.assertTrue("report_preflight_changes=args.report_preflight_changes" in source,
                        "main does not hand the flag to the build")


if __name__ == "__main__":
    unittest.main()
