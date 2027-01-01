#!/usr/bin/env python3
"""
Once "Deploy complete" is printed the website has gone out, and a Cancel
(Control-C, the app's Stop) from then on ends with exit 0 and the
PLANTOIR_DEPLOY_REPLACED: line written, on every host (#1136).

A Cancel before that still stops the deploy, with exit 130 and neither.

The Cancel is a real SIGINT this program sends itself the instant the words it
waits for are written. No real host is ever called, and no launcher is run: of
deploy.sh, only its last lines are, with nothing standing behind them. Run with:

    python3 scripts/test_cancel_after_deploy_complete.py
"""
import io
import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)
import os
import shutil
import signal
import subprocess
import sys
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest import mock

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))

import test_deploy_says_what_it_replaced as replaced  # noqa: E402  first: it names the contracts' folder
import deploy  # noqa: E402
import contracts  # noqa: E402
import test_github_pages  # noqa: E402

COMPLETE = "Deploy complete"


class CancelsOnceItReads(io.StringIO):
    """The deploy's output, and a Cancel the instant `words` are in it."""

    def __init__(self, words: str):
        super().__init__()
        self.words = words
        self.cancelled = False

    def write(self, text: str) -> int:
        written = super().write(text)
        if not self.cancelled and self.words in self.getvalue():
            self.cancelled = True
            signal.raise_signal(signal.SIGINT)
        return written


def with_pythons_own_handler(test: unittest.TestCase) -> None:
    """Starts as the program does, and gives the test run its Ctrl-C back."""
    before = signal.signal(signal.SIGINT, signal.default_int_handler)
    test.addCleanup(signal.signal, signal.SIGINT, before)


class OnNetlifyAndCloudflare(replaced.ADeployThroughMain):

    def setUp(self):
        super().setUp()
        with_pythons_own_handler(self)
        self.save_netlify_site()
        self.save_cloudflare_project()
        self.deleting = []

    def patches(self, target: str) -> list:
        if target == "netlify":
            return self.netlify_patches(replaced.FakeNetlify(live={"id": "deploy-old", "created_at": None}))
        return self.cloudflare_patches("cf-old")

    def cancelled_at(self, target: str, words: str, *more) -> tuple:
        """(what was printed, exit status) of a deploy cancelled at `words`."""
        output = CancelsOnceItReads(words)
        deleting = mock.patch.object(deploy, "delete_old_cloudflare_versions",
                                     lambda *arguments: self.deleting.append("begun"))
        try:
            _, status = self.run_main(target, self.patches(target) + [deleting, *more, redirect_stdout(output)])
        except KeyboardInterrupt:
            # run_until_stopped() makes this 130 (test_stop_quietly.py).
            status = 130
        self.assertTrue(output.cancelled, output.getvalue())
        return output.getvalue(), status

    def test_a_cancel_as_netlifys_is_complete_leaves_it_done(self):
        output, status = self.cancelled_at("netlify", COMPLETE)
        self.assertEqual(status, 0, output)
        self.assertEqual(replaced.the_one_line(self, output)["after"], "deploy-new")
        self.assertEqual(self.events, ["uploaded", "recorded"])

    def test_a_cancel_as_cloudflares_is_complete_leaves_it_done(self):
        output, status = self.cancelled_at("cloudflare", COMPLETE)
        self.assertEqual(status, 0, output)
        self.assertEqual(replaced.the_one_line(self, output)["after"], "cf-new")
        self.assertEqual(self.events, ["uploaded", "recorded"])

    def test_that_cancel_has_the_deleting_of_old_versions_not_begin(self):
        self.cancelled_at("cloudflare", COMPLETE)
        self.assertEqual(self.deleting, [])

    def test_a_cancel_during_the_deleting_stops_it_and_leaves_the_deploy_done(self):
        def deleting(*arguments):
            self.deleting.append("begun")
            signal.raise_signal(signal.SIGINT)
            self.deleting.append("went on")

        try:
            output, status = self.run_main("cloudflare", self.patches("cloudflare") + [
                mock.patch.object(deploy, "delete_old_cloudflare_versions", deleting)])
        except KeyboardInterrupt:
            self.fail("the Cancel ended a deploy that had gone out")
        self.assertEqual(status, 0, output)
        self.assertEqual(self.deleting, ["begun"])

    def test_the_words_and_the_line_are_one_write(self):
        for target in ("netlify", "cloudflare"):
            with self.subTest(target):
                writes = []
                output = io.StringIO()
                output.write = lambda text: writes.append(text) or len(text)
                self.run_main(target, self.patches(target) + [
                    mock.patch.object(deploy, "delete_old_cloudflare_versions", lambda *arguments: None),
                    redirect_stdout(output)])
                complete = [text for text in writes if COMPLETE in text]
                self.assertEqual(len(complete), 1)
                self.assertIn(replaced.MARKER, complete[0])

    def test_the_pages_are_recorded_before_the_words(self):
        """A run ended outright as the words come has its record too."""
        for target in ("netlify", "cloudflare"):
            with self.subTest(target):
                self.events.clear()
                done_by_then = []
                output = io.StringIO()

                def write(text):
                    if COMPLETE in text:
                        done_by_then.extend(self.events)
                    return len(text)

                output.write = write
                self.run_main(target, self.patches(target) + [
                    mock.patch.object(deploy, "delete_old_cloudflare_versions", lambda *arguments: None),
                    redirect_stdout(output)])
                self.assertEqual(done_by_then, ["uploaded", "recorded"])

    def test_a_cancel_as_the_pages_are_recorded_leaves_the_deploy_done(self):
        for target in ("netlify", "cloudflare"):
            with self.subTest(target):
                signal.signal(signal.SIGINT, signal.default_int_handler)
                try:
                    output, status = self.run_main(target, self.patches(target) + [
                        mock.patch.object(deploy, "delete_old_cloudflare_versions", lambda *arguments: None),
                        mock.patch.object(deploy, "record_published_pages",
                                          lambda *arguments, **keywords: signal.raise_signal(signal.SIGINT))])
                except KeyboardInterrupt:
                    self.fail("the Cancel ended a deploy that had gone out")
                self.assertEqual(status, 0, output)
                self.assertIn(COMPLETE, output)
                replaced.the_one_line(self, output)

    def test_a_cancel_as_the_program_ends_is_not_heard(self):
        for target in ("netlify", "cloudflare"):
            with self.subTest(target):
                signal.signal(signal.SIGINT, signal.default_int_handler)
                self.run_main(target, self.patches(target) + [
                    mock.patch.object(deploy, "delete_old_cloudflare_versions", lambda *arguments: None)])
                self.assertEqual(signal.getsignal(signal.SIGINT), signal.SIG_IGN)

    def test_a_cancel_before_the_website_is_out_still_stops_the_deploy(self):
        for target, words in (("netlify", "Preparing delta deploy manifest"),
                              ("cloudflare", "Uploading the built site to Cloudflare")):
            with self.subTest(target):
                signal.signal(signal.SIGINT, signal.default_int_handler)
                self.events.clear()
                output, status = self.cancelled_at(target, words)
                self.assertEqual(status, 130, output)
                self.assertNotIn(COMPLETE, output)
                self.assertEqual(replaced.marker_lines(output), [])
                self.assertEqual(self.events, [])


class OnGitHubPages(test_github_pages.WithAFakeGitHub):

    def setUp(self):
        super().setUp()
        with_pythons_own_handler(self)

    def cancelled_at(self, words: str) -> tuple:
        output = CancelsOnceItReads(words)
        with mock.patch.object(test_github_pages.io, "StringIO", lambda: output):
            try:
                status, _ = self.run_deploy()
            except KeyboardInterrupt:
                status = 130
        self.assertTrue(output.cancelled, output.getvalue())
        return output.getvalue(), status

    def test_a_cancel_as_githubs_is_complete_leaves_it_done(self):
        output, status = self.cancelled_at(COMPLETE)
        self.assertEqual(status, 0, output)
        self.marker(output, replaced.MARKER)
        self.assertEqual(signal.getsignal(signal.SIGINT), signal.SIG_IGN)

    def test_a_cancel_before_githubs_is_out_still_stops_the_deploy(self):
        output, status = self.cancelled_at(test_github_pages.RULES["progress"]["uploading"].strip())
        self.assertEqual(status, 130, output)
        self.assertNotIn(COMPLETE, output)
        self.assertEqual(replaced.marker_lines(output), [])


@unittest.skipUnless(os.path.exists("/bin/bash") and sys.platform == "darwin", "deploy.sh runs only on a Mac")
class TheLaunchersCleanUp(unittest.TestCase):

    def test_a_cancel_during_it_leaves_the_deploy_done(self):
        launcher = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        after_the_python = launcher[launcher.index("\n  '", launcher.rindex('sh -lc "$TAKE_THE_TOKEN"\'')) + 4:]
        self.assertIn("  trap 'exit 130' INT\n}\n# <<< TOKEN HAND-OFF BLOCK <<<", launcher)
        ended = subprocess.run(
            ["/bin/bash", "-c", "set -euo pipefail\n"
             "forget_the_token_file() { kill -INT $$; echo cleaned; }\n"
             "trap 'forget_the_token_file || true' EXIT\ntrap 'exit 130' INT\n"
             "true" + after_the_python], capture_output=True, text=True, timeout=30,
            # A shell cannot trap a signal that was ignored when it started,
            # as it is when a script started these tests with "&".
            preexec_fn=lambda: signal.signal(signal.SIGINT, signal.SIG_DFL))
        self.assertEqual(ended.returncode, 0, ended.stderr)
        self.assertIn("cleaned", ended.stdout)


class TheAppsCancelIsGreyFromThen(unittest.TestCase):
    """stopQuestions.tooLateToCancel (ruling 350.3): both apps play its cases."""

    def setUp(self):
        self.rules = contracts.section("shared-rules", "stopQuestions", "tooLateToCancel")

    def test_the_moment_is_the_line_this_deploy_prints(self):
        self.assertIn(f"once its run has printed {deploy.DEPLOY_REPLACED_MARKER},", self.rules["theMoment"])

    def test_cancel_is_grey_only_when_every_place_has_the_website(self):
        self.assertGreaterEqual(len(self.rules["cases"]), 10)
        for case in self.rules["cases"]:
            every_place = all(
                leg["state"] == "deployed" or (leg["state"] == "websiteIsOut" and leg["type"] != "local_folder")
                for leg in case["legs"])
            self.assertEqual(case["cancelIsGrey"], every_place, case["name"])

    def test_a_cancel_just_before_ends_as_done_only_then(self):
        for case in self.rules["cases"]:
            self.assertEqual(case["aCancelJustBeforeEndsAs"], "Done" if case["cancelIsGrey"] else "Cancelled", case["name"])


if __name__ == "__main__":
    unittest.main()
