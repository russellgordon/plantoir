#!/usr/bin/env python3
"""
`contracts/shared-rules.json` -> `folderNotOpened` (#870, ruling 209.23): a
deploy never sends a website that is missing a folder Plantoir could not open.

Every `whichFolders` case is laid out as a real course, its folders really
closed, and built by the REAL `build_section_site` as far as the section's
own folders. Before #870 the shared folders were copied by a walk that passed
over a closed folder without a word, so the build went on without its pages.

Stdlib only, plus what `build_site` imports.
"""

import contextlib
import io
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True

import contracts
import toolchain_paths

REPO = Path(__file__).resolve().parent.parent
if (REPO / "contracts").is_dir():
    toolchain_paths.CONTRACTS_DIR = REPO / "contracts"
contracts.reset_cache()

import build_site  # noqa: E402

CAN_CLOSE_A_FOLDER = os.name != "nt" and os.geteuid() != 0


def rule(*keys):
    return contracts.section("shared-rules", "folderNotOpened", *keys)


class TheCopyingWasReached(Exception):
    """The build got past the shared folders, with no closed folder said."""


class AWebsiteBuiltForADeploy(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.course = self.root / "courses" / "ICS3U"
        self.content = None
        (self.root / "quartz").mkdir()

    def lay_out(self, case: dict) -> None:
        shared, own = [], []
        for place in case["folders"]:
            folder = self.course / place
            folder.mkdir(parents=True, exist_ok=True)
            (folder / "A Page.md").write_text("---\ntitle: A Page\n---\nWords.\n", encoding="utf-8")
            parts = place.split("/")
            if parts[0] == "section1":
                own.append(parts[1])
            elif not parts[0].startswith("section") and parts[0] != "Media" \
                    and parts[0] not in case.get("unlisted", []):
                shared.append(parts[0])
        (self.course / "section1" / "index.md").write_text("---\ntitle: Home\n---\n", encoding="utf-8")
        (self.course / "course_config.json").write_text(json.dumps({
            "course_code": "ICS3U", "section_numbers": [1, 2],
            "shared_folders": sorted(set(shared)), "per_section_folders": sorted(set(own)),
            "excluded_items": case.get("excluded", {}),
        }), encoding="utf-8")

    def close(self, place: str) -> None:
        folder = self.course / place
        folder.chmod(0)
        self.addCleanup(folder.chmod, 0o755)

    def build(self, build_only=True, host_os="mac"):
        """What was printed, and how the build ended: its exit status, or
        None when it went on to the section's own folders."""
        def the_copying_was_reached(section_dir, content_root, *_):
            self.content = content_root
            raise TheCopyingWasReached()

        said = io.StringIO()
        with mock.patch.object(toolchain_paths, "COURSES_DIR", self.root / "courses"), \
                mock.patch.object(toolchain_paths, "WORK_DIR", self.root / "work"), \
                mock.patch.object(toolchain_paths, "QUARTZ_DIR", self.root / "quartz"), \
                mock.patch.object(build_site, "refuse_when_the_preview_address_is_another_previews"), \
                mock.patch.object(build_site, "copy_the_per_section_folders", the_copying_was_reached), \
                contextlib.redirect_stdout(said):
            try:
                build_site.build_section_site("ICS3U", 1, False, False, True, build_only, host_os=host_os)
                ending = "returned"
            except TheCopyingWasReached:
                ending = None
            except SystemExit as stopped:
                ending = stopped.code
        return said.getvalue(), ending

    def markers(self, output: str) -> list:
        prefix = rule("marker", "prefix")
        found = []
        for line in output.splitlines():
            if line.startswith(prefix):
                found.append(json.loads(line[len(prefix):]))
        return found

    @unittest.skipUnless(CAN_CLOSE_A_FOLDER, "this account can open every folder, or permissions are not set this way")
    def test_every_case(self):
        self.assertGreaterEqual(len(rule("whichFolders", "cases")), 12)
        for case in rule("whichFolders", "cases"):
            with self.subTest(case=case["name"]):
                self.setUp()
                self.lay_out(case)
                for place in case["closed"]:
                    self.close(place)
                settings_before = (self.course / "course_config.json").read_bytes()
                output, ending = self.build()
                if case["expect"] is None:
                    self.assertIsNone(ending, output)
                    self.assertEqual(self.markers(output), [])
                    continue
                self.assertEqual(ending, 1, "the build went on without the folder")
                self.assertEqual(self.markers(output),
                                 [{"course": "ICS3U", "section": 1, "folder": case["expect"]}])
                name = case["expect"].split("/")[-1]
                self.assertIn("❌ " + rule("words", "reason").replace("{folder}", name) + "\n", output)
                self.assertIn("   " + rule("words", "advice", "mac") + "\n", output)
                self.assertEqual((self.course / "course_config.json").read_bytes(), settings_before,
                                 "a stopped build changed the course")

    @unittest.skipUnless(CAN_CLOSE_A_FOLDER, "this account can open every folder, or permissions are not set this way")
    def test_a_serving_preview_is_as_before(self):
        # What a preview says of such a folder is not settled.
        self.lay_out({"folders": ["Handouts", "section1/All Classes"]})
        self.close("Handouts")
        output, ending = self.build(build_only=False)
        self.assertIsNone(ending)
        self.assertEqual(self.markers(output), [])

    def test_a_computer_with_no_ruled_advice_is_told_the_reason_alone(self):
        self.lay_out({"folders": ["Handouts", "section1/All Classes"]})
        with mock.patch.object(build_site, "folder_that_cannot_be_opened", return_value="Handouts"):
            output, ending = self.build(host_os="windows")
        self.assertEqual(ending, 1)
        self.assertIn(rule("words", "reason").replace("{folder}", "Handouts"), output)
        self.assertNotIn("Finder", output)


class WhenAFolderCannotBeOpened(unittest.TestCase):
    """The error the computer gives does not decide (measured in the mac's
    website builder: a closed folder inside another is "not there")."""

    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.course = Path(temporary.name) / "ICS3U"
        (self.course / "Handouts" / "Labs").mkdir(parents=True)

    def answer_when_opening_labs_raises(self, error: OSError, gone=False):
        real_scandir = os.scandir

        def scandir(folder):
            if Path(folder).name == "Labs":
                if gone:
                    os.rmdir(folder)
                raise error
            return real_scandir(folder)

        with mock.patch.object(build_site.os, "scandir", scandir):
            return build_site.folder_that_cannot_be_opened(self.course, 1, {})

    def test_whatever_the_error_while_its_folder_still_lists_it(self):
        for error in (PermissionError(13, "Permission denied"), FileNotFoundError(2, "No such file or directory"),
                      OSError(5, "Input/output error")):
            with self.subTest(error=error):
                self.assertEqual(self.answer_when_opening_labs_raises(error), "Handouts/Labs")

    def test_a_folder_that_has_gone_is_not_one(self):
        self.assertIsNone(self.answer_when_opening_labs_raises(FileNotFoundError(2, "gone"), gone=True))


if __name__ == "__main__":
    unittest.main()
