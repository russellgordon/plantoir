#!/usr/bin/env python3
"""
A rebuild a deploy makes for itself writes nothing in the course when the
deploy is Plantoir's (#1097).

A deploy builds the site again when it was built for another address (a
deploy to two hosts does it once per host), by an older Plantoir or by a
preview. Given `--report-preflight-changes <file>`, that rebuild hands its
changes to the file, as the build before a deploy does, so the app makes them
part of the deploy's one step and Undo Deploy takes them back. Given no file,
as in Terminal, it writes in the course as before.

No host and no container is used. Run with:

    python3 scripts/test_deploy_reports_its_rebuild.py
"""
import json
import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY_ROOT / "contracts"))

import deploy  # noqa: E402
from test_deploy_folder_target import HAS_BASH, HAS_RSYNC, _a_working_folder  # noqa: E402

FLAG = "--report-preflight-changes"
# A space, as "Application Support" has: the path must stay one word.
REPORT_FILE = "/builds/Application Support/.preflight-changes-1.json"

STAND_IN_PREVIEW = """#!/bin/bash
for word in "$@"; do printf '%s\\n' "$word" >> preview-words.txt; done
exit 7
"""


class DeployPyPassesTheFileOn(unittest.TestCase):

    def commands_of_a_rebuild(self, report_file) -> list:
        ran = []

        def fake_run(command, **keywords):
            ran.append(command)

        with mock.patch.object(deploy, "_REPORT_PREFLIGHT_CHANGES", report_file), \
                mock.patch.object(deploy.subprocess, "run", fake_run):
            deploy.rebuild_for_production("ICS3U", "1", "mac", "ics3u.example.org")
        return ran

    def test_a_rebuild_is_given_the_file(self):
        ran = self.commands_of_a_rebuild(REPORT_FILE)
        self.assertEqual(len(ran), 1)
        self.assertEqual(ran[0][-2:], [FLAG, REPORT_FILE])

    def test_a_rebuild_with_no_file_is_as_before(self):
        ran = self.commands_of_a_rebuild(None)
        self.assertNotIn(FLAG, ran[0])

    def test_main_takes_the_file_from_its_arguments(self):
        # A course with no built site stops main() just after it reads them.
        with tempfile.TemporaryDirectory() as tmp:
            arguments = ["deploy.py", "--course", "ZZZ9Z", "--section", "1", FLAG, REPORT_FILE]
            with mock.patch.object(deploy, "_REPORT_PREFLIGHT_CHANGES", None), \
                    mock.patch.object(deploy.toolchain_paths, "COURSES_DIR", Path(tmp)), \
                    mock.patch.object(sys, "argv", arguments):
                with self.assertRaises(SystemExit):
                    deploy.main()
                self.assertEqual(deploy._REPORT_PREFLIGHT_CHANGES, REPORT_FILE)


@unittest.skipUnless(HAS_BASH and HAS_RSYNC, "runs the real deploy.sh")
class TheLauncherPassesTheFileOn(unittest.TestCase):

    def words_of_the_rebuild(self, *extra: str) -> list:
        """What a folder deploy asks preview.sh for when its site was built
        by an older Plantoir."""
        with tempfile.TemporaryDirectory() as tmp:
            folder = _a_working_folder(tmp)
            stamp = next((folder / "home").rglob(".built-with-toolchain"))
            stamp.write_text("an-older-image\n", encoding="utf-8")
            preview = folder / "preview.sh"
            preview.write_text(STAND_IN_PREVIEW, encoding="utf-8")
            preview.chmod(0o755)
            environment = dict(os.environ)
            environment["HOME"] = str(folder / "home")
            environment.pop("PLANTOIR_TRAIL_DIR", None)
            environment.pop("PWD", None)
            ran = subprocess.run(
                ["bash", "./deploy.sh", "ICS4U", "1", "--to-folder", str(Path(tmp) / "out"),
                 "--non-interactive", "--image", "no-such-image", *extra],
                cwd=str(folder), capture_output=True, timeout=180, env=environment,
            )
            words = folder / "preview-words.txt"
            self.assertTrue(words.is_file(), ran.stdout.decode() + ran.stderr.decode())
            return words.read_text(encoding="utf-8").splitlines()

    def test_its_own_rebuild_is_given_the_file_as_one_word(self):
        for spelled in ([FLAG, REPORT_FILE], [f"{FLAG}={REPORT_FILE}"]):
            words = self.words_of_the_rebuild(*spelled)
            self.assertIn(FLAG, words)
            self.assertEqual(words[words.index(FLAG) + 1], REPORT_FILE)

    def test_a_deploy_typed_in_terminal_rebuilds_as_before(self):
        self.assertNotIn(FLAG, self.words_of_the_rebuild())

    def test_the_flag_with_no_value_is_refused(self):
        for spelled in ([FLAG], [f"{FLAG}="], [FLAG, ""]):
            ran = subprocess.run(["bash", str(REPOSITORY_ROOT / "deploy.sh"), "ICS4U", "1", *spelled],
                                 cwd=str(REPOSITORY_ROOT), capture_output=True, timeout=60)
            self.assertEqual(ran.returncode, 1, spelled)
            self.assertIn(f"Missing value for {FLAG}", ran.stdout.decode(), spelled)

    def test_the_file_reaches_deploy_py_as_one_word(self):
        # Read from the launcher: that command runs in the container.
        launcher = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        self.assertIn('-e REPORT_PREFLIGHT_CHANGES="${REPORT_PREFLIGHT_CHANGES}"', launcher)
        self.assertIn('set -- "$@" --report-preflight-changes "$REPORT_PREFLIGHT_CHANGES"', launcher)
        self.assertIn('_PREVIEW_EXTRA+=(--report-preflight-changes "$REPORT_PREFLIGHT_CHANGES")', launcher)

    def test_the_contract_lists_the_flag(self):
        rules = json.loads((REPOSITORY_ROOT / "contracts" / "app-rules.json").read_text(encoding="utf-8"))
        named = [entry["flag"] for entry in rules["launcherFlags"]["deployExtras"]]
        self.assertIn("--report-preflight-changes <file>", named)


if __name__ == "__main__":
    unittest.main(verbosity=2)
