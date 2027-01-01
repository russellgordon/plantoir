#!/usr/bin/env python3
"""
A build for deploying stops this section's preview before it writes one file
of the workspace the two of them share.

Seen on a PC on 2027-01-01 (verify-deploy.ps1's "straight after a preview"):
the preview was stopped only just before Quartz ran, about a minute after the
build had begun writing the files the preview's server watches. The server
rebuilt over and over from half-written files, and that day it read half of
base.scss and ended by itself, so there was no preview left to stop.

The REAL `build_section_site` runs here, as far as the section's own folders.
No process is started and none is stopped.
"""

import contextlib
import io
import json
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


class TheCopyingWasReached(Exception):
    """The build got as far as the section's own folders."""


class ADeployStopsThePreviewBeforeItWrites(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        course = self.root / "courses" / "ICS3U"
        (course / "section1").mkdir(parents=True)
        (course / "section1" / "index.md").write_text("---\ntitle: Home\n---\n", encoding="utf-8")
        (course / "course_config.json").write_text(json.dumps({
            "course_code": "ICS3U", "section_numbers": [1],
            "shared_folders": [], "per_section_folders": []}), encoding="utf-8")
        # The workspace a preview left: the section's own copy of Quartz.
        self.workspace = self.root / "work" / "ICS3U" / "section1"
        for quartz in (self.root / "quartz" / "quartz", self.workspace / "quartz"):
            (quartz / "plugins" / "transformers").mkdir(parents=True)
            (quartz / "plugins" / "transformers" / "ofm.ts").write_text(
                test_embeds_and_watcher.STOCK_OFM, encoding="utf-8")
            (quartz / "styles").mkdir()
            (quartz / "styles" / "base.scss").write_text("body { margin: 0; }\n", encoding="utf-8")

    def what_the_workspace_holds(self) -> dict:
        held = {}
        for path in sorted(self.workspace.rglob("*")):
            if path.is_file():
                held[str(path.relative_to(self.workspace))] = path.read_bytes()
        return held

    def workspaces_when_stopped(self, build_only: bool, full_rebuild: bool) -> list:
        """What the workspace held each time the build stopped its preview."""
        seen = []

        def stop(output_dir):
            self.assertEqual(Path(output_dir), self.workspace)
            seen.append(self.what_the_workspace_holds())
            return 0

        def the_copying_was_reached(*_):
            raise TheCopyingWasReached()

        with mock.patch.object(toolchain_paths, "COURSES_DIR", self.root / "courses"), \
                mock.patch.object(toolchain_paths, "WORK_DIR", self.root / "work"), \
                mock.patch.object(toolchain_paths, "QUARTZ_DIR", self.root / "quartz"), \
                mock.patch.object(build_site, "refuse_when_the_preview_address_is_another_previews"), \
                mock.patch.object(build_site, "stop_preview_serving", stop), \
                mock.patch.object(build_site, "copy_the_per_section_folders", the_copying_was_reached), \
                contextlib.redirect_stdout(io.StringIO()):
            with self.assertRaises(TheCopyingWasReached):
                build_site.build_section_site("ICS3U", 1, False, False, full_rebuild, build_only, host_os="mac")
        return seen

    def test_a_deploy_stops_it_before_the_workspace_changes(self):
        for full_rebuild in (False, True):
            with self.subTest(full_rebuild=full_rebuild):
                before = self.what_the_workspace_holds()
                seen = self.workspaces_when_stopped(build_only=True, full_rebuild=full_rebuild)
                self.assertEqual(len(seen), 1, "the preview was still serving while its files were rewritten")
                self.assertEqual(seen[0], before, "files the preview watches were written before it was stopped")
                self.assertNotEqual(self.what_the_workspace_holds(), before,
                                    "the build wrote nothing, so this test proves nothing")

    def test_a_preview_stops_nothing_this_way(self):
        self.assertEqual(self.workspaces_when_stopped(build_only=False, full_rebuild=False), [])


if __name__ == "__main__":
    unittest.main(verbosity=2)
