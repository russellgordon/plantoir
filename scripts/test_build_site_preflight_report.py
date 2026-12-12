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
            self.assertEqual(found[relative]["text"], text, relative)
            self.assertEqual(found[relative]["readSha"],
                             hashlib.sha256((course / relative).read_bytes()).hexdigest(), relative)

    def test_without_the_flag_the_folder_notes_are_written_as_today(self):
        course = self.a_course_with_notes_to_change("notes-written")
        expected = self.expected_note_texts(course)

        _, printed = self.run_preflight(course, report=False)

        self.assertEqual(self.report_lines(printed), [])
        for relative, text in expected.items():
            self.assertEqual((course / relative).read_text(encoding="utf-8"), text, relative)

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
                          "text": "---\ntitle: A long page\n---\n" + "x" * 300})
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
