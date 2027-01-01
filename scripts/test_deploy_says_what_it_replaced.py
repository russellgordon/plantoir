#!/usr/bin/env python3
"""
A deploy says exactly what it replaced (#1071 D1).

Every deploy leg that succeeds prints one machine line,
`PLANTOIR_DEPLOY_REPLACED: {json}`, naming for its destination the version
that was live just before the upload and the new one. Undo Deploy (later
pieces) puts a website back with the host's own roll-back to `before`, and
Redo brings `after` back, so both must be exactly right:

  * `before` is read BEFORE the upload (read after it, it is the new one);
  * `before` is null exactly when nothing was live, and "unknown" when the
    host would not answer that one read (the deploy still goes ahead);
  * a failed upload prints no line at all.

A folder leg run with `--keep-replaced-in <dir>` keeps in that folder every
file it replaced or removed, and lists every file and folder it added; run
without the flag it keeps nothing and runs rsync exactly as before.

No real host is ever called: the Netlify and Cloudflare calls are fakes, and
the folder leg runs the real launcher on a scratch folder, as
test_deploy_folder_target.py does. Run with:

    python3 scripts/test_deploy_says_what_it_replaced.py
"""
import io
import json
import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest import mock

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))
import folder_form_stand_in  # noqa: E402
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY_ROOT / "contracts"))

import contracts  # noqa: E402
import deploy  # noqa: E402
import toolchain_paths  # noqa: E402
from test_deploy_folder_target import (  # noqa: E402
    HAS_BASH, HAS_RSYNC, _a_working_folder,
)

MARKER = "PLANTOIR_DEPLOY_REPLACED:"
SITE_ID = "site-1"


def marker_lines(output: str) -> list:
    found = []
    for line in output.splitlines():
        if line.startswith(MARKER):
            found.append(line)
    return found


def the_one_line(test: unittest.TestCase, output: str) -> dict:
    lines = marker_lines(output)
    test.assertEqual(len(lines), 1, f"exactly one line per successful leg\n{output}")
    return json.loads(lines[0][len(MARKER):].strip())


class FakeNetlify:
    """Stands in for netlify_api. One site; its live deploy changes only when
    the fake upload finishes. `fail_get_number` makes that numbered GET of the
    site (1 is the first) fail as a host that will not answer."""

    def __init__(self, live: dict | None, fail_get_number: int | None = None):
        self.live = live
        self.fail_get_number = fail_get_number
        self.gets = 0

    def __call__(self, method, path, token, payload=None, headers=None, data=None):
        if method == "GET" and path == f"/sites/{SITE_ID}":
            self.gets += 1
            if self.gets == self.fail_get_number:
                raise RuntimeError("Netlify API error 503: try again")
            return {"id": SITE_ID, "ssl_url": "https://ics4u-s1.netlify.app",
                    "published_deploy": self.live}
        raise AssertionError(f"unexpected {method} {path}")


class ADeployThroughMain(unittest.TestCase):
    """Drives deploy.main() with every host call and every slow step faked."""

    def setUp(self):
        self.tmp = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.courses = Path(self.tmp) / "courses"
        self.course = self.courses / "ICS4U"
        public = self.course / ".merged_output" / "section1" / "public"
        public.mkdir(parents=True)
        (public / "index.html").write_text("<html>site</html>", encoding="utf-8")
        (self.course / "course_config.json").write_text(
            json.dumps({"course_code": "ICS4U", "section_numbers": [1]}), encoding="utf-8")
        self.events: list = []

    def run_main(self, target: str, patches: list) -> tuple:
        environment = {"NETLIFY_AUTH_TOKEN": "a-token", "CLOUDFLARE_API_TOKEN": "a-token",
                       "CLOUDFLARE_ACCOUNT_ID": "an-account",
                       "PLANTOIR_CONTRACTS_DIR": os.environ["PLANTOIR_CONTRACTS_DIR"]}
        output = io.StringIO()
        status = 0
        common = [
            mock.patch.dict("os.environ", environment, clear=True),
            mock.patch.object(sys, "argv", ["deploy.py", "--course", "ICS4U", "--section", "1",
                                            "--target", target]),
            mock.patch.object(toolchain_paths, "COURSES_DIR", self.courses),
            mock.patch.object(deploy, "COURSES_ROOT", self.courses),
            mock.patch.object(deploy, "_ensure_courses_gitignore", lambda: None),
            mock.patch.object(deploy, "load_teacher_last_name", lambda: None),
            mock.patch.object(deploy, "get_or_prompt_teacher_last_name", lambda: "Gordon"),
            mock.patch.object(deploy, "ensure_base_url_and_rebuild", lambda *arguments: None),
            mock.patch.object(deploy, "leg_custom_domain", lambda *arguments: ""),
            mock.patch.object(deploy.isolation_headers, "publish_headers", lambda *arguments: None),
            mock.patch.object(deploy, "write_netlify_headers_file", lambda *arguments: 0),
            mock.patch.object(deploy, "note_cloudflare_refusals", lambda *arguments: None),
            mock.patch.object(deploy, "deploys_to_cloudflare", lambda *arguments: False),
            mock.patch.object(deploy, "record_published_pages",
                              lambda *arguments, **keywords: self.events.append("recorded")),
            redirect_stdout(output),
        ]
        entered = []
        try:
            for patch in common + patches:
                patch.__enter__()
                entered.append(patch)
            try:
                deploy.main()
            except SystemExit as stop:
                status = stop.code if isinstance(stop.code, int) else 1
        finally:
            for patch in reversed(entered):
                patch.__exit__(None, None, None)
        return output.getvalue(), status

    # ---- Netlify ----

    def netlify_patches(self, fake: FakeNetlify, upload_fails: bool = False) -> list:
        def fake_manifest(site_id, token, root, draft=False, async_req=False, own_host=""):
            return {"id": "deploy-new", "required": [], "_sha_to_pairs": {}}

        def fake_upload(deploy_id, token, root, required_shas, sha_to_pairs):
            if upload_fails:
                raise RuntimeError("Netlify API error 500: upload refused")
            # The upload finishing is what makes the new deploy live.
            fake.live = {"id": deploy_id, "created_at": "2026-12-13T09:00:00.000Z"}
            self.events.append("uploaded")

        return [
            mock.patch.object(deploy, "netlify_api", fake),
            mock.patch.object(deploy, "create_delta_deploy", fake_manifest),
            mock.patch.object(deploy, "_upload_required_files", fake_upload),
        ]

    def save_netlify_site(self):
        deploy.save_netlify_marker(self.course, "1", {"id": SITE_ID, "url": "https://ics4u-s1.netlify.app"})

    def test_netlify_names_the_deploy_it_replaced_and_the_new_one(self):
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-old", "created_at": "2026-12-01T08:15:00.000Z"})
        output, status = self.run_main("netlify", self.netlify_patches(fake))
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertEqual(line, {"destination": "netlify", "site": SITE_ID, "before": "deploy-old",
                                "beforeCreated": "2026-12-01T08:15:00.000Z", "after": "deploy-new"})
        self.assertEqual(self.events, ["uploaded", "recorded"])
        self.assertGreater(output.index(MARKER), output.index("Deploy complete"),
                           "the line is printed only once the upload succeeded")

    def test_a_first_netlify_deploy_replaced_nothing(self):
        fake = FakeNetlify(live=None)
        site = {"id": SITE_ID, "ssl_url": "https://ics4u-s1.netlify.app"}
        made = mock.patch.object(deploy, "maybe_create_netlify_site_simple", lambda **keywords: site)
        output, status = self.run_main("netlify", self.netlify_patches(fake) + [made])
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertIsNone(line["before"])
        self.assertIsNone(line["beforeCreated"])
        self.assertEqual(line["after"], "deploy-new")

    def test_a_site_with_nothing_live_yet_replaced_nothing(self):
        self.save_netlify_site()
        fake = FakeNetlify(live=None)
        output, status = self.run_main("netlify", self.netlify_patches(fake))
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertIsNone(line["before"])
        self.assertEqual(line["after"], "deploy-new")

    def test_netlify_not_answering_the_before_read_still_deploys_and_says_unknown(self):
        self.save_netlify_site()
        # The first GET is the site check main() has always made; the second
        # is the read of what is live just before the upload.
        fake = FakeNetlify(live={"id": "deploy-old", "created_at": "2026-12-01T08:15:00.000Z"},
                           fail_get_number=2)
        output, status = self.run_main("netlify", self.netlify_patches(fake))
        self.assertEqual(status, 0, output)
        self.assertIn("uploaded", self.events)
        line = the_one_line(self, output)
        self.assertEqual(line["before"], "unknown")
        self.assertIsNone(line["beforeCreated"])
        self.assertEqual(line["after"], "deploy-new")

    def test_a_failed_netlify_upload_prints_no_line(self):
        self.save_netlify_site()
        fake = FakeNetlify(live={"id": "deploy-old", "created_at": "2026-12-01T08:15:00.000Z"})
        output, status = self.run_main("netlify", self.netlify_patches(fake, upload_fails=True))
        self.assertNotEqual(status, 0, output)
        self.assertEqual(marker_lines(output), [], output)

    # ---- Cloudflare ----

    def cloudflare_patches(self, live_before: str | None, fail_get_number: int | None = None,
                           upload_fails: bool = False) -> list:
        state = {"live": live_before, "gets": 0}

        def fake_api(method, path, token, payload=None):
            if method == "GET" and path == "/accounts/an-account/pages/projects/ics4u-s1":
                state["gets"] += 1
                if state["gets"] == fail_get_number:
                    raise RuntimeError("Cloudflare API error 503: try again")
                canonical = None
                if state["live"] is not None:
                    canonical = {"id": state["live"]}
                return {"name": "ics4u-s1", "subdomain": "ics4u-s1.pages.dev",
                        "canonical_deployment": canonical}
            raise AssertionError(f"unexpected {method} {path}")

        def fake_upload(public_dir, project_name, token, account_id):
            if upload_fails:
                raise RuntimeError("Cloudflare's deploy tool exited with code 1")
            state["live"] = "cf-new"
            self.events.append("uploaded")
            return "cf-new"

        return [
            mock.patch.object(deploy, "cloudflare_api", fake_api),
            mock.patch.object(deploy, "deploy_to_cloudflare", fake_upload),
        ]

    def save_cloudflare_project(self):
        deploy.save_cloudflare_marker(self.course, "1", {
            "name": "ics4u-s1", "id": "p", "subdomain": "ics4u-s1.pages.dev", "account_id": "an-account"})

    def test_cloudflare_names_the_deployment_it_replaced_and_the_new_one(self):
        self.save_cloudflare_project()
        output, status = self.run_main("cloudflare", self.cloudflare_patches("cf-old"))
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertEqual(line, {"destination": "cloudflare_pages", "project": "ics4u-s1",
                                "before": "cf-old", "after": "cf-new"})
        self.assertEqual(self.events, ["uploaded", "recorded"])

    def test_a_cloudflare_project_with_nothing_live_replaced_nothing(self):
        self.save_cloudflare_project()
        output, status = self.run_main("cloudflare", self.cloudflare_patches(None))
        self.assertEqual(status, 0, output)
        self.assertIsNone(the_one_line(self, output)["before"])

    def test_cloudflare_not_answering_the_before_read_still_deploys_and_says_unknown(self):
        self.save_cloudflare_project()
        # The first GET is the "was the project deleted?" check; the second is
        # the read of what is live just before the upload.
        output, status = self.run_main("cloudflare", self.cloudflare_patches("cf-old", fail_get_number=2))
        self.assertEqual(status, 0, output)
        line = the_one_line(self, output)
        self.assertEqual(line["before"], "unknown")
        self.assertEqual(line["after"], "cf-new")

    def test_a_failed_cloudflare_upload_prints_no_line(self):
        self.save_cloudflare_project()
        with self.assertRaises(RuntimeError):
            self.run_main("cloudflare", self.cloudflare_patches("cf-old", upload_fails=True))
        self.assertNotIn("uploaded", self.events)


class WranglerSaysWhichDeploymentItMade(unittest.TestCase):
    """The new Cloudflare id comes from wrangler's own machine-readable output
    file (WRANGLER_OUTPUT_FILE_PATH, a `pages-deploy-detailed` entry)."""

    def test_the_new_deployment_id_is_read_from_wranglers_output_file(self):
        seen: dict = {}

        def fake_run(command, env=None, **keywords):
            seen["env"] = env
            path = env["WRANGLER_OUTPUT_FILE_PATH"]
            with open(path, "a", encoding="utf-8", newline="\n") as written:
                written.write(json.dumps({"type": "wrangler-session", "version": 1}) + "\n")
                written.write(json.dumps({"type": "pages-deploy-detailed", "version": 1,
                                          "pages_project": "ics4u-s1",
                                          "deployment_id": "cf-new"}) + "\n")
            return subprocess.CompletedProcess(command, 0)

        with mock.patch.dict("os.environ", {}, clear=True), \
             mock.patch.object(deploy.subprocess, "run", fake_run):
            made = deploy.deploy_to_cloudflare(Path("/tmp/site/public"), "ics4u-s1", "a-token", "an-account")
        self.assertEqual(made, "cf-new")
        self.assertFalse(os.path.exists(seen["env"]["WRANGLER_OUTPUT_FILE_PATH"]),
                         "the output file is removed once read")


@unittest.skipUnless(HAS_BASH, "bash cannot reach a scratch folder here")
@unittest.skipUnless(HAS_RSYNC, "rsync is not installed")
class AFolderLeg(unittest.TestCase):

    def setUp(self):
        self.tmp = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.folder = _a_working_folder(self.tmp)
        built = self.folder / "courses" / "ICS4U" / ".merged_output" / "section1" / "public"
        (built / "sub").mkdir()
        (built / "sub" / "c.html").write_text("<html>c</html>", encoding="utf-8")
        folder_form_stand_in.made_ready_for_a_folder(built.parent)
        self.target = Path(self.tmp) / "out"
        published = self.target / "section1"
        published.mkdir(parents=True)
        # Replaced: a different size, so rsync's quick check sees it changed.
        (published / "index.html").write_text("<html>the older front page</html>", encoding="utf-8")
        (published / "gone.html").write_text("<html>taken down</html>", encoding="utf-8")
        # rsync is wrapped so every call's arguments are seen.
        self.calls = Path(self.tmp) / "rsync-calls.txt"
        wrapper_dir = Path(self.tmp) / "bin"
        wrapper_dir.mkdir()
        wrapper = wrapper_dir / "rsync"
        wrapper.write_text(
            "#!/bin/sh\n"
            f"printf '%s\\n' \"$@\" >> '{self.calls}'\n"
            f"printf '%s\\n' '--end--' >> '{self.calls}'\n"
            f"exec '{shutil.which('rsync')}' \"$@\"\n",
            encoding="utf-8", newline="\n")
        wrapper.chmod(0o755)
        self.wrapper_dir = wrapper_dir

    def run_launcher(self, extra: list):
        environment = dict(os.environ)
        environment["HOME"] = str(self.folder / "home")
        environment.pop("PLANTOIR_TRAIL_DIR", None)
        environment.pop("PWD", None)
        environment["RSYNC_RSH"] = "false"
        environment["PATH"] = str(self.wrapper_dir) + os.pathsep + environment.get("PATH", "")
        result = subprocess.run(
            ["bash", "./deploy.sh", "ICS4U", "1", "--to-folder", str(self.target),
             "--non-interactive", "--image", "no-such-image"] + extra,
            cwd=str(self.folder), capture_output=True, timeout=180, env=environment,
        )
        output = (result.stdout + result.stderr).decode("utf-8", "replace")
        self.assertEqual(result.returncode, 0, output)
        return output

    def rsync_calls(self) -> list:
        calls = []
        current = []
        for line in self.calls.read_text(encoding="utf-8").splitlines():
            if line == "--end--":
                # openrsync starts itself again as the receiving side
                # ("--server"); that is rsync's own business, not a call.
                if not current or current[0] != "--server":
                    calls.append(current)
                current = []
            else:
                current.append(line)
        return calls

    def test_with_the_flag_it_keeps_what_it_replaced_and_removed_and_lists_what_it_added(self):
        kept = Path(self.tmp) / "kept"
        output = self.run_launcher(["--keep-replaced-in", str(kept)])
        line = the_one_line(self, output)
        self.assertEqual(line["destination"], "local_folder")
        self.assertIsNone(line["before"])
        self.assertIsNone(line["after"])
        self.assertEqual(line["kept"], str(kept))
        self.assertEqual((kept / "index.html").read_text(encoding="utf-8"),
                         "<html>the older front page</html>")
        self.assertEqual((kept / "gone.html").read_text(encoding="utf-8"), "<html>taken down</html>")
        self.assertFalse((kept / "b.html").exists(), "an added file is not kept")
        self.assertFalse((kept / "sub").exists(), "an added folder is not kept")
        added = line["added"]
        self.assertIn("b.html", added)
        self.assertIn("sub/c.html", added)
        self.assertIn("sub", added, "an added folder is listed")
        self.assertGreater(added.index("sub"), added.index("sub/c.html"),
                           "a folder comes after its files")
        self.assertNotIn("index.html", added)
        # The mirror itself is today's: the removed page is gone, the new ones are there.
        published = self.target / "section1"
        self.assertFalse((published / "gone.html").exists())
        self.assertEqual((published / "index.html").read_text(encoding="utf-8"),
                         "<html>a built site</html>")
        self.assertTrue((published / "sub" / "c.html").exists())

    def test_without_the_flag_it_keeps_nothing_and_runs_rsync_as_today(self):
        output = self.run_launcher([])
        line = the_one_line(self, output)
        self.assertIsNone(line["kept"])
        self.assertIn("sub/c.html", line["added"])
        calls = self.rsync_calls()
        self.assertEqual(len(calls), 1, calls)
        self.assertEqual(calls[0][:3], ["-a", "--delete", "--itemize-changes"])
        self.assertEqual(len(calls[0]), 5, calls[0])
        self.assertTrue(calls[0][3].endswith("/section1/folder-site/"), calls[0])
        self.assertEqual(calls[0][4], str(self.target / "section1") + "/")
        # Nothing the deploy replaced or removed is left anywhere.
        for path in Path(self.tmp).rglob("*.html"):
            text = path.read_text(encoding="utf-8", errors="replace")
            self.assertNotIn("the older front page", text, str(path))
            self.assertNotIn("taken down", text, str(path))


class TheLineIsMachinery(unittest.TestCase):
    """transcriptStripping.machineLines: the console a teacher reads never
    shows it, on either app."""

    def test_deploy_py_prints_the_prefix_the_contract_lists(self):
        self.assertEqual(deploy.DEPLOY_REPLACED_MARKER, MARKER)

    def test_the_contract_lists_the_line_as_hidden_and_its_rule_matches_it(self):
        stripping = contracts.section("shared-rules", "transcriptStripping")
        machine = stripping["machineLines"]
        listed = []
        for case in machine["cases"]:
            if case["line"].startswith(MARKER):
                listed.append(case)
        self.assertEqual(len(listed), 1, "machineLines.cases should carry one PLANTOIR_DEPLOY_REPLACED: line")
        self.assertTrue(listed[0]["hidden"])
        self.assertIsNotNone(re.search(r"PLANTOIR_[A-Z_]+:", listed[0]["line"]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
