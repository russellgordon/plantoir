#!/usr/bin/env python3
"""
`contracts/app-rules.json` -> `previewPorts.theSiteHasLanded` (#1011): in a
preview the website builder prints ONE line when the built site is in place
and its server answers, and never before. Both apps open the preview on it.

Runs the real watcher (`build_site._start_public_sync_watcher`) over a folder
made here, with a real socket standing in for the preview's server.

Stdlib only, plus what `build_site` imports.
"""

import contextlib
import io
import json
import shutil
import socket
import sys
import tempfile
import threading
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

import contracts
import toolchain_paths

REPO = Path(__file__).resolve().parent.parent
if (REPO / "contracts").is_dir():
    toolchain_paths.CONTRACTS_DIR = REPO / "contracts"
contracts.reset_cache()

import build_site  # noqa: E402
import site_files  # noqa: E402

RULE = contracts.section("app-rules", "previewPorts", "theSiteHasLanded")


class TheLine(unittest.TestCase):

    def test_the_line_is_the_contracts(self):
        self.assertEqual(build_site.SITE_LANDED_MARKER, RULE["marker"])
        with contextlib.redirect_stdout(io.StringIO()) as said:
            build_site._say_the_site_has_landed("ICS4U", 1)
        self.assertEqual(said.getvalue(), RULE["shape"] + "\n")

    def test_a_port_answers_only_while_something_listens(self):
        with socket.socket() as server:
            server.bind(("127.0.0.1", 0))
            port = server.getsockname()[1]
            self.assertFalse(build_site._the_preview_answers(port), "bound, but not listening")
            server.listen()
            self.assertTrue(build_site._the_preview_answers(port))
        self.assertFalse(build_site._the_preview_answers(port))


class WhenItIsSaid(unittest.TestCase):

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-site-landed-"))
        self.output, self.host = self.root / "work", self.root / "host"
        (self.output / "public").mkdir(parents=True)
        self.host.mkdir()
        self.landed = threading.Event()
        self.asked = threading.Event()
        self.times = []
        self.serving = False
        self.on_the_host_when_said = None

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def when_landed(self):
        self.on_the_host_when_said = (self.host / "public" / "index.html").exists()
        self.times.append(1)
        self.landed.set()

    def is_serving(self):
        self.asked.set()
        return self.serving

    def watch(self, check=None):
        build_site._start_public_sync_watcher(self.output, self.host, check,
                                              is_serving=self.is_serving, when_landed=self.when_landed)

    def write_the_front_page(self):
        (self.output / "public" / "index.html").write_text("<html></html>")

    def test_only_after_the_build_the_check_the_copy_and_the_server(self):
        self.write_the_front_page()
        checked = threading.Event()
        self.watch(checked.set)
        self.assertFalse(self.asked.wait(1), "asked before the build said it had finished")
        self.assertFalse(checked.is_set())
        (self.output / site_files.DONE_MARKER).write_text("b1")
        self.assertTrue(self.asked.wait(10))
        self.assertTrue(checked.is_set(), "the files are checked first")
        self.assertFalse(self.landed.wait(1), "said while nothing was serving the site")
        self.serving = True
        self.assertTrue(self.landed.wait(10))
        self.assertTrue(self.on_the_host_when_said, "said before the site was copied")

    def test_once_in_a_run_though_the_site_is_built_again(self):
        self.write_the_front_page()
        self.serving = True
        self.watch()
        self.assertTrue(self.landed.wait(10))
        self.asked.clear()
        page = self.output / "public" / "index.html"
        page.write_text("<html>again</html>")
        import os
        os.utime(page, (2_000_000_000, 2_000_000_000))
        self.assertFalse(self.asked.wait(2.5), "nothing is asked once the line is out")
        self.assertIn("again", (self.host / "public" / "index.html").read_text(), "the later build is still copied")
        self.assertEqual(self.times, [1])

    def test_a_site_with_no_front_page_never_lands(self):
        self.serving = True
        (self.output / site_files.DONE_MARKER).write_text("b1")
        self.watch(lambda: None)
        self.assertFalse(self.landed.wait(2))
        self.assertFalse(self.asked.is_set())

    def test_a_copy_that_failed_is_not_a_landing(self):
        original = build_site._sync_public_to_host

        def broken(*_args):
            raise OSError("no space left")
        build_site._sync_public_to_host = broken
        try:
            self.write_the_front_page()
            self.serving = True
            self.watch()
            self.assertFalse(self.landed.wait(2))
        finally:
            build_site._sync_public_to_host = original


    def test_a_copy_that_failed_is_made_again_and_then_lands(self):
        original = build_site._sync_public_to_host
        tries = []

        def fails_once(*places):
            tries.append(1)
            if len(tries) == 1:
                raise OSError("no space left")
            return original(*places)
        build_site._sync_public_to_host = fails_once
        try:
            self.write_the_front_page()
            self.serving = True
            self.watch()
            self.assertTrue(self.landed.wait(10), "one failed copy ended the copying until a page changed")
            self.assertTrue(self.on_the_host_when_said)
            self.assertEqual(len(tries), 2, "copied again once, and not after it worked")
        finally:
            build_site._sync_public_to_host = original


class WhoSaysIt(unittest.TestCase):
    """A preview says it, both when the build's end can be told and when it
    cannot; a build for deploying never does (its end is the word)."""

    def test_only_the_previews_branch_asks_for_it(self):
        source = (REPO / "scripts" / "build_site.py").read_text(encoding="utf-8")
        deploying, preview = source.split("# Preview mode (default)", 1)
        building = deploying.rsplit("    if build_only:\n", 1)[1]
        self.assertNotIn("landed", building)
        serving = preview.split("def first_free_preview_port", 1)[0]
        self.assertEqual(serving.count("_start_public_sync_watcher("), 2)
        self.assertEqual(serving.count("is_serving=is_serving, when_landed=say_it_landed"), 2)


if __name__ == "__main__":
    unittest.main()
