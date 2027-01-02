#!/usr/bin/env python3
"""
`contracts/shared-rules.json` -> `folderNotOpened` (#870, rulings 209.23,
211.3 and 211.4): no deploy and no preview goes on without a folder Plantoir
could not open, and it says which one.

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
import subprocess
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
import test_embeds_and_watcher  # noqa: E402


def icacls(folder, *rule: str) -> None:
    """Changes who may list a folder on Windows; a refusal is raised with icacls's own words."""
    ran = subprocess.run(["icacls", str(folder), *rule], capture_output=True, text=True, errors="replace")
    if ran.returncode != 0:
        raise AssertionError(f"icacls {' '.join(rule)} exited {ran.returncode}: {(ran.stdout + ran.stderr).strip()}")


def a_deny_rule_bites(account: str, change=icacls, listing=os.listdir) -> bool:
    """Whether a rule against listing stops this account (#1269). It does not
    stop a Windows administrator whose token may read past it, as over SSH.
    Tried, never assumed, as `DenyBitesFactAttribute` does for the C# tests;
    if icacls itself fails, that is raised: it is no reason to skip."""
    with tempfile.TemporaryDirectory() as folder:
        change(folder, "/deny", f"{account}:(RD)")
        try:
            listing(folder)
            return False
        except PermissionError:
            return True
        finally:
            change(folder, "/remove:d", account)


def this_account_can_close_a_folder() -> bool:
    if os.name == "nt":
        return a_deny_rule_bites(os.environ["USERNAME"])
    return os.geteuid() != 0


def rule(*keys):
    return contracts.section("shared-rules", "folderNotOpened", *keys)


class TheCopyingWasReached(Exception):
    """The build got past the shared folders, with no closed folder said."""


class ACourseWithAFolderThatIsClosed(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.course = self.root / "courses" / "ICS3U"
        self.content = None
        # The one Quartz file a build stops without (#1174).
        transformers = self.root / "quartz" / "quartz" / "plugins" / "transformers"
        transformers.mkdir(parents=True)
        (transformers / "ofm.ts").write_text(test_embeds_and_watcher.STOCK_OFM, encoding="utf-8")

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
        if os.name == "nt":
            # A mode does not stop a listing there; a rule against listing does.
            account = os.environ["USERNAME"]
            icacls(folder, "/deny", f"{account}:(RD)")
            self.addCleanup(icacls, folder, "/remove:d", account)
            return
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

    def the_words(self, build_only: bool) -> dict:
        return rule("words") if build_only else rule("words", "preview")

    def test_every_case(self):
        if not this_account_can_close_a_folder():
            self.skipTest("this account can open every folder")
        self.assertGreaterEqual(len(rule("whichFolders", "cases")), 15)
        for build_only in (True, False):
            for case in rule("whichFolders", "cases"):
                with self.subTest(case=case["name"], build_only=build_only):
                    self.setUp()
                    self.lay_out(case)
                    for place in case["closed"]:
                        self.close(place)
                    settings_before = (self.course / "course_config.json").read_bytes()
                    output, ending = self.build(build_only=build_only)
                    if case["expect"] is None:
                        self.assertIsNone(ending, output)
                        self.assertEqual(self.markers(output), [])
                        continue
                    self.assertEqual(ending, 1, "the build went on without the folder")
                    self.assertEqual(self.markers(output), [{
                        "for": "deploy" if build_only else "preview",
                        "course": "ICS3U", "section": 1, "folder": case["expect"]}])
                    words = self.the_words(build_only)
                    name = case["expect"].split("/")[-1]
                    self.assertIn("❌ " + words["reason"].replace("{folder}", name) + "\n", output)
                    self.assertIn("   " + words["advice"]["mac"] + "\n", output)
                    self.assertEqual((self.course / "course_config.json").read_bytes(), settings_before,
                                     "a stopped build changed the course")

    def test_each_computer_is_given_its_own_steps(self):
        self.lay_out({"folders": ["Handouts", "section1/All Classes"]})
        for build_only in (True, False):
            for host_os in ("mac", "windows", "unknown"):
                with self.subTest(build_only=build_only, host_os=host_os):
                    with mock.patch.object(build_site, "folder_that_cannot_be_opened", return_value="Handouts"):
                        output, ending = self.build(build_only=build_only, host_os=host_os)
                    self.assertEqual(ending, 1)
                    words = self.the_words(build_only)
                    self.assertIn(words["reason"].replace("{folder}", "Handouts") + "\n", output)
                    for computer, advice in words["advice"].items():
                        self.assertEqual(advice in output, computer == host_os, computer)


class WhetherThisAccountCanCloseAFolder(unittest.TestCase):
    """The probe `test_every_case` asks first (#1269), on any computer: icacls and the listing are stand-ins."""

    def setUp(self):
        self.rules = []

    def note_the_rule(self, folder, *rule):
        self.rules.append(rule)

    def refused(self, folder):
        raise PermissionError(13, "Access is denied")

    def test_a_refused_listing_is_a_folder_that_closes(self):
        self.assertTrue(a_deny_rule_bites("teacher", change=self.note_the_rule, listing=self.refused))
        self.assertEqual(self.rules, [("/deny", "teacher:(RD)"), ("/remove:d", "teacher")])

    def test_a_listing_that_goes_through_is_an_account_that_opens_every_folder(self):
        self.assertFalse(a_deny_rule_bites("teacher", change=self.note_the_rule, listing=lambda folder: []))
        self.assertEqual(self.rules, [("/deny", "teacher:(RD)"), ("/remove:d", "teacher")])

    def test_icacls_failing_is_said_and_never_a_skip(self):
        def failing(folder, *rule):
            raise AssertionError("icacls /deny exited 5")
        with self.assertRaisesRegex(AssertionError, "icacls /deny exited 5"):
            a_deny_rule_bites("teacher", change=failing, listing=self.refused)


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
