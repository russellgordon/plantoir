#!/usr/bin/env python3
"""
After a deploy, the Cloudflare versions Undo can no longer use are deleted
(#1136, ruling 303.5; contracts/shared-rules.json -> oldCloudflareVersions).

  * a version goes when it is older than Undo reaches, and a day more, unless
    it is live or a deploy made within those days replaced it;
  * how far Undo reaches is undo.rule.kept, which both apps' constants match;
  * nothing is printed, and nothing here can fail or hold up a deploy;
  * a deploy that fails deletes nothing.

No real host is ever called: Cloudflare is a fake with dates of its own.
Run with:

    python3 scripts/test_old_cloudflare_versions.py
"""

import datetime as dt
import json
import os
import re
import shutil
import signal
import sys
import tempfile
import unittest
import urllib.parse
from pathlib import Path
from unittest import mock

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))

from test_deploy_says_what_it_replaced import ADeployThroughMain, the_one_line  # noqa: E402
import contracts  # noqa: E402
import deploy  # noqa: E402
import toolchain_paths  # noqa: E402

try:
    import pty
    HAS_A_TERMINAL = True
except ImportError:
    # Windows, which runs deploy.ps1.
    HAS_A_TERMINAL = False

PROJECT = "/accounts/an-account/pages/projects/ics4u-s1"
# Long past, so a choice made by this computer's clock and not by Cloudflare's
# dates finds every version old.
TODAY = dt.datetime(2026, 3, 2, 15, 0, 0, tzinfo=dt.timezone.utc)


def made(identifier: str, days_ago: float) -> dict:
    moment = TODAY - dt.timedelta(days=days_ago)
    return {"id": identifier, "created_on": moment.strftime("%Y-%m-%dT%H:%M:%S.123456Z"),
            "environment": "production"}


class FakeCloudflare:
    """One project. `versions` is newest first, as Cloudflare lists them; the
    fake upload puts "cf-new" at the front and makes it live."""

    def __init__(self, versions: list, live: str):
        self.versions = versions
        self.live = live
        self.asked: list = []
        self.deleted: list = []
        self.refused: set = set()
        self.most_in_a_page = 1000
        self.after_each_call = None

    def upload(self, *arguments, **keywords):
        self.versions.insert(0, made("cf-new", 0))
        self.live = "cf-new"
        return "cf-new"

    def __call__(self, method, path, token, payload=None, timeout=None):
        self.asked.append((method, path))
        if self.after_each_call:
            self.after_each_call()
        place, _, query = path.partition("?")
        if method == "GET" and place == PROJECT:
            return {"name": "ics4u-s1", "subdomain": "ics4u-s1.pages.dev",
                    "canonical_deployment": {"id": self.live}}
        if method == "GET" and place == PROJECT + "/deployments":
            asked_for = urllib.parse.parse_qs(query)
            if asked_for["env"] != ["production"]:
                raise AssertionError("only the class website's own versions are looked at")
            size = min(int(asked_for["per_page"][0]), self.most_in_a_page)
            first = (int(asked_for["page"][0]) - 1) * size
            return self.versions[first:first + size]
        if method == "DELETE" and place.startswith(PROJECT + "/deployments/"):
            identifier = place.rsplit("/", 1)[1]
            if identifier in self.refused:
                raise RuntimeError("Cloudflare API error 500: try again")
            self.deleted.append(identifier)
            kept = []
            for version in self.versions:
                if version["id"] != identifier:
                    kept.append(version)
            self.versions = kept
            return {}
        raise AssertionError(f"unexpected {method} {path}")


class AfterADeploy(ADeployThroughMain):

    def deploys_recorded(self) -> list:
        return deploy.load_cloudflare_marker(self.course, "1").get("deploys")

    def save_project(self, deploys: list):
        listed = []
        for version, replaced in deploys:
            listed.append({"version": version, "replaced": replaced})
        deploy.save_cloudflare_marker(self.course, "1", {
            "name": "ics4u-s1", "id": "p", "subdomain": "ics4u-s1.pages.dev",
            "account_id": "an-account", "deploys": listed})

    def deploy_with(self, fake: FakeCloudflare, more: list | None = None) -> str:
        output, status = self.run_main("cloudflare", [
            mock.patch.object(deploy, "cloudflare_api", fake),
            mock.patch.object(deploy, "deploy_to_cloudflare", fake.upload),
        ] + (more or []))
        self.assertEqual(status, 0, output)
        return output

    # ---- What is deleted, and what is kept ----

    def test_a_version_older_than_undo_reaches_is_deleted(self):
        self.save_project([("october", "september"), ("last-week", "october")])
        fake = FakeCloudflare([made("last-week", 7), made("october", 60), made("september", 90)], "last-week")
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, ["september"])

    def test_an_old_version_a_recent_deploy_replaced_is_kept(self):
        self.save_project([("yesterday", "september")])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, [])

    def test_what_a_deploy_replaced_is_never_guessed_from_the_dates(self):
        # October's deploy was undone, so yesterday's replaced September's
        # version and not the one just before it.
        self.save_project([("october", "september"), ("yesterday", "september")])
        fake = FakeCloudflare([made("yesterday", 1), made("october", 60), made("september", 90)], "yesterday")
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, ["october"])

    def test_the_live_version_is_kept_however_old(self):
        listed = [made("cf-new", 0), made("september", 90), made("august", 120)]
        chosen = deploy.cloudflare_versions_to_delete(
            listed, live="september", made_now="cf-new",
            deploys=[{"version": "cf-new", "replaced": None}], days=31)
        self.assertEqual(chosen, ["august"])

    def test_the_day_between_undo_and_the_deleting_is_kept(self):
        self.save_project([("day-30", "x"), ("last-week", "y")])
        fake = FakeCloudflare([made("last-week", 7), made("day-30", 30.5), made("day-32", 32)], "last-week")
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, ["day-32"])

    def test_a_recent_version_not_in_the_record_puts_the_deleting_off(self):
        self.save_project([])
        fake = FakeCloudflare([made("last-week", 7), made("october", 60), made("september", 90)], "last-week")
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, [])

    def test_a_list_of_several_pages_is_read_to_its_end(self):
        listed = [made("yesterday", 1)]
        for number in range(45):
            listed.append(made(f"old-{number:02}", 40 + number))
        self.save_project([("yesterday", "old-44")])
        fake = FakeCloudflare(listed, "yesterday")
        self.deploy_with(fake)
        self.assertEqual(len(fake.deleted), 20, "a bounded number for each deploy")
        self.assertEqual(fake.deleted[0], "old-43", "the oldest first, but the one Undo needs is kept")

    def test_a_page_shorter_than_asked_for_is_not_taken_for_the_last(self):
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("october", 60), made("september", 90)], "yesterday")
        fake.most_in_a_page = 2
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, ["september"])

    # ---- It never fails, holds up or says anything ----

    def test_a_delete_that_fails_is_passed_over_and_tried_after_the_next_deploy(self):
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("october", 60), made("september", 90),
                               made("august", 120)], "yesterday")
        fake.refused = {"august"}
        output = self.deploy_with(fake)
        self.assertEqual(fake.deleted, ["september"])
        self.assertNotIn("API error", output)
        fake.refused = set()
        fake.versions.pop(0)
        fake.live = "yesterday"
        self.save_project([("yesterday", "october")])
        self.deploy_with(fake)
        self.assertEqual(fake.deleted, ["september", "august"])

    def test_the_deploy_says_the_same_whether_or_not_anything_is_deleted(self):
        self.save_project([("yesterday", "october")])
        nothing_to_delete = self.deploy_with(FakeCloudflare([made("yesterday", 1)], "yesterday"))
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")
        self.assertEqual(self.deploy_with(fake), nothing_to_delete)
        self.assertEqual(fake.deleted, ["september"])

    def test_a_list_cloudflare_will_not_give_leaves_the_deploy_as_it_was(self):
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")

        def no_list(method, path, token, payload=None, timeout=None):
            if "/deployments" in path:
                raise RuntimeError("Cloudflare API error 429: slow down")
            return fake(method, path, token, payload, timeout)

        output = self.deploy_with(fake, [mock.patch.object(deploy, "cloudflare_api", no_list)])
        self.assertEqual(the_one_line(self, output)["after"], "cf-new")
        self.assertEqual(self.events, ["recorded"])
        self.assertEqual(fake.deleted, [])

    def test_it_stops_when_its_seconds_are_used_up(self):
        self.save_project([("yesterday", "october")])
        listed = [made("yesterday", 1)]
        for number in range(12):
            listed.append(made(f"old-{number:02}", 40 + number))
        fake = FakeCloudflare(listed, "yesterday")
        clock = {"now": 100.0}

        def one_second_later():
            clock["now"] += 1.0

        fake.after_each_call = one_second_later
        self.deploy_with(fake, [mock.patch.object(deploy.time, "monotonic", lambda: clock["now"])])
        # Ten seconds: two pages of the list, the live version, seven deletes.
        self.assertEqual(len(fake.deleted), 7)

    def test_a_cancel_after_the_website_has_gone_out_leaves_the_deploy_done(self):
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")

        def cancelled_at_the_list(method, path, token, payload=None, timeout=None):
            if "/deployments" in path:
                raise KeyboardInterrupt()
            return fake(method, path, token, payload, timeout)

        # deploy_with expects the program to end 0.
        try:
            output = self.deploy_with(fake, [mock.patch.object(deploy, "cloudflare_api", cancelled_at_the_list)])
        except KeyboardInterrupt:
            self.fail("the Cancel ended a deploy that had gone out")
        self.assertEqual(the_one_line(self, output)["after"], "cf-new")
        self.assertEqual(fake.deleted, [])

    def test_nothing_is_deleted_when_cloudflare_names_no_live_version(self):
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")

        def none_live_after_the_upload(method, path, token, payload=None, timeout=None):
            if path == PROJECT and fake.live == "cf-new":
                return {"name": "ics4u-s1", "canonical_deployment": None}
            return fake(method, path, token, payload, timeout)

        self.deploy_with(fake, [mock.patch.object(deploy, "cloudflare_api", none_live_after_the_upload)])
        self.assertEqual(fake.deleted, [])

    def test_a_deploy_that_fails_deletes_nothing(self):
        self.save_project([("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")

        def failing_upload(*arguments, **keywords):
            raise RuntimeError("Cloudflare's deploy tool exited with code 1")

        with self.assertRaises(RuntimeError):
            self.deploy_with(fake, [mock.patch.object(deploy, "deploy_to_cloudflare", failing_upload)])
        self.assertEqual(fake.deleted, [])
        self.assertEqual(self.deploys_recorded(), [{"version": "yesterday", "replaced": "october"}])

    # ---- The section's record ----

    def test_a_deploy_writes_down_what_it_replaced_and_keeps_the_rest_of_the_record(self):
        self.save_project([("yesterday", "september")])
        self.deploy_with(FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday"))
        marker = deploy.load_cloudflare_marker(self.course, "1")
        self.assertEqual(marker["name"], "ics4u-s1")
        self.assertEqual(marker["account_id"], "an-account")
        self.assertEqual(marker["deploys"], [{"version": "yesterday", "replaced": "september"},
                                             {"version": "cf-new", "replaced": "yesterday"}])
        names = []
        for file in (self.course / ".cloudflare_sites").iterdir():
            names.append(file.name)
        self.assertEqual(names, ["section1.json"])

    def test_the_old_version_read_as_the_new_one_is_not_written_down(self):
        self.save_project([("september", "august"), ("yesterday", "september")])
        deploy.record_cloudflare_deploy(self.course, "1", "yesterday", "yesterday")
        self.assertEqual(self.deploys_recorded(), [{"version": "september", "replaced": "august"},
                                                   {"version": "yesterday", "replaced": "september"}])

    def test_a_deploy_too_old_to_matter_leaves_the_record(self):
        self.save_project([("september", None), ("yesterday", "september")])
        self.deploy_with(FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday"))
        self.assertEqual(self.deploys_recorded(), [{"version": "yesterday", "replaced": "september"},
                                                   {"version": "cf-new", "replaced": "yesterday"}])

    def test_the_one_page_an_undo_puts_up_is_written_down_and_deletes_nothing(self):
        self.save_project([("yesterday", None)])
        fake = FakeCloudflare([made("yesterday", 1), made("september", 90)], "yesterday")
        page = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, page, ignore_errors=True)
        (page / "index.html").write_text("<html>page</html>", encoding="utf-8")
        self.deploy_with(fake, [mock.patch.object(sys, "argv", [
            "deploy.py", "--course", "ICS4U", "--section", "1", "--target", "cloudflare",
            "--one-page", str(page)])])
        self.assertEqual(self.deploys_recorded()[-1], {"version": "cf-new", "replaced": "yesterday"})
        self.assertEqual(fake.deleted, [])

    # ---- One definition ----

    def test_the_days_are_read_from_the_contract(self):
        rules = json.loads(json.dumps(contracts.load("shared-rules")))
        rules["undo"]["rule"]["kept"]["days"] = 70
        folder = Path(tempfile.mkdtemp()) / "contracts"
        self.addCleanup(shutil.rmtree, folder.parent, ignore_errors=True)
        shutil.copytree(REPOSITORY_ROOT / "contracts", folder)
        (folder / "shared-rules.json").write_text(json.dumps(rules), encoding="utf-8")
        self.save_project([("october", "september"), ("yesterday", "october")])
        fake = FakeCloudflare([made("yesterday", 1), made("october", 60), made("september", 90),
                               made("august", 120)], "yesterday")
        self.deploy_with(fake, [mock.patch.object(toolchain_paths, "CONTRACTS_DIR", folder)])
        self.assertEqual(fake.deleted, ["august"])


@unittest.skipUnless(HAS_A_TERMINAL and shutil.which("dash"), "needs a terminal and dash, the website builder's shell")
class ACancelReachesTheLaunchersShellToo(unittest.TestCase):
    """deploy.sh runs the Python through a shell in the website builder, and a
    Cancel is given to both. The deploy's end is the Python's to say."""

    def test_the_deploy_ends_as_the_python_does(self):
        self.the_deploy_ends_as_the_python_does("cloudflare", "CLOUDFLARE_API_TOKEN")

    def test_netlifys_deploy_ends_as_the_python_does(self):
        self.the_deploy_ends_as_the_python_does("netlify", "NETLIFY_AUTH_TOKEN")

    def test_githubs_deploy_ends_as_the_python_does(self):
        self.the_deploy_ends_as_the_python_does("github", "GITHUB_PAGES_TOKEN")

    def the_deploy_ends_as_the_python_does(self, target: str, token_name: str):
        launcher = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        start = launcher.rindex('sh -lc "$TAKE_THE_TOKEN"\'') + len('sh -lc "$TAKE_THE_TOKEN"\'')
        end = launcher.index("\n  '", start) + len("\n  ")
        command = launcher[start:end]
        command = command.replace("\"'\"$COURSE_CODE\"'\"", '"ICS4U"').replace("'\"$SECTION_NUM\"'", "1")
        self.assertNotIn("'\"$", command, "every piece deploy.sh fills in is filled in here")
        folder = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, folder, ignore_errors=True)
        # Stands in for python3: deploy.py that has taken a Cancel and ends well.
        stand_in = folder / "python3"
        stand_in.write_text(f"#!{sys.executable}\n"
                            "import os, time\n"
                            "try:\n"
                            f"    print('ready ' + os.environ['{token_name}'], flush=True)\n"
                            "    time.sleep(20)\n"
                            "except KeyboardInterrupt:\n"
                            "    pass\n", encoding="utf-8")
        stand_in.chmod(0o755)
        environment = {"PATH": f"{folder}:/usr/bin:/bin", "TARGET": target, "CF_ACCOUNT": "an-account"}
        child, terminal = pty.fork()
        if child == 0:
            # However these tests were started: "&" in a script has it ignored.
            signal.signal(signal.SIGINT, signal.SIG_DFL)
            os.execve(shutil.which("dash"), ["dash", "-c", "tok=a-token\n" + command], environment)
        said = b""
        try:
            while b"ready a-token" not in said:
                said += os.read(terminal, 1000)
            os.write(terminal, b"\x03")
            while os.read(terminal, 1000):
                pass
        except OSError:
            # The terminal closes when the last program on it ends.
            pass
        status = os.waitstatus_to_exitcode(os.waitpid(child, 0)[1])
        os.close(terminal)
        self.assertIn(b"ready a-token", said)
        self.assertEqual(status, 0)


class BothAppsReachBackAsFarAsTheContractSays(unittest.TestCase):

    def number_in(self, place: str, pattern: str) -> int:
        found = re.findall(pattern, (REPOSITORY_ROOT / place).read_text(encoding="utf-8"))
        self.assertEqual(len(found), 1, f"{pattern} once in {place}")
        return int(found[0])

    def test_the_macs_limits_are_the_contracts(self):
        kept = contracts.load("shared-rules")["undo"]["rule"]["kept"]
        place = "mac-app/QuartzTeachers/Models/Undo/UndoSwitch.swift"
        self.assertEqual(self.number_in(place, r"static let daysKept: Int = (\d+)"), kept["days"])
        self.assertEqual(self.number_in(place, r"static let stepsKept: Int = (\d+)"), kept["steps"])

    def test_windows_limits_are_the_contracts(self):
        kept = contracts.load("shared-rules")["undo"]["rule"]["kept"]
        place = "windows-app/Plantoir.Core/Undo/UndoOffer.cs"
        self.assertEqual(self.number_in(place, r"TimeSpan DaysKept = TimeSpan\.FromDays\((\d+)\)"), kept["days"])
        self.assertEqual(self.number_in(place, r"const int StepsKept = (\d+)"), kept["steps"])


del ADeployThroughMain

if __name__ == "__main__":
    unittest.main()
