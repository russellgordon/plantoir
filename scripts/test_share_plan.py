#!/usr/bin/env python3
"""
`scripts/share_plan.py` (#709) against a stand-in Cloudflare: no network, no
account, no credential. The stand-in keeps projects and deployments as
Cloudflare does (measured 2026-11-12, documentation/07-deployment.md ->
"Sharing a unit plan (#709)"): every deploy is a deployment of its own, the
canonical one cannot be deleted, an older one keeps answering at its own
address until it is deleted, and the main address answers the canonical one.

What is proved, in the order the worst faults come:
  * nothing is called protected until the address has asked for the password
    (`notProtectedYet` otherwise), and every older deployment is deleted;
  * protection is sticky: a share with no flag keeps the last one asked for;
  * an open share leaves answer keys out;
  * the username and password are in no output, no marker, no staged file
    but the hash, and the file they came in is gone afterwards, even when the
    upload fails;
  * fail closed is set on every share and read back;
  * the address comes from Cloudflare's subdomain, never from the name.

Stdlib only. Run with:

    python3 scripts/test_share_plan.py
"""
import contextlib
import http.client
import re
import io
import json
import os
import shutil
import socket
import ssl
import subprocess
import sys
import tempfile
import threading
import unittest
import urllib.error
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[1]
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY / "contracts"))
os.environ.setdefault("PLANTOIR_SUPPORT_DIR", str(REPOSITORY / "support"))
sys.path.insert(0, str(REPOSITORY / "scripts"))

import share_plan  # noqa: E402
import unit_plan_site  # noqa: E402

TEMPLATE = REPOSITORY / "support" / "agent_guidance" / "skills" / "plantoir-unit-planning" / "template"
USERNAME = "colleague709"
PASSWORD = "Sunflower-Kettle-42"
TOKEN = "fake-token-never-real-709"
ACCOUNT = "fakeaccount709"


class FakeCloudflare:
    """Projects and deployments, answered the way Cloudflare answered."""

    def __init__(self):
        self.projects = {}
        self.calls = []
        self.subdomain_extra = ""
        self.taken = set()
        self.patch_fails = False
        self.patch_ignored = False
        self.delete_deployment_fails = False
        self.delete_project_fails = False
        self.staged = []
        self.counter = 0
        self.password = PASSWORD
        # How many times the upload's own question is answered "Project not
        # found" before Cloudflare knows a project it has just made (#1072).
        self.upload_refusals = 0
        self.upload_questions = 0

    def api(self, method, path, token, payload=None, timeout=None):
        assert token == TOKEN
        self.calls.append((method, path, payload))
        parts = path.split("?", 1)[0].split("/")
        # /accounts/{a}/pages/projects[/name[/deployments[/id]]]
        if len(parts) == 5 and method == "POST":
            name = payload["name"]
            if name in self.taken or name in self.projects:
                raise RuntimeError("Cloudflare API error 409: A project with this name already exists.")
            configs = {"production": {"fail_open": True}, "preview": {"fail_open": True}}
            for environment, values in (payload.get("deployment_configs") or {}).items():
                configs[environment].update(values)
            self.projects[name] = {"name": name, "subdomain": name + self.subdomain_extra + ".pages.dev",
                                   "deployment_configs": configs, "deployments": [], "canonical": None}
            return self.view(name)
        name = parts[5]
        if name not in self.projects:
            raise RuntimeError("Cloudflare API error 404: Project not found.")
        project = self.projects[name]
        if len(parts) == 6:
            if method == "GET":
                return self.view(name)
            if method == "PATCH":
                if self.patch_fails:
                    raise RuntimeError("Cloudflare API error 400: Request body is incorrect.")
                if not self.patch_ignored:
                    for environment, values in payload["deployment_configs"].items():
                        project["deployment_configs"][environment].update(values)
                return self.view(name)
            if method == "DELETE":
                if self.delete_project_fails:
                    raise RuntimeError("Cloudflare API error 400: too many deployments")
                del self.projects[name]
                return {}
        if len(parts) == 7 and parts[6] == "upload-token":
            self.upload_questions += 1
            if self.upload_refusals > 0:
                self.upload_refusals -= 1
                raise RuntimeError("Cloudflare API error 404: Project not found.")
            return {"jwt": "not-a-token"}
        if len(parts) == 9 and parts[8] == "rollback" and method == "POST":
            # Cloudflare's roll-back: the named copy is the live one again
            # (measured on the real account, 2026-12-23).
            for deployment in project["deployments"]:
                if deployment["id"] == parts[7]:
                    project["canonical"] = deployment["id"]
                    return self.view(name)
            raise RuntimeError("Cloudflare API error 404: Deployment not found.")
        if len(parts) == 7 and method == "GET":
            listed = []
            for deployment in project["deployments"]:
                listed.append({"id": deployment["id"], "uses_functions": deployment["worker"],
                               "deployment_trigger": {"metadata": {"commit_message": deployment["message"]}},
                               "url": f"https://{deployment['id']}.{project['subdomain']}"})
            return listed
        if len(parts) == 8 and method == "DELETE":
            deployment_id = parts[7]
            if deployment_id == project["canonical"]:
                raise RuntimeError("Cloudflare API error 400: You cannot delete the active production deployment.")
            if self.delete_deployment_fails:
                raise RuntimeError("Cloudflare API error 500: internal")
            kept = []
            for deployment in project["deployments"]:
                if deployment["id"] != deployment_id:
                    kept.append(deployment)
            project["deployments"] = kept
            return {}
        raise AssertionError(f"unexpected call {method} {path}")

    def view(self, name):
        project = self.projects[name]
        canonical = None
        for deployment in project["deployments"]:
            if deployment["id"] == project["canonical"]:
                canonical = {"id": deployment["id"], "uses_functions": deployment["worker"]}
        return {"name": name, "subdomain": project["subdomain"],
                "deployment_configs": json.loads(json.dumps(project["deployment_configs"])),
                # Long settled; NewProjectTests gives its own.
                "created_on": "2020-01-01T00:00:00.123456Z",
                "canonical_deployment": canonical}

    def deploy(self, public, name, token, account, commit_message=""):
        assert token == TOKEN and account == ACCOUNT
        assert name in self.projects, "deployed before the project existed"
        assert self.upload_refusals == 0, "deployed before Cloudflare took uploads to the project"
        files = {}
        for path in sorted(Path(public).rglob("*")):
            if path.is_file():
                files[path.relative_to(public).as_posix()] = path.read_bytes()
        self.staged.append({"files": files, "cwd": os.getcwd(), "public": str(public)})
        self.counter += 1
        worker = files.get("_worker.js", b"")
        found = re.search(rb'const SHARE = "([0-9a-f]*)";', worker)
        deployment = {"id": f"dep{self.counter}", "protected": b"const PROTECTED = true;" in worker,
                      "worker": bool(worker), "share": found.group(1).decode() if found else "",
                      "message": commit_message}
        self.projects[name]["deployments"].append(deployment)
        self.projects[name]["canonical"] = deployment["id"]

    def fetch(self, url, credential=None):
        for project in self.projects.values():
            base = f"https://{project['subdomain']}/"
            if url.startswith(base):
                for deployment in project["deployments"]:
                    if deployment["id"] == project["canonical"]:
                        return self.answer(deployment, url, base, credential)
        # A project that is not there answers as a deleted Pages project
        # did (measured 2026-11-12: 530, "error code: 1016").
        return 530, {}

    def answer(self, deployment, url, base, credential):
        """What one deployment answers, as its worker would."""
        share = {"x-plantoir-share": deployment["share"]} if deployment["worker"] else {}
        if deployment["protected"]:
            right = unit_plan_site.credential_b64(USERNAME, self.password)
            if credential != right:
                return 401, dict(share, **{"www-authenticate": 'Basic realm="x"'})
        if url != base:
            if deployment["worker"]:
                return 404, dict(share, **{"cache-control": "no-store"})
            return 404, {}
        return 200, share


class Clock:
    def __init__(self):
        self.seconds = 0.0

    def now(self):
        return self.seconds

    # The name deploy.py's own wait calls it by.
    monotonic = now

    def sleep(self, seconds):
        self.seconds += seconds


class ShareTestCase(unittest.TestCase):

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="plantoir-share-test-"))
        self.addCleanup(shutil.rmtree, self.tmp, True)
        self.courses = self.tmp / "courses"
        self.course_dir = self.courses / "SNC2D"
        shutil.copytree(TEMPLATE, self.course_dir / ".internal" / "planning")
        (self.course_dir / "course_config.json").write_text('{"course_code": "SNC2D"}', encoding="utf-8")
        pdfs = self.course_dir / ".internal" / "planning" / "unit" / "pdfs"
        pdfs.mkdir(parents=True, exist_ok=True)
        (pdfs / "Quiz 1 - Solutions.pdf").write_bytes(b"%PDF-1.4 invented key")
        (pdfs / "Quiz 1.pdf").write_bytes(b"%PDF-1.4 invented quiz")
        self.cloudflare = FakeCloudflare()
        self.clock = Clock()
        self.cred_file = self.tmp / "plan_cred"
        patches = {
            "cloudflare_api": self.cloudflare.api,
            "deploy_to_cloudflare": self.cloudflare.deploy,
            "fetch_address": self.cloudflare.fetch,
            "now": self.clock.now,
            "sleep": self.clock.sleep,
            "CRED_FILE": self.cred_file,
            # Never a real name server: what one says is
            # TheNameIsAskedForFirstTests' own.
            "what_cloudflare_says_of_the_name": lambda address: share_plan.NAME_PUBLISHED,
        }
        for name, value in patches.items():
            original = getattr(share_plan, name)
            setattr(share_plan, name, value)
            self.addCleanup(setattr, share_plan, name, original)
        # Never this computer's own processes: a putting back here is of an
        # invented share, and reading Windows' list takes about a second.
        original_list = share_plan.stop_preview.read_windows_processes
        share_plan.stop_preview.read_windows_processes = lambda: []
        self.addCleanup(setattr, share_plan.stop_preview, "read_windows_processes", original_list)
        original_remake = share_plan.deploy.cloudflare_api
        share_plan.deploy.cloudflare_api = self.cloudflare.api
        self.addCleanup(setattr, share_plan.deploy, "cloudflare_api", original_remake)
        original_time = share_plan.deploy.time
        share_plan.deploy.time = self.clock
        self.addCleanup(setattr, share_plan.deploy, "time", original_time)
        original_courses = share_plan.toolchain_paths.COURSES_DIR
        share_plan.toolchain_paths.COURSES_DIR = self.courses
        self.addCleanup(setattr, share_plan.toolchain_paths, "COURSES_DIR", original_courses)
        original_surname = share_plan.deploy.get_or_prompt_teacher_last_name
        share_plan.deploy.get_or_prompt_teacher_last_name = lambda: "gordon"
        self.addCleanup(setattr, share_plan.deploy, "get_or_prompt_teacher_last_name", original_surname)
        os.environ["CLOUDFLARE_API_TOKEN"] = TOKEN
        os.environ["CLOUDFLARE_ACCOUNT_ID"] = ACCOUNT
        self.addCleanup(os.environ.pop, "CLOUDFLARE_API_TOKEN", None)
        self.addCleanup(os.environ.pop, "CLOUDFLARE_ACCOUNT_ID", None)
        self.outputs = []
        # None: run under --non-interactive, where the rule decides. A string:
        # the teacher's answer to the open share's question.
        self.answer_the_lists = None
        original_input = share_plan.__builtins__["input"] if isinstance(share_plan.__builtins__, dict) else None
        self.questions = []

        def answering(question=""):
            self.questions.append(question)
            return self.answer_the_lists or ""

        import builtins
        original = builtins.input
        builtins.input = answering
        self.addCleanup(setattr, builtins, "input", original)

    def give_credential(self):
        self.cred_file.write_text(f"{USERNAME}:{PASSWORD}", encoding="utf-8")

    def run_share(self, *flags):
        arguments = ["--host-os", "mac", "--course", "SNC2D", "--year", "2026",
                     "--credential-file", str(self.cred_file)] + list(flags)
        if self.answer_the_lists is None:
            arguments.append("--non-interactive")
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            status = share_plan.main(arguments)
        text = out.getvalue()
        self.outputs.append(text)
        return status, text

    def marker(self):
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        if not path.exists():
            return None
        return json.loads(path.read_text(encoding="utf-8"))

    def before_file(self):
        return self.course_dir / ".cloudflare_sites" / "plans-2026.before"

    def phase(self):
        if not self.before_file().exists():
            return None
        return json.loads(self.before_file().read_text(encoding="utf-8"))["phase"]

    def assert_no_secret_anywhere(self):
        secrets = [PASSWORD, unit_plan_site.credential_b64(USERNAME, PASSWORD), TOKEN]
        for text in self.outputs:
            for secret in secrets:
                self.assertNotIn(secret, text)
        marker_text = json.dumps(self.marker() or {})
        for secret in secrets + [USERNAME, ACCOUNT]:
            self.assertNotIn(secret, marker_text)
        for staged in self.cloudflare.staged:
            for relative, data in staged["files"].items():
                for secret in (PASSWORD, USERNAME, unit_plan_site.credential_b64(USERNAME, PASSWORD)):
                    self.assertNotIn(secret.encode("utf-8"), data, relative)
        for _, _, payload in self.cloudflare.calls:
            for secret in (PASSWORD, USERNAME):
                self.assertNotIn(secret, json.dumps(payload or {}))
        self.assertFalse(self.cred_file.exists(), "the credential file was left behind")


class OpenShareTests(ShareTestCase):

    def test_an_open_share_proves_the_address_and_says_so(self):
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        marker = self.marker()
        self.assertFalse(marker["protected"])
        self.assertEqual(marker["asked"], "open")
        self.assertEqual(marker["answerKeys"], "out")
        self.assertEqual(marker["answerKeysLeftOut"], 1)
        self.assertIn("PLANTOIR_PLAN_SHARED: SNC2D 2026 https://", text)
        self.assertIn("protected:no failClosed:yes answerKeys:out units:1 oldCopies:0", text)
        files = self.cloudflare.staged[-1]["files"]
        self.assertIn("_headers", files)
        self.assertIn(b"const PROTECTED = false;", files["_worker.js"])
        self.assertNotIn(b'"unit/pdfs/Quiz 1 - Solutions.pdf"', files["_worker.js"])
        self.assertIn(b'"unit/pdfs/Quiz 1.pdf"', files["_worker.js"])
        self.assertNotIn("unit/pdfs/Quiz 1 - Solutions.pdf", files)
        self.assertIn("unit/pdfs/Quiz 1.pdf", files)
        self.assertIn("404.html", files)
        self.assert_no_secret_anywhere()

    def test_include_answer_keys_keeps_them_in_an_open_share(self):
        # A person answers the lists; with nobody there the keys are held
        # back unless --send-answer-keys-openly (UnattendedKeysTests).
        self.answer_the_lists = "y"
        status, text = self.run_share("--include-answer-keys")
        self.assertEqual(status, 0, text)
        self.assertIn("unit/pdfs/Quiz 1 - Solutions.pdf", self.cloudflare.staged[-1]["files"])
        self.assertEqual(self.marker()["answerKeys"], "in")

    def test_a_new_project_is_named_for_the_year_with_a_suffix_and_made_fail_closed(self):
        self.run_share()
        name = self.marker()["name"]
        self.assertRegex(name, r"^snc2d-plans-2026-27-gordon-[a-z0-9]{8}$")
        post = None
        for method, path, payload in self.cloudflare.calls:
            if method == "POST":
                post = payload
        self.assertEqual(post["deployment_configs"]["production"]["fail_open"], False)
        self.assertEqual(post["deployment_configs"]["preview"]["fail_open"], False)

    def test_the_address_is_cloudflares_subdomain_not_the_name(self):
        self.cloudflare.subdomain_extra = "-7xq"
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        marker = self.marker()
        self.assertEqual(marker["address"], f"https://{marker['name']}-7xq.pages.dev/")
        self.assertIn(marker["address"], text)

    def test_a_name_taken_in_the_account_gets_a_new_suffix(self):
        taken = []
        original = unit_plan_site.new_suffix
        answers = iter(["aaaaaaaa", "bbbbbbbb"])
        unit_plan_site.new_suffix = lambda: next(answers)
        self.addCleanup(setattr, unit_plan_site, "new_suffix", original)
        self.cloudflare.taken.add("snc2d-plans-2026-27-gordon-aaaaaaaa")
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertEqual(self.marker()["name"], "snc2d-plans-2026-27-gordon-bbbbbbbb")
        self.assertEqual(taken, [])

    def test_wrangler_runs_beside_the_staged_folder_and_the_folder_is_gone_afterwards(self):
        self.run_share()
        staged = self.cloudflare.staged[-1]
        self.assertEqual(Path(staged["public"]).parent.resolve(), Path(staged["cwd"]).resolve())
        self.assertFalse(Path(staged["public"]).exists())


class ANewProjectTakesUploadsLateTests(ShareTestCase):
    """#1072: Cloudflare can show a project it has just made and still answer
    wrangler's upload question with "Project not found"."""

    def test_a_first_share_waits_until_the_project_takes_uploads(self):
        self.cloudflare.upload_refusals = 3
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertEqual(self.cloudflare.upload_questions, 4)

    def test_a_project_made_again_is_waited_for_and_one_still_there_is_not(self):
        self.assertEqual(self.run_share()[0], 0)
        asked_by_the_first = self.cloudflare.upload_questions
        self.assertEqual(self.run_share()[0], 0)
        self.assertEqual(self.cloudflare.upload_questions, asked_by_the_first)
        del self.cloudflare.projects[self.marker()["name"]]
        self.cloudflare.upload_refusals = 3
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertEqual(self.cloudflare.upload_questions, asked_by_the_first + 4)


class ProtectedShareTests(ShareTestCase):

    def test_a_protected_share_asks_for_the_password_and_keeps_the_answer_keys(self):
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        marker = self.marker()
        self.assertTrue(marker["protected"])
        self.assertEqual(marker["answerKeys"], "in")
        files = self.cloudflare.staged[-1]["files"]
        self.assertIn(b"const PROTECTED = true;", files["_worker.js"])
        self.assertNotIn("_headers", files)
        self.assertIn("unit/pdfs/Quiz 1 - Solutions.pdf", files)
        self.assertIn("protected:yes", text)
        self.assert_no_secret_anywhere()

    def test_a_protected_share_with_no_password_given_is_refused_and_never_falls_back_to_open(self):
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D noPassword", text)
        self.assertEqual(self.cloudflare.staged, [])
        self.assertEqual(self.cloudflare.calls, [])

    def test_protection_is_sticky_and_only_remove_password_opens_it(self):
        self.give_credential()
        self.run_share("--protect")
        self.give_credential()
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertIn(b"const PROTECTED = true;", self.cloudflare.staged[-1]["files"]["_worker.js"])
        self.assertTrue(self.marker()["protected"])
        status, text = self.run_share("--remove-password")
        self.assertEqual(status, 0, text)
        self.assertIn(b"const PROTECTED = false;", self.cloudflare.staged[-1]["files"]["_worker.js"])
        self.assertFalse(self.marker()["protected"])
        self.assertEqual(self.marker()["subdomain"], self.cloudflare.view(self.marker()["name"])["subdomain"])
        self.assert_no_secret_anywhere()

    def test_a_sticky_share_with_no_password_handed_over_is_refused(self):
        self.give_credential()
        self.run_share("--protect")
        status, text = self.run_share()
        self.assertEqual(status, 1)
        self.assertIn("noPassword", text)

    def test_a_protected_share_the_address_does_not_prove_is_not_called_protected(self):
        self.give_credential()

        real = share_plan.fetch_address

        def never_answers(url, credential=None):
            # Until the website is gone again, which any address can say.
            return (None, {}) if self.cloudflare.projects else real(url, credential)

        share_plan.fetch_address = never_answers
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D notProtectedYet", text)
        self.assertNotIn("PLANTOIR_PLAN_SHARED", text)
        # Ruling 204: a first share leaves no website and no marker.
        self.assertEqual(self.cloudflare.projects, {})
        self.assertFalse((self.course_dir / ".cloudflare_sites" / "plans-2026.json").exists())
        self.assertGreaterEqual(self.clock.seconds, share_plan.PROOF_SECONDS)

    def test_a_changed_password_is_proved_by_the_new_password_not_the_old_deployments_401(self):
        self.give_credential()
        self.run_share("--protect")
        answers = {"calls": 0}
        fake_fetch = self.cloudflare.fetch

        def the_old_deployment_for_a_moment(url, credential=None):
            # The main address still answers the old deployment, which also
            # says 401 without a password, for the first few fetches.
            answers["calls"] += 1
            if answers["calls"] <= 3:
                if credential is None:
                    return 401, {"www-authenticate": 'Basic realm="x"'}
                return 401, {"www-authenticate": 'Basic realm="x"'}
            return fake_fetch(url, credential)

        share_plan.fetch_address = the_old_deployment_for_a_moment
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertIn("protected:yes", text)

    def test_every_older_deployment_is_deleted_and_the_current_one_kept(self):
        self.run_share()
        self.give_credential()
        self.run_share("--protect")
        name = self.marker()["name"]
        deployments = self.cloudflare.projects[name]["deployments"]
        self.assertEqual(len(deployments), 1)
        self.assertEqual(deployments[0]["id"], self.cloudflare.projects[name]["canonical"])
        self.assertTrue(deployments[0]["protected"])
        self.assertEqual(self.marker()["oldCopies"], 0)

    def test_an_older_deployment_that_cannot_be_deleted_is_said_and_counted(self):
        self.run_share()
        self.cloudflare.delete_deployment_fails = True
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertIn(share_plan.share_words()["refusals"]["oldCopyStillThere"], text)
        self.assertIn("oldCopies:1", text)
        self.assertEqual(self.marker()["oldCopies"], 1)

    def test_the_credential_and_the_staged_folder_go_even_when_the_upload_fails(self):
        self.give_credential()
        seen = []

        def failing(public, name, token, account, message=""):
            seen.append(public)
            raise RuntimeError("Cloudflare's deploy tool exited with code 1")

        share_plan.deploy_to_cloudflare = failing
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertFalse(self.cred_file.exists())
        self.assertFalse(Path(seen[0]).exists())
        self.assertNotIn(PASSWORD, text)


class StillOpenTests(ShareTestCase):
    """#1087: a password is said to be on only once no address the plans had
    opens without it. MUST-FAIL before it: the share said shared as soon as
    Cloudflare accepted the delete."""

    def setUp(self):
        super().setUp()
        self.run_share()
        self.address = self.marker()["address"]
        self.old_copy = "https://dep1." + self.marker()["subdomain"] + "/"
        self.looks = []
        self.give_credential()

    def the_old_copy_answers(self, answers):
        """The first copy's own address gives `answers` in order, the last
        repeated; every other address answers as the site does."""
        fake_fetch = self.cloudflare.fetch
        waiting = list(answers)

        def answering(url, credential=None):
            if url == self.old_copy:
                self.assertIsNone(credential, "looked at as a visitor with no password")
                self.looks.append(url)
                return (waiting.pop(0) if len(waiting) > 1 else waiting[0]), {}
            return fake_fetch(url, credential)

        share_plan.fetch_address = answering

    def test_a_deleted_copy_that_closes_late_is_waited_for(self):
        self.the_old_copy_answers([200, 200, 404])
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertGreaterEqual(len(self.looks), 5)
        self.assertNotIn("notSeenClosed", self.marker())
        self.assertTrue(self.marker()["protected"])
        self.assertNotIn("stillOpen", self.marker())
        self.assert_no_secret_anywhere()

    def test_a_copy_that_closes_and_opens_again_starts_the_count_again(self):
        self.the_old_copy_answers([404, 404, 200, 404])
        copy = share_plan.Watched(self.old_copy, share_plan.PASSWORD_CLOSED_COPY, share_plan.PASSWORD_OPEN)
        self.assertEqual(share_plan.wait_until_closed([copy], 60, TOKEN, ACCOUNT, "x"), [])
        self.assertEqual(len(self.looks), 6)

    def test_a_copy_that_opens_again_while_the_main_address_is_watched_is_not_closed(self):
        self.the_old_copy_answers([404] * 10 + [200])
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.marker()["stillOpen"], [self.old_copy])

    def test_a_copy_still_open_after_a_minute_is_said_and_never_called_protected(self):
        self.the_old_copy_answers([200])
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertGreaterEqual(self.clock.seconds, 60)
        for key in ("stillOpenTitle", "stillOpenMessage", "stillOpenAdvice"):
            self.assertIn(share_plan.share_words()["words"][key], text)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D stillOpenWithoutPassword", text)
        self.assertNotIn("PLANTOIR_PLAN_SHARED", text)
        marker = self.marker()
        self.assertFalse(marker["protected"])
        self.assertEqual(marker["stillOpen"], [self.old_copy])
        self.assertEqual(bar_for(marker), "stillOpen")
        self.assertIs(marker["provedProtected"], True, "the open copy is all that is missing")

    def test_plans_never_proved_are_not_left_for_the_app_to_call_protected(self):
        # unitPlanning.share.lookAgain: Cloudflare stops listing the copies
        # after the first round, so there may be one nobody can look at.
        self.the_old_copy_answers([200])
        real = share_plan.delete_older_deployments

        def not_all_listed(*arguments):
            return real(*arguments)[0], False

        share_plan.delete_older_deployments = not_all_listed
        self.addCleanup(setattr, share_plan, "delete_older_deployments", real)
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.marker()["stillOpen"], [self.old_copy])
        self.assertNotIn("provedProtected", self.marker())

    def test_the_next_share_forgets_what_the_last_one_proved(self):
        self.the_old_copy_answers([200])
        self.run_share("--protect")
        self.the_old_copy_answers([404])
        self.give_credential()
        self.assertEqual(self.run_share("--protect")[0], 0)
        self.assertNotIn("provedProtected", self.marker())

    def test_trying_again_looks_at_the_same_copy_again(self):
        self.the_old_copy_answers([200])
        self.run_share("--protect")
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, "the copy is no longer in Cloudflare's list, and it is still open")
        self.assertEqual(self.marker()["stillOpen"], [self.old_copy])
        self.the_old_copy_answers([404])
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertEqual(bar_for(self.marker()), "protected")

    def test_a_cancel_while_trying_again_never_says_protected(self):
        self.the_old_copy_answers([200])
        self.run_share("--protect")
        self.give_credential()

        def cancelled(*arguments, **keywords):
            raise Interrupted()

        original = share_plan.wait_until_closed
        share_plan.wait_until_closed = cancelled
        self.addCleanup(setattr, share_plan, "wait_until_closed", original)
        with self.assertRaises(Interrupted):
            self.run_share("--protect")
        self.assertEqual(bar_for(self.marker()), "unfinished", "nothing was looked at, so nothing is said to be open")
        self.assertIn(self.old_copy, self.marker()["notSeenClosed"])

    def test_stop_sharing_waits_for_that_copy_too(self):
        self.the_old_copy_answers([200])
        self.run_share("--protect")
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1, text)
        self.assertEqual(bar_for(self.marker()), "stopping")
        self.the_old_copy_answers([404])
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0, text)
        self.assertIsNone(self.marker())

    def test_a_main_address_that_opens_again_after_the_proof_is_said_to_be_open(self):
        # One that never proves the share at all is put back (PutBackTests).
        real = share_plan.fetch_address

        def open_after_the_proof(url, credential=None):
            if (share_plan.read_before(self.course_dir, 2026) or {}).get("phase") == "closing":
                return 200, {}
            return real(url, credential)

        share_plan.fetch_address = open_after_the_proof
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertIn("stillOpenWithoutPassword", text)
        self.assertEqual(self.marker()["stillOpen"], [self.address, self.old_copy])
        self.assertEqual(self.marker()["notSeenClosed"], [self.old_copy])

    def test_removing_the_password_keeps_the_list_and_waits_for_nothing(self):
        # Probe A of the review: dropped here, the copy was never looked at
        # again, by a later password or by Stop Sharing.
        self.the_old_copy_answers([200])
        self.run_share("--protect")
        before = self.clock.seconds
        status, text = self.run_share("--remove-password")
        self.assertEqual(status, 0, text)
        self.assertLessEqual(self.clock.seconds, before + 6, "looked at to tidy the list, and not waited for")
        self.assertNotIn("stillOpen", self.marker())
        self.assertIn(self.old_copy, self.marker()["notSeenClosed"])
        self.assertEqual(bar_for(self.marker()), "open")
        self.assertEqual(self.run_share("--stop")[0], 1, "and Stop Sharing still waits for it")

    def test_no_answer_is_not_closed(self):
        # Review M1, probes B, B2 and G.
        for silent in (None, 503, 502, 403):
            with self.subTest(answer=silent):
                self.setUp()
                self.the_old_copy_answers([silent])
                status, text = self.run_share("--protect")
                self.assertEqual(status, 1, text)
                self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D notProtectedYet", text)
                self.assertNotIn("PLANTOIR_PLAN_SHARED", text)
                marker = self.marker()
                self.assertEqual(bar_for(marker), "unfinished")
                self.assertNotIn("stillOpen", marker, "Plantoir did not see it open")
                self.assertEqual(marker["notSeenClosed"], [self.old_copy])

    def test_a_silent_try_again_keeps_the_copy_on_the_list(self):
        # Review M2, probes D1 to D3.
        self.the_old_copy_answers([200])
        self.run_share("--protect")
        looking = share_plan.fetch_address
        share_plan.fetch_address = lambda url, credential=None: (None, {})
        self.give_credential()
        self.assertEqual(self.run_share("--protect")[0], 1)
        self.assertIn(self.old_copy, self.marker()["notSeenClosed"])
        self.assertEqual(bar_for(self.marker()), "unfinished")
        share_plan.fetch_address = looking
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.marker()["stillOpen"], [self.old_copy])

    def test_a_cancel_during_the_first_wait_does_not_forget_the_copy(self):
        # Review H3, probes C and C2.
        self.the_old_copy_answers([200])
        original = share_plan.wait_until_closed

        def cancelled(*arguments, **keywords):
            raise Interrupted()

        share_plan.wait_until_closed = cancelled
        self.addCleanup(setattr, share_plan, "wait_until_closed", original)
        with self.assertRaises(Interrupted):
            self.run_share("--protect")
        self.assertEqual(bar_for(self.marker()), "unfinished")
        self.assertFalse(self.marker()["protected"])
        share_plan.wait_until_closed = original
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.marker()["stillOpen"], [self.old_copy])

    def test_a_copy_cloudflare_will_not_delete_is_looked_at(self):
        # Review L1, probe H.
        self.cloudflare.delete_deployment_fails = True
        self.the_old_copy_answers([200])
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertEqual(bar_for(self.marker()), "stillOpen")
        self.assertEqual(self.marker()["oldCopies"], 1)

    def test_a_password_is_not_on_while_cloudflare_will_not_list_the_copies(self):
        real = self.cloudflare.api

        def no_list(method, path, token, payload=None, timeout=None):
            if method == "GET" and path.endswith("/deployments"):
                raise RuntimeError("Cloudflare API error 500: internal")
            return real(method, path, token, payload, timeout)

        share_plan.cloudflare_api = no_list
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertIn(" notProtectedYet", text)
        self.assertEqual(bar_for(self.marker()), "unfinished")

    def test_slow_copies_do_not_stretch_the_minute(self):
        # Review L3: each fetch may take 15 s.
        def slow(url, credential=None):
            self.clock.sleep(15)
            return None, {}

        share_plan.fetch_address = slow
        watched = []
        for number in range(12):
            watched.append(share_plan.Watched(f"https://c{number}.x/", share_plan.PASSWORD_CLOSED_COPY,
                                              share_plan.PASSWORD_OPEN))
        remaining = share_plan.wait_until_closed(watched, 60, TOKEN, ACCOUNT, "x")
        self.assertEqual(len(remaining), 12)
        self.assertLessEqual(self.clock.seconds, 75)


class MainAddressTests(ShareTestCase):
    """unitPlanning.share.watchedAddresses.mainAddress (review R1): the main
    address goes on giving the version before now and then. The clock is the
    test's own, so nothing here waits."""

    def the_main_address_gives_the_version_before_at(self, seconds, answer=(200, {})):
        """Every other fetch answers as the site does. `seconds` count from
        the first look after the older copies were asked to go."""
        fake = self.cloudflare.fetch
        started = []
        real_wait = share_plan.wait_until_closed

        def waiting(*arguments, **keywords):
            started.append(self.clock.seconds)
            return real_wait(*arguments, **keywords)

        def fetching(url, credential=None):
            if started and url == self.address and self.clock.seconds - started[-1] in seconds:
                return answer
            return fake(url, credential)

        share_plan.wait_until_closed = waiting
        self.addCleanup(setattr, share_plan, "wait_until_closed", real_wait)
        share_plan.fetch_address = fetching
        return started

    def test_every_case(self):
        rules = share_plan.share_words()["watchedAddresses"]["mainAddress"]
        self.assertEqual(
            (rules["watchedAtLeast"], rules["closedForTheLast"], rules["giveUpAt"]),
            (share_plan.MAIN_WATCHED_SECONDS, share_plan.MAIN_CLOSED_SECONDS, share_plan.MAIN_GIVE_UP_SECONDS))
        for case in rules["cases"]:
            for flag in ("--protect", "--stop"):
                with self.subTest(case=case["name"], flag=flag):
                    self.setUp()
                    self.run_share()
                    self.address = self.marker()["address"]
                    at = case["openAt"] or case["unknownAt"]
                    answer = (200, {}) if case["openAt"] else (500, {})
                    started = self.the_main_address_gives_the_version_before_at(at, answer)
                    self.give_credential()
                    status, text = self.run_share(flag)
                    took = self.clock.seconds - started[0]
                    if case["closedAt"] is None:
                        self.assertEqual(status, 1, text)
                        self.assertEqual(took, rules["giveUpAt"])
                        self.assertFalse(self.marker()["protected"])
                    else:
                        self.assertEqual(status, 0, text)
                        self.assertEqual(took, case["closedAt"])

    def test_plans_that_asked_for_a_password_before_are_not_waited_for(self):
        self.give_credential()
        self.run_share("--protect")
        self.assertLess(self.clock.seconds, 10, "a first share has no version before it")
        self.address = self.marker()["address"]
        started = self.the_main_address_gives_the_version_before_at([])
        self.give_credential()
        self.assertEqual(self.run_share("--protect")[0], 0)
        self.assertLess(self.clock.seconds - started[0], 10)

    def test_an_answer_plantoir_cannot_read_reopens_the_main_address(self):
        # A copy may still be on its way when the main address has closed.
        item = share_plan.Watched("https://x/", share_plan.PASSWORD_CLOSED_MAIN, share_plan.PASSWORD_OPEN, True)
        share_plan.fetch_address = lambda url, credential=None: (401, {})
        self.assertEqual(share_plan.wait_until_closed([item], 90, TOKEN, ACCOUNT, "x"), [])
        self.assertTrue(item.is_closed)
        share_plan.fetch_address = lambda url, credential=None: (None, {})
        item.look(share_plan.Turn(TOKEN, ACCOUNT, "x"), 0)
        self.assertFalse(item.is_closed)
        self.assertFalse(item.seen_open, "nobody saw it open")

    def test_a_404_does_not_close_the_main_address(self):
        # Review R5.
        item = share_plan.Watched("https://x/", share_plan.PASSWORD_CLOSED_MAIN, share_plan.PASSWORD_OPEN, True)
        share_plan.fetch_address = lambda url, credential=None: (404, {})
        self.assertEqual(share_plan.wait_until_closed([item], 90, TOKEN, ACCOUNT, "x"), [item])


class NewProjectTests(ShareTestCase):
    """unitPlanning.share.watchedAddresses.aNewProject (review R2)."""

    def setUp(self):
        super().setUp()
        self.run_share()
        self.address = self.marker()["address"]
        self.copy = "https://dep1." + self.address[len("https://"):]
        self.project_age = 20
        self.silent_until_age = 135
        self.after = 404
        real_api, real_fetch = self.cloudflare.api, self.cloudflare.fetch
        began = self.clock.seconds
        made = share_plan.dt.datetime(2026, 12, 1, 12, 0, 0, tzinfo=share_plan.dt.timezone.utc)

        def age():
            return self.project_age + self.clock.seconds - began

        def api(method, path, token, payload=None, timeout=None):
            answer = real_api(method, path, token, payload, timeout)
            if method == "GET" and isinstance(answer, dict) and "canonical_deployment" in answer:
                answer["created_on"] = "2026-12-01T12:00:00.123456Z"
            return answer

        def fetching(url, credential=None):
            if url == self.copy:
                return (None, {}) if age() < self.silent_until_age else (self.after, {})
            return real_fetch(url, credential)

        original = share_plan.utc_now
        share_plan.utc_now = lambda: made + share_plan.dt.timedelta(seconds=age())
        self.addCleanup(setattr, share_plan, "utc_now", original)
        share_plan.cloudflare_api = api
        share_plan.fetch_address = fetching
        self.age = age

    def test_a_password_or_a_stop_just_after_the_first_share_is_waited_out(self):
        self.assertEqual(share_plan.share_words()["watchedAddresses"]["aNewProject"]["settledAt"],
                         share_plan.NEW_PROJECT_SETTLED_SECONDS)
        for flag in ("--protect", "--stop"):
            with self.subTest(flag=flag):
                self.setUp()
                self.give_credential()
                status, text = self.run_share(flag)
                self.assertEqual(status, 0, text)
                self.assertLessEqual(self.age(), 150)

    def test_a_copy_that_refuses_the_handshake_closes_a_stop_only_once_the_project_is_settled(self):
        silent_and_real = share_plan.fetch_address

        def refusing(url, credential=None):
            if url == self.copy:
                return None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}
            return silent_and_real(url, credential)

        share_plan.fetch_address = refusing
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0, text)
        self.assertGreaterEqual(self.age(), 150)

    def refuse_the_copy(self):
        real = share_plan.fetch_address

        def refusing(url, credential=None):
            if url == self.copy:
                return None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}
            return real(url, credential)

        share_plan.fetch_address = refusing

    def test_an_age_that_cannot_be_read_is_not_old_enough(self):
        dated = share_plan.cloudflare_api
        for given in ("no record", None, "", "last week", "2026-12-01T12:00:00+05:00"):
            with self.subTest(given=given):
                self.setUp()
                dated = share_plan.cloudflare_api

                def undated(method, path, token, payload=None, timeout=None):
                    answer = dated(method, path, token, payload, timeout)
                    if isinstance(answer, dict) and "created_on" in answer:
                        if given == "no record":
                            raise RuntimeError("Cloudflare API error 500: internal")
                        answer["created_on"] = given
                    return answer

                share_plan.cloudflare_api = undated
                self.refuse_the_copy()
                began = self.clock.seconds
                status, text = self.run_share("--stop")
                self.assertEqual(status, 0, text)
                self.assertGreaterEqual(self.clock.seconds - began, 150)

    def test_try_again_knows_the_projects_age_though_its_record_is_gone(self):
        self.after = 200
        self.silent_until_age = 0
        refuse_from = self.clock.seconds + 90
        real = share_plan.fetch_address

        def open_then_refusing(url, credential=None):
            if url == self.copy and self.clock.seconds >= refuse_from:
                return None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}
            return real(url, credential)

        # The copy opens to the end, so the stop gives up on a young project.
        self.project_age = -20
        share_plan.fetch_address = open_then_refusing
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.marker()["createdOn"], "2026-12-01T12:00:00Z")
        self.assertLess(self.age(), 85)
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0, text)
        self.assertGreaterEqual(self.age(), 150)
        self.assertLess(self.age(), 160, "the age is the project's, not the Try Again's")

    def test_an_open_share_keeps_a_copy_that_refuses_the_handshake_on_its_list(self):
        # The project is still there, so its certificate has not gone.
        self.refuse_the_copy()
        self.assertEqual(self.run_share()[0], 0)
        self.assertEqual(self.marker()["notSeenClosed"], [self.copy])

    def test_a_copy_still_silent_then_is_not_called_closed(self):
        self.silent_until_age = 10_000
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertIn(" notProtectedYet", text)
        self.assertLess(self.age(), 155)
        self.assertEqual(self.marker()["notSeenClosed"], [self.copy])

    def test_an_older_project_is_not_waited_for_longer(self):
        self.project_age = 10_000
        self.silent_until_age = 100_000
        self.give_credential()
        self.assertEqual(self.run_share("--protect")[0], 1)
        self.assertLessEqual(self.clock.seconds, 95)

    def test_a_wrong_clock_never_lengthens_the_wait_past_a_new_projects(self):
        # By this computer's clock the project is made an hour from now.
        self.project_age = -3600
        self.silent_until_age = 100_000
        self.assertEqual(share_plan.seconds_until_settled({"created_on": "2026-12-01T12:00:00Z"}), 150)
        began = self.clock.seconds
        self.give_credential()
        self.assertEqual(self.run_share("--protect")[0], 1)
        self.assertLessEqual(self.clock.seconds - began, 155)

    def test_a_copy_seen_open_does_not_lengthen_the_wait(self):
        self.silent_until_age = 0
        self.after = 200
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertIn(" stillOpenWithoutPassword", text)
        self.assertLessEqual(self.clock.seconds, 95)


class NewWebsiteTestCase(ShareTestCase):
    """A share whose website Cloudflare makes at the first tick of the clock."""

    MADE = share_plan.dt.datetime(2026, 12, 27, 5, 0, 0, tzinfo=share_plan.dt.timezone.utc)

    def setUp(self):
        super().setUp()
        self.rule = share_plan.share_words()["proof"]["aNewWebsite"]
        self.settled_at = share_plan.share_words()["watchedAddresses"]["aNewProject"]["settledAt"]
        self.created_on = "2026-12-27T05:00:00.123456Z"
        # Every moment the address was asked while the website was there: the
        # proof's own looks, for a first share that is put back deletes it.
        self.looks = []
        real_api = self.cloudflare.api

        def api(method, path, token, payload=None, timeout=None):
            answer = real_api(method, path, token, payload, timeout)
            if isinstance(answer, dict) and "created_on" in answer:
                answer["created_on"] = self.created_on
            return answer

        original = share_plan.utc_now
        share_plan.utc_now = lambda: self.MADE + share_plan.dt.timedelta(seconds=self.clock.seconds)
        self.addCleanup(setattr, share_plan, "utc_now", original)
        share_plan.cloudflare_api = api


class FirstShareWaitsForItsWebsiteTests(NewWebsiteTestCase):
    """unitPlanning.share.proof.aNewWebsite (#1212): a website Cloudflare has
    only just made is waited for while its address gives no answer of its own,
    until the project is settled; any other answer ends at the minute."""

    def the_address_gives(self, answer_at):
        """`answer_at(second, url)` is what the address gives, None for what
        this share's own website would."""
        real = self.cloudflare.fetch

        def fetching(url, credential=None):
            if not self.cloudflare.projects:
                return real(url, credential)
            self.looks.append(self.clock.seconds)
            given = answer_at(self.clock.seconds, url)
            return real(url, credential) if given is None else given

        share_plan.fetch_address = fetching

    @staticmethod
    def answer_named(word):
        if word == "noAnswer":
            return None, {}
        if word == "nameNotFound":
            return None, {share_plan.GONE_KEY: "nameNotFound"}
        if word == "handshakeRefused":
            return None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}
        return int(word), {}

    def test_a_first_share_waits_for_a_website_that_is_not_answering_yet(self):
        self.assertGreaterEqual(len(self.rule["notReadyYet"]), 9)
        for word in self.rule["notReadyYet"]:
            with self.subTest(answer=word):
                self.setUp()
                self.the_address_gives(lambda second, url: self.answer_named(word) if second < 100 else None)
                status, text = self.run_share()
                self.assertEqual(status, 0, text)
                self.assertIn("PLANTOIR_PLAN_SHARED: SNC2D", text)
                self.assertNotIn("PLANTOIR_PLAN_REFUSED", text)
                self.assertLessEqual(self.clock.seconds, 104, "it goes on as soon as the website answers")

    def test_a_first_share_with_a_password_waits_too(self):
        self.give_credential()
        self.the_address_gives(lambda second, url: (None, {}) if second < 100 else None)
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertIn("protected:yes", text)

    def test_a_page_that_is_there_before_the_rest_of_the_website_is_waited_for(self):
        self.the_address_gives(
            lambda second, url: (404, {}) if second < 100 and "plantoir-not-shared-" in url else None)
        status, text = self.run_share()
        self.assertEqual(status, 0, text)

    def test_a_website_that_never_answers_is_given_up_on_once_it_is_settled(self):
        self.the_address_gives(lambda second, url: (None, {}))
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D notAnsweringYet", text)
        self.assertEqual(self.cloudflare.projects, {}, "put back as it was (ruling 204)")
        self.assertGreaterEqual(self.looks[-1], self.settled_at)
        self.assertLessEqual(self.looks[-1], self.settled_at + share_plan.PROOF_EVERY)

    def test_an_answer_that_is_not_this_shares_ends_at_the_minute(self):
        self.assertGreaterEqual(len(self.rule["answered"]), 4)
        for word in self.rule["answered"]:
            with self.subTest(answer=word):
                self.setUp()
                self.the_address_gives(lambda second, url: self.answer_named(word))
                status, text = self.run_share()
                self.assertEqual(status, 1, text)
                self.assertIn(" notAnsweringYet", text)
                self.assertLessEqual(self.looks[-1], share_plan.PROOF_SECONDS + share_plan.PROOF_EVERY)

    def test_an_error_from_the_shares_own_worker_is_an_answer(self):
        self.the_address_gives(lambda second, url: (500, {"x-plantoir-share": "any"}))
        self.assertEqual(self.run_share()[0], 1)
        self.assertLessEqual(self.looks[-1], share_plan.PROOF_SECONDS + share_plan.PROOF_EVERY)

    def test_the_longer_wait_ends_at_the_first_answer_that_is_not_this_shares(self):
        self.the_address_gives(lambda second, url: (None, {}) if second < 80 else (403, {}))
        self.assertEqual(self.run_share()[0], 1)
        self.assertGreaterEqual(self.looks[-1], 80)
        self.assertLessEqual(self.looks[-1], 80 + share_plan.PROOF_EVERY)

    def test_a_website_that_has_long_been_up_gets_the_minute_alone(self):
        self.created_on = "2026-12-26T05:00:00.123456Z"
        self.the_address_gives(lambda second, url: (None, {}))
        self.assertEqual(self.run_share()[0], 1)
        self.assertLessEqual(self.looks[-1], share_plan.PROOF_SECONDS + share_plan.PROOF_EVERY)

    def test_an_age_that_cannot_be_read_counts_from_the_start_of_the_proof(self):
        self.created_on = ""
        self.the_address_gives(lambda second, url: (None, {}))
        self.assertEqual(self.run_share()[0], 1)
        self.assertGreaterEqual(self.looks[-1] - self.looks[0], self.settled_at)
        self.assertLessEqual(self.looks[-1] - self.looks[0], self.settled_at + share_plan.PROOF_EVERY)

    def proof_lines(self, text):
        found = []
        for line in text.splitlines():
            if line.startswith("PLANTOIR_PLAN_PROOF:"):
                found.append(line)
        return found

    def test_a_failed_proof_leaves_what_the_address_answered_in_the_log(self):
        other = "0123456789abcdef"
        cases = [
            ("page", (None, {}), "noAnswer 150s"),
            ("page", (None, {share_plan.GONE_KEY: "nameNotFound"}), "nameNotFound 150s"),
            ("page", (None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}), "handshakeRefused 150s"),
            ("page", (404, {}), "404 150s"),
            ("page", (200, {}), "200 60s"),
            ("page", (200, {"x-plantoir-share": other}), "200,anotherShare 60s"),
            ("pageNotShared", (404, {}), "404 150s"),
        ]
        for asked, given, says in cases:
            with self.subTest(asked=asked, says=says):
                self.setUp()
                self.the_address_gives(
                    lambda second, url: given if asked == "page" or "plantoir-not-shared-" in url else None)
                status, text = self.run_share()
                self.assertEqual(status, 1, text)
                self.assertEqual(self.proof_lines(text), [f"PLANTOIR_PLAN_PROOF: SNC2D {asked} {says}"])
                self.assertNotIn(other, text)

    def test_a_failed_proof_with_a_password_never_writes_it(self):
        self.give_credential()
        real = self.cloudflare.fetch

        def refuses_the_password(url, credential=None):
            if credential is not None and self.cloudflare.projects:
                return real(url, None)
            return real(url, credential)

        share_plan.fetch_address = refuses_the_password
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.proof_lines(text), ["PLANTOIR_PLAN_PROOF: SNC2D pageWithPassword 401,thisShare 60s"])
        self.assert_no_secret_anywhere()

    def test_a_proved_share_leaves_no_such_line(self):
        self.assertEqual(self.proof_lines(self.run_share()[1]), [])

    def cloudflares_record_during_the_proof(self, answer):
        """`answer(second)` for each question about the project that the proof
        asks, None for the record itself. Returns the time limits given."""
        real_api, real_look = share_plan.cloudflare_api, share_plan._look_for_the_proof
        proving = []
        limits = []

        def look(*arguments):
            proving.append(True)
            try:
                return real_look(*arguments)
            finally:
                proving.pop()

        def api(method, path, token, payload=None, timeout=None):
            if proving:
                limits.append(timeout)
                given = answer(self.clock.seconds)
                if given is not None:
                    raise given
            return real_api(method, path, token, payload, timeout)

        share_plan.cloudflare_api = api
        share_plan._look_for_the_proof = look
        self.addCleanup(setattr, share_plan, "_look_for_the_proof", real_look)
        return limits

    def test_the_proofs_question_to_cloudflare_has_a_time_limit(self):
        limits = self.cloudflares_record_during_the_proof(lambda second: None)
        self.assertEqual(self.run_share()[0], 0)
        self.assertEqual(limits, [15])

    def test_a_good_share_is_not_put_back_because_cloudflares_record_could_not_be_asked(self):
        self.the_address_gives(lambda second, url: (None, {}) if second < 100 else None)
        self.cloudflares_record_during_the_proof(
            lambda second: RuntimeError("Cloudflare API error 500: internal") if second < 110 else None)
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertIn("PLANTOIR_PLAN_SHARED: SNC2D", text)

    def test_a_record_that_can_never_be_asked_still_ends_the_wait(self):
        self.cloudflares_record_during_the_proof(lambda second: TimeoutError())
        self.the_address_gives(lambda second, url: None)
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertEqual(self.proof_lines(text), ["PLANTOIR_PLAN_PROOF: SNC2D cloudflaresRecord noAnswer 150s"])


class TheNameIsAskedForFirstTests(NewWebsiteTestCase):
    """unitPlanning.share.proof.aNewWebsite.theNameFirst (#1245): a new
    website's address is not opened until Cloudflare's own name servers have
    its name, because a computer that once heard "no address" goes on saying
    so from memory."""

    def setUp(self):
        super().setUp()
        self.name_rule = self.rule["theNameFirst"]
        self.opened_at = []

    def the_name_is_there_from(self, second, servers_say=None):
        """A computer that remembers: one look before `second`, and the name is
        not found however often it is asked again."""
        real = self.cloudflare.fetch
        remembered = []

        def fetching(url, credential=None):
            if not self.cloudflare.projects:
                return real(url, credential)
            self.opened_at.append(self.clock.seconds)
            if self.clock.seconds < second:
                remembered.append(url)
            if remembered:
                return None, {share_plan.GONE_KEY: "nameNotFound"}
            return real(url, credential)

        def saying(address):
            if servers_say is not None:
                return servers_say
            return share_plan.NAME_PUBLISHED if self.clock.seconds >= second else share_plan.NAME_NOT_PUBLISHED

        share_plan.fetch_address = fetching
        share_plan.what_cloudflare_says_of_the_name = saying

    def name_lines(self, text):
        found = []
        for line in text.splitlines():
            if line.startswith("PLANTOIR_PLAN_NAME:"):
                found.append(line)
        return found

    def test_a_name_that_comes_a_moment_late_does_not_fail_the_share(self):
        self.the_name_is_there_from(5)
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertGreaterEqual(self.opened_at[0], 5, "never opened before its name is there")
        self.assertEqual(self.name_lines(text), ["PLANTOIR_PLAN_NAME: published 6s"])

    def test_with_a_password_too(self):
        self.give_credential()
        self.the_name_is_there_from(5)
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertIn("protected:yes", text)

    def test_a_name_that_never_comes_ends_with_one_real_look(self):
        self.the_name_is_there_from(10000)
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D notAnsweringYet", text)
        self.assertEqual(len(self.opened_at), 1)
        settled_at = share_plan.NEW_PROJECT_SETTLED_SECONDS
        self.assertGreaterEqual(self.opened_at[0], settled_at - share_plan.PROOF_EVERY)
        self.assertLessEqual(self.opened_at[0], settled_at + share_plan.PROOF_EVERY)

    def test_name_servers_that_cannot_be_asked_hold_nothing_up(self):
        self.the_name_is_there_from(0, servers_say=share_plan.NAME_NOT_KNOWN)
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertEqual(self.opened_at[0], 0)

    def test_a_website_that_is_there_already_is_opened_at_once(self):
        asked = []
        share_plan.what_cloudflare_says_of_the_name = lambda address: asked.append(address)
        share_plan.fetch_address = lambda url, credential=None: (403, {})
        share_plan.prove("https://x.pages.dev/", False, None, TOKEN, ACCOUNT, "x", "1")
        self.assertEqual(asked, [])

    # What a name server sends back, byte by byte.
    HOST = "ics3u-plans.pages.dev"

    def message(self, code, answers=(), authorities=(), from_its_own_server=True):
        question = share_plan.name_question(7, self.HOST)
        flags = (0x8400 if from_its_own_server else 0x8000) | code
        out = share_plan.struct.pack(">HHHHHH", 7, flags, 1, len(answers), len(authorities), 0) + question[12:]
        for kind, data in tuple(answers) + tuple(authorities):
            # The name is given by pointing at the one in the question.
            out += b"\xc0\x0c" + share_plan.struct.pack(">HHIH", kind, 1, 1800, len(data)) + data
        return out

    def test_what_each_answer_of_a_name_server_means(self):
        address = (share_plan.RECORD_ADDRESS, bytes([192, 0, 2, 1]))
        zone = (share_plan.RECORD_START_OF_ZONE, b"\x00\x00" + bytes(20))
        sent_on = (share_plan.RECORD_NAME_SERVER, b"\x02ns\xc0\x18")
        cases = {
            "address": self.message(0, [address]),
            "otherName": self.message(0, [(share_plan.RECORD_OTHER_NAME, b"\x01x\x00")]),
            "noSuchName": self.message(3, [], [zone]),
            "nameWithoutAnAddress": self.message(0, [], [zone]),
            "noSuchNameFromAnotherServer": self.message(3, [], [zone], from_its_own_server=False),
            "nameWithoutAnAddressFromAnotherServer": self.message(0, [], [zone], from_its_own_server=False),
            "sentOn": self.message(0, [], [sent_on], from_its_own_server=False),
            "refused": self.message(5),
        }
        self.assertEqual(sorted(cases), sorted(self.name_rule["answers"]))
        for name, message in cases.items():
            with self.subTest(answer=name):
                self.assertEqual(share_plan.what_the_answer_says(message)[0], self.name_rule["answers"][name])
        self.assertEqual(share_plan.what_the_answer_says(cases["sentOn"])[1], ["ns.pages.dev"])

    def servers_answer(self, answers):
        original = share_plan.ask_name_server
        share_plan.ask_name_server = lambda server, host: answers[server]
        self.addCleanup(setattr, share_plan, "ask_name_server", original)
        return share_plan.what_name_servers_say(self.HOST, ("one", "two"))

    def test_the_servers_are_the_contracts(self):
        self.assertEqual(list(share_plan.PAGES_NAME_SERVERS), self.name_rule["servers"])

    def test_every_server_that_answers_must_have_the_name(self):
        there = self.message(0, [(share_plan.RECORD_ADDRESS, bytes(4))])
        not_there = self.message(3)
        self.assertEqual(self.servers_answer({"one": there, "two": there}), "published")
        self.assertEqual(self.servers_answer({"one": there, "two": not_there}), "notPublished")
        self.assertEqual(self.servers_answer({"one": None, "two": there}), "published")
        self.assertEqual(self.servers_answer({"one": None, "two": None}), "couldNotAsk")
        self.assertEqual(self.servers_answer({"one": b"\x00" * 13, "two": there[:40]}), "couldNotAsk")

    def test_a_server_that_sends_the_asker_on_is_followed_once(self):
        sent_on = self.message(0, [], [(share_plan.RECORD_NAME_SERVER, b"\x02ns\xc0\x18")])
        not_there = self.message(3)
        self.assertEqual(
            self.servers_answer({"one": sent_on, "two": sent_on, "ns.pages.dev": not_there}), "notPublished")
        self.assertEqual(
            self.servers_answer({"one": sent_on, "two": sent_on, "ns.pages.dev": sent_on}), "couldNotAsk")

    def test_a_server_that_never_answers_could_not_be_asked(self):
        """A network that drops the question: a silent stand-in, and the real
        question with its real time limit, made short."""
        longest = len(share_plan.PAGES_NAME_SERVERS) * share_plan.NAME_SERVER_TRIES * share_plan.NAME_SERVER_SECONDS
        self.assertEqual(longest, 8, "the contract and documentation/07 say about 8 s")
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as silent:
            silent.bind(("127.0.0.1", 0))
            for name, value in {"NAME_SERVER_PORT": silent.getsockname()[1], "NAME_SERVER_SECONDS": 0.05}.items():
                original = getattr(share_plan, name)
                setattr(share_plan, name, value)
                self.addCleanup(setattr, share_plan, name, original)
            says = share_plan.what_name_servers_say(self.HOST, ("127.0.0.1", "127.0.0.1"))
            self.assertEqual(says, "couldNotAsk")
            silent.settimeout(5)
            for _ in range(4):
                silent.recvfrom(4096)

    def test_the_question_goes_straight_to_the_server(self):
        """A stand-in name server on this computer alone."""
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as server:
            server.bind(("127.0.0.1", 0))
            server.settimeout(5)
            original = share_plan.NAME_SERVER_PORT
            share_plan.NAME_SERVER_PORT = server.getsockname()[1]
            self.addCleanup(setattr, share_plan, "NAME_SERVER_PORT", original)
            heard = []

            def answer():
                question, asker = server.recvfrom(4096)
                heard.append(question)
                server.sendto(question[:2] + self.message(3)[2:], asker)

            answering = threading.Thread(target=answer)
            answering.start()
            message = share_plan.ask_name_server("127.0.0.1", self.HOST)
            answering.join()
        self.assertEqual(share_plan.what_the_answer_says(message), ("notPublished", []))
        self.assertEqual(heard[0][2:], share_plan.name_question(0, self.HOST)[2:])


class TheListStaysShortTests(ShareTestCase):
    """Review R4."""

    def test_open_plans_updated_often_do_not_grow_the_list(self):
        for _ in range(4):
            self.assertEqual(self.run_share()[0], 0)
        self.assertNotIn("notSeenClosed", self.marker())

    def test_the_network_is_asked_about_once_a_turn(self):
        asked = []
        share_plan.cloudflare_api = lambda *arguments, **keywords: asked.append(1) or {}
        share_plan.fetch_address = lambda url, credential=None: (None, {share_plan.GONE_KEY: "nameNotFound"})
        watched = []
        for number in range(9):
            watched.append(share_plan.Watched(f"https://c{number}.x/", share_plan.STOP_CLOSED_COPY,
                                              share_plan.STOP_OPEN))
        self.assertEqual(share_plan.wait_until_closed(watched, 60, TOKEN, ACCOUNT, "x"), [])
        self.assertEqual(len(asked), 3)


class WhatAnAnswerMeansTests(ShareTestCase):
    """unitPlanning.share.watchedAddresses, through the real fetch_address."""

    REAL_FETCH = staticmethod(share_plan.fetch_address)

    def the_network_gives(self, outcome):
        """Every fetch ends in `outcome`: a status, or an error."""
        class Opener:
            def open(self, request, timeout=None):
                if isinstance(outcome, int):
                    raise urllib.error.HTTPError(request.full_url, outcome, "x", {}, None)
                raise urllib.error.URLError(outcome)

        share_plan.fetch_address = self.REAL_FETCH
        original = share_plan.urllib.request.build_opener
        share_plan.urllib.request.build_opener = lambda *handlers: Opener()
        self.addCleanup(setattr, share_plan.urllib.request, "build_opener", original)

    def offline(self, *arguments, **keywords):
        raise urllib.error.URLError(socket.gaierror(socket.EAI_NONAME, "no such name"))

    def test_every_answer(self):
        self.assertEqual(share_plan.share_words()["watchedAddresses"]["inARow"], share_plan.AGREEING_ANSWERS)
        no_name = socket.gaierror(socket.EAI_NONAME, "no such name")
        refused = ssl.SSLError(1, "handshake failure")
        refused.reason = "SSLV3_ALERT_HANDSHAKE_FAILURE"
        errors = {"handshakeRefused": refused, "handshakeRefusedOffline": refused,
                  "handshakeRefusedStillListed": refused, "handshakeRefusedTooYoung": refused,
                  "nameNotFound": no_name, "nameNotFoundOffline": no_name, "noAnswer": TimeoutError("timed out")}
        kinds = {
            "mainWithAPassword": (share_plan.PASSWORD_CLOSED_MAIN, share_plan.PASSWORD_OPEN),
            "copyWithAPassword": (share_plan.PASSWORD_CLOSED_COPY, share_plan.PASSWORD_OPEN),
            "mainWhenStopping": (share_plan.STOP_CLOSED_MAIN, share_plan.STOP_OPEN),
            "copyWhenStopping": (share_plan.STOP_CLOSED_COPY, share_plan.STOP_OPEN),
        }
        for case in share_plan.share_words()["watchedAddresses"]["cases"]:
            for kind, (closed, opened) in kinds.items():
                with self.subTest(answer=case["answer"], kind=kind):
                    word = case["answer"]
                    self.the_network_gives(errors[word] if word in errors else int(word))
                    share_plan.cloudflare_api = self.offline if word.endswith("Offline") else self.cloudflare.api
                    if word.endswith("StillListed"):
                        share_plan.cloudflare_api = lambda *arguments, **keywords: {"name": "gone-project"}
                    item = share_plan.Watched("https://c.x.pages.dev/", closed, opened)
                    item.look(share_plan.Turn(TOKEN, ACCOUNT, "gone-project"), 0,
                              settled_after=150 if word.endswith("TooYoung") else 0)
                    found = "closed" if item.agreeing else "open" if item.seen_open else "unknown"
                    self.assertEqual(found, case[kind])

    def a_page_is_cut_off(self, headers):
        class Answer:
            status = 200

            def __init__(self):
                self.headers = headers

            def __enter__(self):
                return self

            def __exit__(self, *problem):
                return False

            def read(self):
                raise http.client.IncompleteRead(b"<html>")

        class Opener:
            def open(self, request, timeout=None):
                return Answer()

        share_plan.fetch_address = self.REAL_FETCH
        original = share_plan.urllib.request.build_opener
        share_plan.urllib.request.build_opener = lambda *handlers: Opener()
        self.addCleanup(setattr, share_plan.urllib.request, "build_opener", original)

    def test_a_page_cut_off_is_an_open_address_and_not_silence(self):
        copy = share_plan.Watched("https://c.x/", share_plan.PASSWORD_CLOSED_COPY, share_plan.PASSWORD_OPEN)
        share_plan.fetch_address = lambda url, credential=None: (404, {})
        self.assertEqual(share_plan.wait_until_closed([copy], 60, TOKEN, ACCOUNT, "x"), [])
        self.a_page_is_cut_off({})
        copy.look(share_plan.Turn(TOKEN, ACCOUNT, "x"), 0)
        self.assertTrue(copy.seen_open)
        self.assertFalse(copy.is_closed)

    def test_a_page_cut_off_proves_no_share(self):
        share_plan.cloudflare_api = lambda *arguments, **keywords: {"canonical_deployment": {"uses_functions": True}}
        for cut_off in (False, True):
            page = {"x-plantoir-share": "abc"}
            if cut_off:
                page[share_plan.CUT_OFF_KEY] = "yes"
            missing = {"x-plantoir-share": "abc", "cache-control": "no-store"}
            share_plan.fetch_address = lambda url, credential=None: (200, page) if url == "https://x/" else (404, missing)
            look = share_plan._look_for_the_proof("https://x/", False, None, TOKEN, ACCOUNT, "x", "abc")
            self.assertEqual(look.found,
                             share_plan.NOT_PROVED if cut_off else share_plan.PROVED)

    def test_only_the_servers_own_refusal_is_a_refused_handshake(self):
        # A filter's certificate, and a connection cut off part way.
        for problem in (ssl.SSLCertVerificationError(1, "certificate verify failed"),
                        ssl.SSLEOFError(8, "EOF occurred"), ConnectionResetError()):
            with self.subTest(problem=type(problem).__name__):
                self.the_network_gives(problem)
                self.assertEqual(share_plan.fetch_address("https://c.x.pages.dev/"), (None, {}))

    def test_a_resolver_that_cannot_be_reached_says_nothing(self):
        # Review H2, probe E: the real error, not a stand-in for the fetch.
        self.the_network_gives(socket.gaierror(socket.EAI_AGAIN, "try again"))
        self.assertEqual(share_plan.fetch_address("https://x.pages.dev/"), (None, {}))

    def test_a_stop_while_offline_is_never_called_stopped(self):
        for number in (socket.EAI_NONAME, socket.EAI_AGAIN):
            with self.subTest(number=number):
                self.setUp()
                self.run_share()
                real = self.cloudflare.api
                deleted = []

                def drops_after_the_delete(method, path, token, payload=None, timeout=None):
                    if deleted:
                        self.offline()
                    if method == "DELETE":
                        deleted.append(path)
                    return real(method, path, token, payload, timeout)

                share_plan.cloudflare_api = drops_after_the_delete
                self.the_network_gives(socket.gaierror(number, "x"))
                status, text = self.run_share("--stop")
                self.assertEqual(status, 1, text)
                self.assertIn(share_plan.share_words()["words"]["stopNotCheckedMessage"], text)
                self.assertNotIn(share_plan.share_words()["words"]["stopUnconfirmedMessage"], text)
                self.assertEqual(bar_for(self.marker()), "stopNotChecked")


class EdgeCacheTests(ShareTestCase):

    def test_an_open_share_without_the_worker_in_front_is_not_called_shared(self):
        def no_worker(url, credential=None):
            return (200, {}) if url.endswith("/") else (404, {})

        share_plan.fetch_address = no_worker
        status, text = self.run_share()
        self.assertEqual(status, 1)
        self.assertIn("notAnsweringYet", text)
        self.assertNotIn("PLANTOIR_PLAN_SHARED", text)


class FailClosedTests(ShareTestCase):

    def test_fail_closed_is_set_and_read_back_on_every_share(self):
        self.run_share()
        self.run_share()
        patches = 0
        for method, path, payload in self.cloudflare.calls:
            if method == "PATCH":
                patches += 1
                self.assertEqual(payload, {"deployment_configs": share_plan.fail_closed_configs()})
        self.assertEqual(patches, 2)
        self.assertTrue(self.marker()["failClosed"])

    def test_a_refused_patch_records_fail_open_and_shares_anyway(self):
        self.cloudflare.patch_fails = True
        self.cloudflare.api  # the creating POST still carries it; make the project fail open
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertFalse(self.marker()["failClosed"])
        self.assertIn("failClosed:no", text)

    def test_a_read_back_that_disagrees_records_fail_open(self):
        self.run_share()
        name = self.marker()["name"]
        self.cloudflare.projects[name]["deployment_configs"]["preview"]["fail_open"] = True
        self.cloudflare.patch_ignored = True
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertFalse(self.marker()["failClosed"])


class FullAccountTests(ShareTestCase):

    def test_a_full_account_is_told_apart_from_a_name_taken(self):
        # Review R3: whatever HTTP status Cloudflare gives it.
        asked = []

        def full(method, path, token, payload=None, timeout=None):
            asked.append(method)
            raise share_plan.deploy.CloudflareAccountFull("Cloudflare API error 409: (its own words)")

        share_plan.cloudflare_api = full
        with self.assertRaises(share_plan.deploy.CloudflareAccountFull):
            share_plan.make_project(TOKEN, ACCOUNT, "SNC2D", 2026)
        self.assertEqual(asked, ["POST"])

    def test_a_full_account_is_said_in_the_ruled_words(self):
        # #723, ruling 142.
        real = self.cloudflare.api

        def full(method, path, token, payload=None, timeout=None):
            if method == "POST":
                raise share_plan.deploy.CloudflareAccountFull("Cloudflare API error 400: (its own words)")
            return real(method, path, token, payload, timeout)

        share_plan.cloudflare_api = full
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertIn("❌ Your Cloudflare account has no room for another website.\n", text)
        self.assertIn("such as one from an earlier year. Its address will stop working.\n", text)
        self.assertIn("cloudflareSaidNo", text)
        self.assertIsNone(self.marker())


class CheckFirstTests(ShareTestCase):

    def test_a_plan_with_problems_is_refused_before_anything_is_sent(self):
        (self.course_dir / ".internal" / "planning" / "robots.txt").unlink()
        status, text = self.run_share()
        self.assertEqual(status, 1)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D checkFound 1", text)
        # One thing is said as one (ruling 211.F6).
        self.assertIn("❌ " + share_plan.share_words()["refusalsOfOne"]["checkFound"], text)
        self.assertIn("Plantoir found 1 thing to fix in ", text)
        self.assertEqual(self.cloudflare.calls, [])
        self.assertEqual(self.cloudflare.staged, [])

    def test_a_reference_course_is_refused(self):
        (self.course_dir / "course_config.json").write_text(
            '{"course_code": "SNC2D", "kept_for_reference": true}', encoding="utf-8")
        status, text = self.run_share()
        self.assertEqual(status, 1)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D referenceCourse", text)
        self.assertEqual(self.cloudflare.calls, [])


class StopTests(ShareTestCase):

    def test_stop_deletes_the_project_and_the_marker(self):
        self.run_share()
        name = self.marker()["name"]
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0, text)
        self.assertNotIn(name, self.cloudflare.projects)
        self.assertIsNone(self.marker())
        self.assertRegex(text, r"PLANTOIR_PLAN_STOPPED: SNC2D 2026 https://\S+ deleted")

    def test_stop_with_nothing_shared_is_already_gone(self):
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0)
        self.assertIn("PLANTOIR_PLAN_STOPPED: SNC2D 2026 none alreadyGone", text)

    def test_stop_of_a_project_deleted_elsewhere_is_already_gone(self):
        self.run_share()
        del self.cloudflare.projects[self.marker()["name"]]
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0)
        self.assertIn(" alreadyGone", text)
        self.assertIsNone(self.marker())

    def test_a_stop_that_fails_keeps_the_marker(self):
        self.run_share()
        self.cloudflare.delete_project_fails = True
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1)
        self.assertIn(" failed", text)
        self.assertIsNotNone(self.marker())
        self.assertIn(share_plan.share_words()["words"]["stopFailed"], text)


class MarkerTests(ShareTestCase):

    def test_the_marker_holds_the_contracts_keys_and_no_account_id(self):
        self.give_credential()
        self.run_share("--protect")
        marker = self.marker()
        expected = []
        for key in share_plan.share_words()["markerFile"]["keys"]:
            if key not in ("newPasswordWaiting", "stillOpen", "notSeenClosed", "provedProtected", "createdOn"):
                expected.append(key)
        self.assertEqual(sorted(marker), sorted(expected))
        self.assertNotIn("account_id", marker)
        self.assertNotIn("id", marker)
        # A POSIX mode means nothing on NTFS: Windows reports 0o666 (438)
        # for any file that is not read-only, whatever chmod was asked
        # (measured on Windows 11 Pro 26200, step 0 of v2.0.0). The marker's
        # privacy there comes from where it lives and its ACL, which is the
        # Windows app's own design (#824), so the mode is asserted elsewhere.
        if os.name != "nt":
            mode = (self.course_dir / ".cloudflare_sites" / "plans-2026.json").stat().st_mode & 0o777
            self.assertEqual(mode, 0o600)

    def test_every_mode_case(self):
        for case in share_plan.share_words()["modeCases"]["cases"]:
            with self.subTest(case=case):
                marker = None if case["marker"] is None else {"asked": "protected" if case["marker"] else "open"}
                protected = share_plan.decide_protected(marker, case["flag"] == "--protect",
                                                        case["flag"] == "--remove-password")
                self.assertEqual(protected, case["protected"])


def bar_for(marker, phase=None):
    """The share bar's reading of a marker (unitPlanning.share.barCases),
    written out here so the interruption cases can say what a teacher sees."""
    if phase == "sending":
        return "notPutBack"
    if not marker or not marker.get("address"):
        return "notShared"
    if marker.get("state") == "stopping":
        return "stopping" if marker.get("stillOpen") else "stopNotChecked"
    if marker.get("asked") == "protected" and marker.get("stillOpen"):
        return "stillOpen"
    if marker.get("state") == "sending":
        return "unfinished"
    return "protected" if marker.get("protected") else "open"


class Interrupted(BaseException):
    """A Cancel or a crash: not an Exception, so nothing catches it on the way."""


class InterruptionTests(ShareTestCase):
    """unitPlanning.share.interruptionCases: a share stopped part way leaves a
    marker that says no more than the site does (review H1)."""

    def interrupt(self, point):
        cloudflare = self.cloudflare
        if point == "afterTheProject":
            def stop_here(*arguments, **keywords):
                raise Interrupted()
            share_plan.wait_for_project = stop_here
        elif point == "beforeTheUpload":
            def stop_here(public, name, token, account, message=""):
                raise Interrupted()
            share_plan.deploy_to_cloudflare = stop_here
        elif point == "afterTheUpload":
            def stop_here(public, name, token, account, message=""):
                cloudflare.deploy(public, name, token, account, message)
                raise Interrupted()
            share_plan.deploy_to_cloudflare = stop_here
        elif point in ("duringTheProof", "duringStopSharing"):
            def stop_here(url, credential=None):
                raise Interrupted()
            share_plan.fetch_address = stop_here
        elif point == "duringTheDeletes":
            real = cloudflare.api

            def stop_here(method, path, token, payload=None, timeout=None):
                if method == "DELETE" and "/deployments/" in path:
                    raise Interrupted()
                return real(method, path, token, payload)
            share_plan.cloudflare_api = stop_here
        elif point == "duringTheWait":
            def stop_here(*arguments, **keywords):
                raise Interrupted()
            original = share_plan.wait_until_closed
            share_plan.wait_until_closed = stop_here
            self.addCleanup(setattr, share_plan, "wait_until_closed", original)

    def test_every_interruption_case(self):
        original_wait = share_plan.wait_for_project
        original_closed = share_plan.wait_until_closed
        self.addCleanup(setattr, share_plan, "wait_for_project", original_wait)
        for case in share_plan.share_words()["interruptionCases"]["cases"]:
            with self.subTest(case=case["name"]):
                self.setUp()
                share_plan.wait_for_project = original_wait
                share_plan.wait_until_closed = original_closed
                if case["before"] == "protected":
                    self.give_credential()
                    self.assertEqual(self.run_share("--protect")[0], 0)
                elif case["before"] == "openWithKeys":
                    self.assertEqual(self.run_share("--include-answer-keys", "--send-answer-keys-openly")[0], 0)
                elif case["before"] == "open":
                    self.assertEqual(self.run_share()[0], 0)
                flags = {"shareOpen": [], "shareProtected": ["--protect"], "removePassword": ["--remove-password"],
                         "stop": ["--stop"]}[case["choice"]]
                if "--protect" in flags:
                    self.give_credential()
                self.interrupt(case["point"])
                with self.assertRaises(Interrupted):
                    self.run_share(*flags)
                share_plan.wait_for_project = original_wait
                marker = self.marker()
                expect = case["marker"]
                self.assertEqual((marker or {}).get("state"), expect["state"], marker)
                self.assertEqual(bool((marker or {}).get("protected")), expect["protected"], marker)
                self.assertEqual(bool((marker or {}).get("address")), expect["address"], marker)
                if "oldCopies" in expect:
                    self.assertEqual((marker or {}).get("oldCopies", 0) > 0, expect["oldCopies"], marker)
                if "notSeenClosed" in expect:
                    self.assertEqual(bool((marker or {}).get("notSeenClosed")), expect["notSeenClosed"], marker)
                if "keysLeftOutLine" in expect:
                    line = (not (marker or {}).get("protected")) and (marker or {}).get("answerKeysLeftOut", 0) > 0
                    self.assertEqual(line, expect["keysLeftOutLine"], marker)
                self.assertEqual(bar_for(marker, self.phase()), case["bar"], marker)
                self.assertFalse(self.cred_file.exists(), "the credential file was left behind")


class PutBackTestCase(ShareTestCase):
    """What a stop at a chosen point needs."""

    CHOICES = {"shareOpen": [], "shareProtected": ["--protect"], "removePassword": ["--remove-password"]}

    def setUp(self):
        super().setUp()
        self.answer_the_lists = "y"
        self.originals = {}
        for name in ("wait_for_project", "make_project", "cloudflare_api", "deploy_to_cloudflare", "fetch_address"):
            self.originals[name] = getattr(share_plan, name)
            self.addCleanup(setattr, share_plan, name, self.originals[name])
        self.original_input = __import__("builtins").input
        self.late_copy = None

    def share_before(self, before):
        if before == "protected":
            self.give_credential()
            self.assertEqual(self.run_share("--protect")[0], 0)
        elif before == "open":
            self.assertEqual(self.run_share()[0], 0)

    def everything(self):
        """What a colleague, Cloudflare and Plantoir's own record say."""
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        website = {}
        for name, project in self.cloudflare.projects.items():
            ids = []
            for deployment in project["deployments"]:
                ids.append(deployment["id"])
            base = f"https://{project['subdomain']}/"
            website[name] = (project["canonical"], ids, self.cloudflare.fetch(base)[0],
                             self.cloudflare.fetch(base, unit_plan_site.credential_b64(USERNAME, PASSWORD))[0])
        return website, path.read_bytes() if path.exists() else None

    def stop_at(self, point):
        cloudflare = self.cloudflare

        def stop_here(*arguments, **keywords):
            raise Interrupted()

        def stop_after(*arguments, **keywords):
            cloudflare.deploy(*arguments, **keywords)
            raise Interrupted()

        def stop_and_arrive_late(*arguments, **keywords):
            # The staged folder goes with the share; the request had left.
            files = Path(arguments[0])
            kept = self.tmp / "the-request"
            shutil.copytree(files, kept, dirs_exist_ok=True)
            self.late_copy = (self.clock.now() + 3, (kept,) + arguments[1:])
            raise Interrupted()

        if point == "atTheLists":
            def answer_then_stop(question=""):
                # The app writes the teacher's choices before it answers.
                path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
                marker = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}
                marker["documents"] = {"shared": [], "heldBack": []}
                share_plan.write_marker(path, marker)
                raise Interrupted()
            __import__("builtins").input = answer_then_stop
        elif point == "beforeTheProject":
            def api(method, path, token, payload=None, timeout=None):
                if method in ("POST", "PATCH"):
                    raise Interrupted()
                return cloudflare.api(method, path, token, payload)
            share_plan.cloudflare_api = api
        elif point == "afterTheProject":
            def make_then_stop(method, path, token, payload=None, timeout=None):
                answer = cloudflare.api(method, path, token, payload)
                if method in ("POST", "PATCH"):
                    raise Interrupted()
                return answer
            share_plan.cloudflare_api = make_then_stop
        elif point in ("beforeTheUpload", "duringTheUpload"):
            share_plan.deploy_to_cloudflare = stop_here
        elif point == "afterTheUpload":
            share_plan.deploy_to_cloudflare = stop_after
        elif point == "theCopyComesLate":
            share_plan.deploy_to_cloudflare = stop_and_arrive_late
        elif point == "duringTheProof":
            share_plan.fetch_address = stop_here
        else:
            raise AssertionError(point)

    def let_go(self):
        for name, value in self.originals.items():
            setattr(share_plan, name, value)
        __import__("builtins").input = self.original_input
        if self.late_copy is not None:
            real = self.cloudflare.api

            def api(method, path, token, payload=None, timeout=None):
                if self.late_copy is not None and self.clock.now() >= self.late_copy[0]:
                    arguments = self.late_copy[1]
                    self.late_copy = None
                    if arguments[1] in self.cloudflare.projects:
                        self.cloudflare.deploy(*arguments)
                return real(method, path, token, payload)
            share_plan.cloudflare_api = api

    def stop_a_share(self, choice, point):
        flags = self.CHOICES[choice]
        if "--remove-password" not in flags:
            # Handed over for plans that ask for one already, whatever is asked.
            self.give_credential()
        self.stop_at(point)
        with self.assertRaises(Interrupted):
            self.run_share(*flags)
        self.let_go()


class PutBackTests(PutBackTestCase):
    """unitPlanning.share.stopPutsBack (#992): after a Cancel or a kill at any
    point of a share, --put-back leaves the address, the password protection
    and the marker exactly as before the share began, or says it did not."""

    def test_every_point_ends_exactly_as_before(self):
        points = share_plan.share_words()["stopPutsBack"]["points"]
        self.assertEqual(len(points), 8)
        for before in ("none", "open", "protected"):
            for choice in self.CHOICES:
                for point in points:
                    with self.subTest(before=before, choice=choice, point=point):
                        self.setUp()
                        self.share_before(before)
                        was = self.everything()
                        self.stop_a_share(choice, point)
                        status, text = self.run_share("--put-back", "--cancelled")
                        self.assertEqual(status, 0, text)
                        self.assertEqual(self.everything(), was, text)
                        self.assertIsNone(self.late_copy, "the late copy was not waited for")
                        outcome = "nothingToPutBack" if point == "atTheLists" else "putBack"
                        self.assertIn(f"PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 {outcome}", text)
                        self.assertNotEqual(self.phase(), "sending")
                        # A first share's project goes before a late copy comes.
                        went_live = (point in ("afterTheUpload", "duringTheProof")
                                     or point == "theCopyComesLate" and before != "none")
                        self.assertEqual("newVersionWasLive" in text, went_live, text)
                        self.assert_no_secret_anywhere()

    def test_every_moment_a_call_is_made_is_as_before_or_finished(self):
        """A stop at the n-th call to Cloudflare or to the address, for every
        n: never anything between the two ends."""
        n = 0
        finished = 0
        put_back = 0
        while True:
            n += 1
            self.setUp()
            self.share_before("protected")
            was = self.everything()
            calls = {"made": 0}
            cloudflare = self.cloudflare

            def counting(real):
                def called(*arguments, **keywords):
                    calls["made"] += 1
                    if calls["made"] == n:
                        raise Interrupted()
                    return real(*arguments, **keywords)
                return called

            share_plan.cloudflare_api = counting(cloudflare.api)
            share_plan.fetch_address = counting(cloudflare.fetch)
            try:
                self.run_share("--remove-password")
                ended = True
            except Interrupted:
                ended = False
            self.let_go()
            if ended:
                break
            status, text = self.run_share("--put-back", "--cancelled")
            self.assertEqual(status, 0, (n, text))
            if self.everything() == was:
                put_back += 1
            else:
                finished += 1
                marker = self.marker()
                self.assertEqual((marker["state"], marker["protected"], marker["oldCopies"]), ("shared", False, 0), n)
                self.assertIn("PLANTOIR_PLAN_SHARED:", text)
                self.assertIn("PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel", text)
                self.assertNotIn(" putBack", text)
                self.assertEqual(len(self.cloudflare.projects[marker["name"]]["deployments"]), 1, n)
        self.assertGreater(put_back, 5)
        self.assertGreater(finished, 1)

    def test_it_waits_ten_quiet_seconds_and_no_minute_when_nothing_went_live(self):
        self.share_before("open")
        self.stop_a_share("shareOpen", "duringTheUpload")
        start = self.clock.now()
        self.run_share("--put-back", "--cancelled")
        self.assertGreaterEqual(self.clock.now() - start, 10)
        self.assertLess(self.clock.now() - start, 15)

    def test_the_minute_is_not_ended_early_by_good_answers(self):
        self.share_before("protected")
        self.stop_a_share("removePassword", "afterTheUpload")
        project = list(self.cloudflare.projects.values())[0]
        new = project["deployments"][-1]
        start = self.clock.now()

        def slow_servers(url, credential=None):
            # Bad at first and once more after 24 s of good answers.
            waited = self.clock.now() - start
            if waited < 12 or 36 <= waited < 38:
                return self.cloudflare.answer(new, url, f"https://{project['subdomain']}/", credential)
            return self.cloudflare.fetch(url, credential)

        share_plan.fetch_address = slow_servers
        status, text = self.run_share("--put-back", "--cancelled")
        self.assertEqual(status, 0, text)
        self.assertGreaterEqual(self.clock.now() - start, 60)

    def test_quit_does_not_wait_out_the_minute(self):
        self.share_before("protected")
        self.stop_a_share("removePassword", "afterTheUpload")
        start = self.clock.now()
        status, text = self.run_share("--put-back", "--cancelled", "--do-not-wait")
        self.assertEqual(status, 0, text)
        self.assertLess(self.clock.now() - start, 20)

    def test_an_address_still_giving_the_new_version_is_not_called_put_back(self):
        self.share_before("protected")
        self.stop_a_share("removePassword", "afterTheUpload")
        project = list(self.cloudflare.projects.values())[0]
        new = project["deployments"][-1]
        share_plan.fetch_address = lambda url, credential=None: self.cloudflare.answer(
            new, url, f"https://{project['subdomain']}/", credential)
        status, text = self.run_share("--put-back", "--cancelled")
        self.assertEqual(status, 1, text)
        self.assertIn("notPutBack mayOpen:anyone", text)
        self.assertEqual(self.phase(), "sending")

    def cut_off(self):
        def no_network(*arguments, **keywords):
            raise urllib.error.URLError("no network")
        share_plan.cloudflare_api = no_network
        share_plan.fetch_address = lambda url, credential=None: (None, {})

    def test_with_no_network_it_says_what_may_be_open_and_the_next_try_puts_it_back(self):
        words = share_plan.share_words()["words"]
        for before, choice, may_open, sentence in (
                ("protected", "removePassword", "anyone", "notPutBackOpen"),
                ("open", "shareProtected", "password", "notPutBackPassword"),
                ("none", "shareOpen", "anyone", "notPutBackOpen")):
            with self.subTest(before=before, choice=choice):
                self.setUp()
                self.share_before(before)
                was = self.everything()
                self.stop_a_share(choice, "afterTheUpload")
                self.cut_off()
                status, text = self.run_share("--put-back", "--cancelled")
                self.assertEqual(status, 1, text)
                self.assertIn(f"PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 notPutBack mayOpen:{may_open}", text)
                self.assertIn(words[sentence], text)
                self.assertIn(words["notPutBackAdvice"], text)
                self.assertNotIn("cause:", text)
                self.assertNotIn(" putBack", text)
                self.assertEqual(bar_for(self.marker(), self.phase()), "notPutBack")
                self.assertFalse(self.marker()["protected"])
                self.let_go()
                status, text = self.run_share("--put-back", "--cancelled")
                self.assertEqual(status, 0, text)
                self.assertEqual(self.everything(), was)

    def test_the_network_going_part_way_through_is_never_put_back(self):
        """The network goes at the n-th call of the putting back, every n."""
        n = 0
        while True:
            n += 1
            self.setUp()
            self.share_before("protected")
            was = self.everything()
            self.stop_a_share("removePassword", "afterTheUpload")
            calls = {"made": 0}

            def failing_from_n(method, path, token, payload=None, timeout=None):
                calls["made"] += 1
                if calls["made"] >= n:
                    raise urllib.error.URLError("no network")
                return self.cloudflare.api(method, path, token, payload)

            share_plan.cloudflare_api = failing_from_n
            status, text = self.run_share("--put-back")
            if calls["made"] < n:
                self.assertEqual(status, 0, text)
                break
            self.assertEqual(status, 1, text)
            self.assertIn("notPutBack", text)
            self.let_go()
            self.assertEqual(self.run_share("--put-back")[0], 0)
            self.assertEqual(self.everything(), was)
        self.assertGreater(n, 5)

    def test_a_putting_back_killed_part_way_is_finished_by_the_next(self):
        n = 0
        while True:
            n += 1
            self.setUp()
            self.share_before("protected")
            was = self.everything()
            self.stop_a_share("removePassword", "afterTheUpload")
            calls = {"made": 0}

            def killed_at_n(method, path, token, payload=None, timeout=None):
                calls["made"] += 1
                if calls["made"] == n:
                    raise Interrupted()
                return self.cloudflare.api(method, path, token, payload)

            share_plan.cloudflare_api = killed_at_n
            try:
                self.run_share("--put-back")
                break
            except Interrupted:
                self.assertEqual(self.phase(), "sending")
            self.let_go()
            self.assertEqual(self.run_share("--put-back")[0], 0)
            self.assertEqual(self.everything(), was)

    def test_another_computers_copy_is_never_taken_back(self):
        self.share_before("protected")
        self.stop_a_share("removePassword", "afterTheUpload")
        project = list(self.cloudflare.projects.values())[0]
        project["deployments"].append(dict(project["deployments"][0], id="elsewhere", message="Plantoir share other"))
        project["canonical"] = "elsewhere"
        status, text = self.run_share("--put-back")
        self.assertEqual(status, 1, text)
        self.assertEqual(project["canonical"], "elsewhere")
        self.assertIn("notPutBack", text)

    def test_a_project_holding_another_copy_is_never_deleted(self):
        self.stop_a_share("shareOpen", "afterTheUpload")
        project = list(self.cloudflare.projects.values())[0]
        project["deployments"].append(dict(project["deployments"][0], id="elsewhere", message=""))
        self.assertEqual(self.run_share("--put-back")[0], 1)
        self.assertEqual(len(self.cloudflare.projects), 1)

    def test_the_line_after_a_power_cut_and_none_after_a_cancel(self):
        for flags, stays in (([], True), (["--cancelled"], False)):
            with self.subTest(flags=flags):
                self.setUp()
                self.share_before("open")
                self.stop_a_share("shareOpen", "duringTheUpload")
                self.run_share("--put-back", *flags)
                self.assertEqual(self.phase(), "putBack")
                kept = json.loads(self.before_file().read_text(encoding="utf-8"))
                self.assertEqual(kept.get("cancelled") is True, not stays)
                # The next opening looks once more.
                self.assertEqual(self.run_share("--put-back")[0], 0)
                self.assertEqual(self.before_file().exists(), stays)
                self.assertEqual(self.run_share()[0], 0)
                self.assertFalse(self.before_file().exists(), "the line goes at the next share")

    def test_a_much_later_copy_is_taken_back_at_the_next_opening(self):
        self.share_before("protected")
        was = self.everything()
        self.stop_a_share("removePassword", "theCopyComesLate")
        self.late_copy = (self.clock.now() + 500, self.late_copy[1])
        self.assertEqual(self.run_share("--put-back", "--cancelled")[0], 0)
        self.assertEqual(self.everything(), was)
        self.clock.sleep(600)
        status, text = self.run_share("--put-back")
        self.assertEqual(status, 0, text)
        self.assertIn("newVersionWasLive", text)
        self.assertEqual(self.everything(), was)

    def test_the_next_share_puts_the_stopped_one_back_first(self):
        self.share_before("protected")
        self.stop_a_share("removePassword", "afterTheUpload")
        self.cut_off()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertIn("notPutBack", text)
        self.assertEqual(len(self.cloudflare.staged), 2, "nothing was sent")
        self.let_go()
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertLess(text.index("puttingBack"), text.index(" sending"))
        self.assertTrue(self.marker()["protected"])
        self.assertFalse(self.before_file().exists())

    def test_a_share_to_be_finished_is_handed_back_by_one_that_is_put_back(self):
        for point in ("atTheLists", "beforeTheUpload"):
            with self.subTest(point=point):
                self.setUp()
                self.share_before("open")
                real = self.cloudflare.api

                def stop_at_the_delete(method, path, token, payload=None, timeout=None):
                    if method == "DELETE":
                        raise Interrupted()
                    return real(method, path, token, payload)

                share_plan.cloudflare_api = stop_at_the_delete
                with self.assertRaises(Interrupted):
                    self.run_share()
                self.let_go()
                self.assertEqual(self.phase(), "closing")
                was = self.everything()
                self.stop_a_share("shareOpen", point)
                self.assertEqual(self.run_share("--put-back", "--cancelled")[0], 0)
                self.assertEqual(self.everything(), was)
                self.assertEqual(self.phase(), "closing")
                status, text = self.run_share("--put-back")
                self.assertEqual(status, 0, text)
                self.assertIn("PLANTOIR_PLAN_SHARED:", text)
                self.assertEqual(self.marker()["oldCopies"], 0)
                self.assertFalse(self.before_file().exists())

    def test_stop_sharing_after_a_stopped_share_leaves_nothing_to_put_back(self):
        self.share_before("open")
        self.stop_a_share("shareOpen", "afterTheUpload")
        self.assertEqual(self.run_share("--stop")[0], 0)
        self.assertFalse(self.before_file().exists())
        self.assertIsNone(self.marker())

    def test_a_share_that_fails_to_send_is_put_back_by_itself(self):
        for before in ("none", "protected"):
            with self.subTest(before=before):
                self.setUp()
                self.share_before(before)
                was = self.everything()

                def broken(*arguments, **keywords):
                    raise RuntimeError("Cloudflare's deploy tool exited with code 1")
                share_plan.deploy_to_cloudflare = broken
                status, text = self.run_share("--remove-password")
                self.assertEqual(status, 1)
                self.assertIn("cloudflareSaidNo", text)
                self.assertEqual(self.everything(), was)

    def test_the_steps_the_sheet_goes_by(self):
        self.share_before("open")
        _, text = self.run_share()
        steps = []
        for line in text.splitlines():
            if line.startswith("PLANTOIR_PLAN_STEP: SNC2D "):
                steps.append(line.split()[-1])
        self.assertEqual(steps, ["sending", "tooLateToCancel", "closingOlderCopy"])
        self.setUp()
        _, text = self.run_share()
        self.assertNotIn("closingOlderCopy", text)
        for step in ("sending", "tooLateToCancel", "closingOlderCopy", "puttingBack", "newVersionWasLive"):
            self.assertIn(step, share_plan.share_words()["stopPutsBack"]["steps"])

    def test_the_seconds_are_the_contracts(self):
        seconds = share_plan.share_words()["stopPutsBack"]["seconds"]
        self.assertEqual(seconds, {"quiet": share_plan.PUT_BACK_QUIET_SECONDS,
                                   "address": share_plan.PUT_BACK_ADDRESS_SECONDS,
                                   "addressGiveUp": share_plan.PUT_BACK_ADDRESS_GIVE_UP_SECONDS,
                                   "patience": share_plan.PUT_BACK_PATIENCE_SECONDS})

    def test_only_this_courses_share_is_ended(self):
        processes = self.tmp / "proc"
        table = {
            "10": (1, ["sh", "-lc", "python3 /opt/scripts/share_plan.py --course \"$PLAN_COURSE\"", "share_plan"], "/"),
            "11": (10, ["python3", "/opt/scripts/share_plan.py", "--host-os", "mac", "--course", "SNC2D"], "/"),
            "12": (11, ["node", "wrangler"], "/"),
            "13": (12, ["workerd"], "/"),
            "14": (1, ["node", "wrangler"], "/tmp/plantoir-plans-abc"),
            "20": (1, ["python3", "/opt/scripts/share_plan.py", "--course", "ICS3U"], "/"),
            "21": (20, ["node", "wrangler"], "/tmp/plantoir-plans-other"),
            "30": (1, ["python3", "/opt/scripts/share_plan.py", "--course", "SNC2D", "--put-back"], "/"),
            "31": (1, ["python3", "/opt/scripts/share_plan.py", "--course", "SNC2D", "--stop"], "/"),
        }
        for number, (parent, words, folder) in table.items():
            place = processes / number
            place.mkdir(parents=True)
            (place / "cmdline").write_bytes("\0".join(words).encode() + b"\0")
            (place / "stat").write_text(f"{number} (a (b) c) S {parent} 1 1", encoding="utf-8")
            os.symlink(folder, place / "cwd")
        original = share_plan.PROCESSES
        self.addCleanup(setattr, share_plan, "PROCESSES", original)
        share_plan.PROCESSES = processes
        self.assertEqual(share_plan.what_is_left_of_the_share("SNC2D", "/tmp/plantoir-plans-abc"),
                         {11: None, 12: None, 13: None, 14: None})

    def never_proved(self):
        """The address goes on giving any other answer than this share's."""
        real = self.cloudflare.fetch

        def not_this_share(url, credential=None):
            status, headers = real(url, credential)
            canonical = {}
            for name, project in self.cloudflare.projects.items():
                if url.startswith(f"https://{project['subdomain']}/"):
                    canonical = share_plan.read_before(self.course_dir, 2026) or {}
            if headers.get("x-plantoir-share") and headers["x-plantoir-share"] == canonical.get("share"):
                return 500, {}
            return status, headers

        share_plan.fetch_address = not_this_share

    def test_a_share_never_proved_is_put_back_as_it_was(self):
        # Ruling 204: not "the older copy removed, and Share Again".
        for before in ("none", "open", "protected"):
            for choice in self.CHOICES:
                with self.subTest(before=before, choice=choice):
                    self.setUp()
                    self.share_before(before)
                    was = self.everything()
                    if choice != "removePassword":
                        self.give_credential()
                    self.never_proved()
                    status, text = self.run_share(*self.CHOICES[choice])
                    self.let_go()
                    self.assertEqual(status, 1, text)
                    self.assertEqual(self.everything(), was, text)
                    self.assertIn("PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 putBack", text)
                    self.assertNotIn("tooLateToCancel", text, "Cancel is never greyed for a share not proved")
                    words = share_plan.share_words()["words"]
                    # Ruling 274.4: why, then what to do, a line each.
                    self.assertIn("❌ Plantoir could not check that the address works, so it put the unit plans "
                                  "back as they were.\n   Cloudflare may be slow right now. Try again.\n   If it "
                                  "happens again, choose Report a Problem… from the Help menu.\n", text)
                    self.assertNotIn(words["putBackAfterStopping"], text)
                    self.assertNotIn("Share Again", text)
                    self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D not", text, "the trail keeps why")
                    kept = share_plan.read_before(self.course_dir, 2026)
                    self.assertEqual(kept["phase"], "putBack")
                    self.assertNotIn("cancelled", kept, "the Planning tab says it until the next share")

    def test_a_share_never_proved_that_cannot_be_put_back_says_so(self):
        self.share_before("open")
        self.never_proved()
        cloudflare = self.cloudflare

        def no_roll_back(method, path, token, payload=None, timeout=None):
            if path.endswith("/rollback"):
                raise RuntimeError("no answer")
            return cloudflare.api(method, path, token, payload)

        share_plan.cloudflare_api = no_roll_back
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        words = share_plan.share_words()["words"]
        self.assertIn(words["notPutBackTitle"], text)
        self.assertNotIn(words["putBackAfterStopping"], text)
        self.assertNotIn(words["addressNotChecked"].split("\n\n")[0], text)
        self.assertEqual(share_plan.read_before(self.course_dir, 2026)["phase"], "sending")
        self.let_go()
        self.assertEqual(self.run_share("--put-back")[0], 0, "the next try does it")

    def test_a_share_that_cannot_be_ended_is_never_called_put_back(self):
        self.share_before("protected")
        self.stop_a_share("removePassword", "duringTheUpload")
        original = share_plan.what_is_left_of_the_share
        self.addCleanup(setattr, share_plan, "what_is_left_of_the_share", original)
        share_plan.what_is_left_of_the_share = lambda course, staging, other_work_too=False: {2 ** 30: None}
        status, text = self.run_share("--put-back")
        self.assertEqual(status, 1)
        self.assertIn("notPutBack", text)

    def test_a_list_windows_does_not_give_is_never_called_put_back(self):
        """Not knowing what still runs is not "nothing runs": the website, the
        marker and the record are left for a later try."""
        self.share_before("protected")
        self.stop_a_share("removePassword", "duringTheUpload")
        original = share_plan.PROCESSES
        self.addCleanup(setattr, share_plan, "PROCESSES", original)
        share_plan.PROCESSES = self.tmp / "no proc"
        reader = share_plan.stop_preview.read_windows_processes

        def unreadable():
            raise share_plan.stop_preview.ProcessListUnreadable()

        share_plan.stop_preview.read_windows_processes = unreadable
        record = self.before_file().read_bytes()
        status, text = self.run_share("--put-back")
        self.assertEqual(status, 1, text)
        self.assertIn(share_plan.share_words()["words"]["notPutBackTitle"], text)
        self.assertIn("PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 notPutBack mayOpen:anyone cause:stillInUse", text)
        self.assertNotIn(share_plan.share_words()["words"]["notPutBackAdvice"], text)
        self.assertEqual(self.before_file().read_bytes(), record)
        share_plan.stop_preview.read_windows_processes = reader
        self.assertEqual(self.run_share("--put-back")[0], 0, "the next try does it")

    def test_a_program_that_will_not_end_is_not_blamed_on_cloudflare(self):
        """Ruling 209.24I: nothing was asked of Cloudflare, and the app is told
        what is in the way."""
        self.share_before("open")
        self.stop_a_share("shareProtected", "duringTheUpload")
        original = share_plan.what_is_left_of_the_share
        self.addCleanup(setattr, share_plan, "what_is_left_of_the_share", original)
        ender = share_plan.stop_preview.stop_one
        self.addCleanup(setattr, share_plan.stop_preview, "stop_one", ender)
        share_plan.what_is_left_of_the_share = lambda *arguments: {4242: None}
        share_plan.stop_preview.stop_one = lambda *arguments: None
        record = self.before_file().read_bytes()
        status, text = self.run_share("--put-back", "--cancelled")
        self.assertEqual(status, 1, text)
        self.assertIn("PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 notPutBack mayOpen:password cause:stillInUse", text)
        self.assertNotIn(share_plan.share_words()["words"]["notPutBackAdvice"], text)
        self.assertEqual(self.before_file().read_bytes(), record)
        share_plan.what_is_left_of_the_share = original
        self.assertEqual(self.run_share("--put-back", "--cancelled")[0], 0, "the next try does it")

    def test_the_file_beside_the_marker_holds_no_secret(self):
        self.share_before("open")
        self.stop_a_share("shareProtected", "afterTheUpload")
        text = self.before_file().read_text(encoding="utf-8")
        for secret in (PASSWORD, USERNAME, TOKEN, ACCOUNT, unit_plan_site.credential_b64(USERNAME, PASSWORD)):
            self.assertNotIn(secret, text)
        # That it holds no secret is what protects it on Windows, which has no
        # such modes: there it is as readable as the course pages beside it.
        if os.name != "nt":
            self.assertEqual(self.before_file().stat().st_mode & 0o777, 0o600)


class EndingWhatIsLeftOnWindowsTests(unittest.TestCase):
    """Windows has no /proc and no SIGKILL. The rule runs on both platforms
    against an invented list, real processes are ended on both, and Windows'
    own list is read on Windows."""

    COURSE = "ZZZ9Z"
    PYTHON = r'"C:\Program Files\Plantoir\python.exe" -u '
    PROGRAM = r"C:\Users\T Smith\Courses 2026\.toolchain\scripts\share_plan.py"
    SCRIPT = PYTHON + f'"{PROGRAM}" --host-os windows'

    def setUp(self):
        original_program = share_plan.THIS_PROGRAM
        self.addCleanup(setattr, share_plan, "THIS_PROGRAM", original_program)
        self.program_as_loaded = original_program
        share_plan.THIS_PROGRAM = self.PROGRAM
        original = share_plan.PROCESSES
        self.addCleanup(setattr, share_plan, "PROCESSES", original)
        share_plan.PROCESSES = Path("/definitely/not/here")

    def give_list(self, reader):
        original = share_plan.stop_preview.read_windows_processes
        self.addCleanup(setattr, share_plan.stop_preview, "read_windows_processes", original)
        share_plan.stop_preview.read_windows_processes = reader

    def left(self, staging=None, other_work_too=False):
        return list(share_plan.what_is_left_of_the_share(self.COURSE, staging, other_work_too))

    def open_started(self, processes):
        """Stands in for Windows' own handles: {process: when it started}."""
        class Opened:
            def __init__(self, process, started):
                self.process = process
                self.when = started

            def started(self):
                return self.when

            def end(self):
                self.process.kill()
                self.process.wait()
                return True

            def close(self):
                pass

        def open_one(number):
            for process, started in processes.items():
                if process.pid == number:
                    return Opened(process, started)
            return None

        original = share_plan.stop_preview.open_windows_process
        self.addCleanup(setattr, share_plan.stop_preview, "open_windows_process", original)
        share_plan.stop_preview.open_windows_process = open_one

    def process(self, number, parent, command_line, started):
        return {"pid": number, "ppid": parent, "name": "", "commandLine": command_line, "cwd": "", "started": started}

    def start(self, *command):
        process = subprocess.Popen([sys.executable, *command], stdin=subprocess.DEVNULL, stdout=subprocess.PIPE)
        self.addCleanup(process.stdout.close)
        self.addCleanup(process.wait)
        self.addCleanup(process.kill)
        return process

    def test_only_this_courses_share_and_all_it_started(self):
        staging = r"C:\Users\T Smith\AppData\Local\Temp\plantoir-plans-abc"
        listed = [
            self.process(10, 1, "powershell -File deploy.ps1 ZZZ9Z --plans", 100),
            self.process(11, 10, self.SCRIPT + " --course ZZZ9Z --year 2026", 200),
            self.process(12, 11, "cmd /c wrangler.cmd", 300),
            self.process(13, 12, "workerd.exe", 400),
            # Older than the share whose number its gone parent once had.
            self.process(14, 11, "explorer.exe", 50),
            # wrangler, its parent gone, and what it started.
            self.process(15, 9999, f'node wrangler.js pages deploy "{staging}\\public"', 300),
            self.process(16, 15, "esbuild.exe", 400),
            self.process(17, 1, f'node wrangler.js pages deploy "{staging}x\\public"', 300),
            self.process(20, 1, self.SCRIPT + " --course ICS3U", 200),
            self.process(30, 1, self.SCRIPT + " --course ZZZ9Z --put-back", 200),
            self.process(31, 1, self.SCRIPT + " --course ZZZ9Z --stop", 200),
            self.process(32, 31, "node", 300),
            self.process(33, 1, self.SCRIPT + " --course ZZZ9Z --new-password-waiting", 200),
            self.process(os.getpid(), 11, "python", 500),
        ]
        self.give_list(lambda: listed)
        self.assertEqual(self.left(staging), [11, 12, 13, 15, 16])
        self.assertEqual(self.left(), [11, 12, 13])
        # A record that names any other folder as the staged one ends nothing.
        self.assertEqual(self.left(r"C:\Users\T Smith\AppData\Local\Temp"), [11, 12, 13])
        # After a Cancel, a Stop Sharing and a Change Password count too
        # (#1153); a putting back never does.
        self.assertEqual(self.left(other_work_too=True), [11, 12, 13, 31, 32, 33])

    def test_the_same_course_in_another_working_folder_is_left_alone(self):
        """Windows' list is the whole computer's: last year's folder and this
        year's may both hold the course (review H1)."""
        others = [
            r"C:\Users\T Smith\Courses 2027\.toolchain\scripts\share_plan.py",
            r"C:\Users\T Smith\Courses 2026\scripts\share_plan.py",
            r"C:\Users\T Smith\Old\Courses 2026\.toolchain\scripts\share_plan.py",
            "share_plan.py",
        ]
        listed = []
        for index, program in enumerate(others):
            number = 100 + index * 10
            for offset, option in enumerate(("", " --stop", " --new-password-waiting")):
                listed.append(self.process(number + offset, 1,
                                           f'{self.PYTHON}"{program}" --course ZZZ9Z{option}', 200))
            listed.append(self.process(number + 5, number, "node wrangler.js", 300))
        self.give_list(lambda: listed)
        self.assertEqual(self.left(), [])
        self.assertEqual(self.left(other_work_too=True), [])
        # This folder's own, however its letters and slashes are written.
        listed.append(self.process(11, 1, self.PYTHON
                                   + '"c:/users/t smith/courses 2026/.toolchain/scripts/share_plan.py" --course ZZZ9Z',
                                   200))
        self.assertEqual(self.left(other_work_too=True), [11])

    def test_the_running_program_is_what_this_folder_is_known_by(self):
        self.assertEqual(self.program_as_loaded, str(REPOSITORY / "scripts" / "share_plan.py"))

    def test_an_unknown_start_time_makes_nobody_a_child(self):
        self.give_list(lambda: [
            self.process(11, 1, self.SCRIPT + " --course ZZZ9Z", 0),
            self.process(12, 11, "a stranger", 100),
        ])
        self.assertEqual(self.left(), [11])
        self.give_list(lambda: [
            self.process(11, 1, self.SCRIPT + " --course ZZZ9Z", 100),
            self.process(12, 11, "a stranger", 0),
        ])
        self.assertEqual(self.left(), [11])

    def test_a_number_given_out_again_before_the_kill_ends_nobody(self):
        """The list named the share; by the kill its number is another
        program's, or Windows will not say when it began."""
        stranger = self.start("-c", "import time; time.sleep(120)")
        lists = []

        def listed_started(started):
            def reader():
                lists.append(1)
                if len(lists) > 1:
                    return []
                return [self.process(stranger.pid, 1, self.SCRIPT + " --course ZZZ9Z", started)]
            return reader

        a_second = 10_000_000
        for in_the_list, at_the_kill in ((a_second, 3 * a_second), (a_second, 0), (0, 0)):
            lists.clear()
            self.give_list(listed_started(in_the_list))
            self.open_started({stranger: at_the_kill})
            share_plan.end_what_is_left(self.COURSE, None)
            self.assertIsNone(stranger.poll(), (in_the_list, at_the_kill))

    def test_a_course_code_with_a_space_is_one_word(self):
        words = share_plan.words_of_windows_command(self.SCRIPT + ' --course "ICS3U 2"')
        self.assertTrue(share_plan.is_a_share_of(words, "ICS3U 2"))
        self.assertFalse(share_plan.is_a_share_of(words, "ICS3U"))
        self.assertEqual(share_plan.words_of_windows_command('python "never closed'), [])

    def test_the_share_and_what_it_started_are_really_ended(self):
        share = self.start("-c", "import time; time.sleep(120)")
        started_by_it = self.start("-c", "import time; time.sleep(120)")
        unrelated = self.start("-c", "import time; time.sleep(120)")
        # Its parent has gone, and the share was given that parent's number.
        older = self.start("-c", "import time; time.sleep(120)")

        def running():
            listed = []
            if share.poll() is None:
                listed.append(self.process(share.pid, 1, self.SCRIPT + " --course ZZZ9Z", 200))
            if started_by_it.poll() is None:
                listed.append(self.process(started_by_it.pid, share.pid, "node", 300))
            listed.append(self.process(unrelated.pid, 1, "node", 300))
            listed.append(self.process(older.pid, share.pid, "node", 100))
            return listed

        self.give_list(running)
        self.open_started({share: 200, started_by_it: 300, unrelated: 300, older: 100})
        share_plan.end_what_is_left(self.COURSE, None)
        self.assertIsNotNone(share.poll())
        self.assertIsNotNone(started_by_it.poll())
        self.assertIsNone(unrelated.poll())
        self.assertIsNone(older.poll())

    @unittest.skipUnless(os.name == "nt", "native Windows only")
    def test_a_real_tree_is_found_and_ended_on_windows(self):
        folder = Path(tempfile.mkdtemp(prefix="plantoir share test "))
        self.addCleanup(shutil.rmtree, folder, True)
        script = folder / "share_plan.py"
        script.write_text(
            "import subprocess, sys, time\n"
            "child = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(120)'])\n"
            "print(child.pid, flush=True)\n"
            "time.sleep(120)\n", encoding="utf-8")
        # The same course, shared from another working folder.
        other_script = folder / "another folder" / "share_plan.py"
        other_script.parent.mkdir()
        shutil.copyfile(script, other_script)
        other = self.start(str(other_script), "--course", self.COURSE)
        other_child = int(other.stdout.readline())
        self.addCleanup(share_plan.stop_preview.stop_one, other_child)
        share_plan.THIS_PROGRAM = str(script)
        share = self.start(str(script), "--course", self.COURSE)
        child = int(share.stdout.readline())
        left = self.left()
        self.assertIn(share.pid, left)
        self.assertIn(child, left)
        self.assertNotIn(other.pid, left)
        self.assertNotIn(other_child, left)
        share_plan.end_what_is_left(self.COURSE, None)
        self.assertIsNotNone(share.wait(timeout=30))
        still_running = [process["pid"] for process in share_plan.stop_preview.read_windows_snapshot()]
        self.assertGreater(len(still_running), 5)
        self.assertNotIn(child, still_running)
        self.assertIsNone(other.poll())
        self.assertIn(other_child, still_running)


class OtherPlanWorkPutBackTests(PutBackTestCase):
    """stopPutsBack.otherPlanWork (#1153): a cancelled Stop Sharing or Change
    Password leaves every file, and the website, exactly as before."""

    def every_file(self):
        found = {}
        for path in sorted((self.course_dir / ".cloudflare_sites").iterdir()):
            found[path.name] = path.read_bytes()
        return found

    def test_every_moment_of_a_stop_is_as_before_or_stopped(self):
        """A Stop Sharing cancelled at the n-th call to Cloudflare or to the
        address, for every n, before and after an earlier stopped share."""
        for earlier in (None, b'{\n  "phase": "putBack",\n  "share": "abc"\n}'):
            n = 0
            as_before = 0
            finished = 0
            while True:
                n += 1
                self.setUp()
                self.share_before("protected")
                self.assertEqual(self.run_share("--remove-password")[0], 0)
                if earlier is not None:
                    self.before_file().write_bytes(earlier)
                files = self.every_file()
                was = self.everything()
                calls = {"made": 0}
                cloudflare = self.cloudflare

                def counting(real):
                    def called(*arguments, **keywords):
                        calls["made"] += 1
                        if calls["made"] == n:
                            raise Interrupted()
                        return real(*arguments, **keywords)
                    return called

                share_plan.cloudflare_api = counting(cloudflare.api)
                share_plan.fetch_address = counting(cloudflare.fetch)
                try:
                    self.run_share("--stop")
                    ended = True
                except Interrupted:
                    ended = False
                self.let_go()
                if ended:
                    break
                with self.subTest(n=n, earlier=earlier is not None):
                    status, text = self.run_share("--put-back", "--cancelled")
                    self.assertEqual(status, 0, text)
                    if self.cloudflare.projects:
                        as_before += 1
                        self.assertEqual(self.everything(), was, text)
                        self.assertEqual(self.every_file(), files)
                        self.assertNotIn("tooLateToCancel", text)
                    else:
                        finished += 1
                        self.assertEqual(self.every_file(), {})
                        self.assertIn("PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel", text)
                        self.assertIn("PLANTOIR_PLAN_STOPPED:", text)
            self.assertEqual(as_before, 2, "Cloudflare is asked two things before anything is deleted")
            self.assertGreater(finished, 1)

    def test_a_stop_says_when_it_is_too_late_and_not_before(self):
        self.share_before("open")
        seen = []
        real = self.cloudflare.api

        def api(method, path, token, payload=None, timeout=None):
            seen.append((method, self.phase(), self.marker()["state"]))
            return real(method, path, token, payload)
        share_plan.cloudflare_api = api
        status, text = self.run_share("--stop")
        self.assertEqual(status, 0, text)
        self.assertEqual(seen, [("GET", None, "shared"), ("GET", None, "shared"), ("DELETE", "stopping", "stopping")])
        self.assertIn("PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel", text)
        self.assertFalse(self.before_file().exists())

    def test_a_stop_cloudflare_refuses_leaves_the_earlier_record(self):
        self.share_before("open")
        earlier = b'{"phase": "putBack", "share": "abc"}'
        self.before_file().write_bytes(earlier)
        self.cloudflare.delete_project_fails = True
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.before_file().read_bytes(), earlier)
        self.assertEqual(self.marker()["state"], "shared")
        self.assertEqual(len(self.every_file()), 2)

    def test_a_stop_finished_after_a_refusal_names_the_marker_from_before_it(self):
        """The putting back finishes a stop, and Cloudflare refuses: the
        marker is the one from before the stop, not `stopping`."""
        self.share_before("open")

        def refuse_and_stop(method, path, token, payload=None, timeout=None):
            if method == "DELETE":
                raise Interrupted()
            return self.cloudflare.api(method, path, token, payload)
        share_plan.cloudflare_api = refuse_and_stop
        with self.assertRaises(Interrupted):
            self.run_share("--stop")
        self.let_go()
        self.assertEqual(self.marker()["state"], "stopping")
        self.cloudflare.delete_project_fails = True
        status, text = self.run_share("--put-back", "--cancelled")
        self.assertEqual(status, 1, text)
        self.assertEqual(self.marker()["state"], "shared")
        self.assertIsNone(self.phase())

    def test_a_stop_after_one_that_a_power_cut_ended_can_still_be_cancelled(self):
        self.share_before("open")
        self.before_file().write_text(json.dumps({"phase": "stopping", "marker": "{}"}, indent=2), encoding="utf-8")

        def cut(*arguments, **keywords):
            raise Interrupted()
        share_plan.cloudflare_api = cut
        with self.assertRaises(Interrupted):
            self.run_share("--stop")
        self.let_go()
        was = self.everything()
        status, text = self.run_share("--put-back", "--cancelled")
        self.assertEqual((status, self.everything()), (0, was), text)
        self.assertIn("nothingToPutBack", text)

    def test_a_password_noted_and_then_cancelled_leaves_every_file_as_it_was(self):
        """The launcher saves the password only after the note, so until then
        the note is taken back: by --put-back after a Cancel, and by the
        launcher when the Keychain refuses."""
        for earlier in (None, b'{"phase": "sending", "share": "abc"}'):
            for back in (["--put-back", "--cancelled"], ["--new-password-not-saved"]):
                with self.subTest(earlier=earlier, back=back):
                    self.setUp()
                    self.share_before("protected")
                    if earlier is not None:
                        self.before_file().write_bytes(earlier)
                    files = self.every_file()
                    status, text = self.run_share("--new-password-waiting")
                    self.assertEqual(status, 0, text)
                    self.assertTrue(self.marker()["newPasswordWaiting"])
                    self.assertEqual(self.phase(), "asking")
                    status, text = self.run_share(*back)
                    self.assertEqual(status, 0, text)
                    self.assertEqual(self.every_file(), files)

    def test_a_cancel_ends_what_is_left_of_a_stop_and_a_later_try_does_not(self):
        words = ["python3", "/opt/scripts/share_plan.py", "--host-os", "mac", "--course", "SNC2D"]
        for other in ("--stop", "--new-password-waiting"):
            self.assertTrue(share_plan.is_a_share_of(words + [other], "SNC2D", other_work_too=True))
            self.assertFalse(share_plan.is_a_share_of(words + [other], "ICS3U", other_work_too=True))
            self.assertFalse(share_plan.is_a_share_of(words + [other], "SNC2D"))
        self.assertFalse(share_plan.is_a_share_of(words + ["--put-back"], "SNC2D", other_work_too=True))


class ThisSharesOwnDeploymentTests(ShareTestCase):

    def test_the_proof_does_not_pass_on_the_previous_deployment(self):
        self.run_share("--include-answer-keys")
        name = self.marker()["name"]
        project = self.cloudflare.projects[name]
        previous = project["deployments"][-1]
        cloudflare = self.cloudflare

        def still_the_old_one(url, credential=None):
            # The main address goes on answering the previous deployment,
            # which answers exactly as the new one would, but for its own share.
            return cloudflare.answer(previous, url, f"https://{project['subdomain']}/", credential)

        share_plan.fetch_address = still_the_old_one
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertIn("notAnsweringYet", text)
        self.assertNotIn("PLANTOIR_PLAN_SHARED", text)
        self.assertEqual(self.marker()["state"], "shared", "it is as it was before (ruling 204)")


def document_lines(text: str) -> list:
    """The tables' rows, as the app reads them: one JSON object a line."""
    marks = share_plan.share_words()["openShareLists"]["markers"]
    rows = []
    for line in text.splitlines():
        if line.startswith(marks["document"] + " "):
            rows.append(json.loads(line[len(marks["document"]) + 1:]))
    return rows


class OpenShareListTests(ShareTestCase):
    """unitPlanning.share.openShareLists, since #833 before EVERY share."""

    def test_an_open_share_shows_both_lists_and_goes_only_on_a_yes(self):
        words = share_plan.share_words()["openShareLists"]
        self.answer_the_lists = "n"
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D notConfirmed", text)
        self.assertEqual(self.cloudflare.calls, [])
        self.assertEqual(self.cloudflare.staged, [])
        self.assertIn(words["byName"], text)
        shared = text.split(words["sharedHeading"])[1].split(words["leftOutHeading"])[0]
        left_out = text.split(words["leftOutHeading"])[1]
        self.assertIn("unit/pdfs/Quiz 1.pdf", shared)
        self.assertNotIn("Solutions", shared)
        self.assertIn("unit/pdfs/Quiz 1 - Solutions.pdf", left_out)
        self.assertEqual(self.questions, [words["question"]])
        marks = words["markers"]
        rows = document_lines(text)
        places = {}
        for row in rows:
            self.assertEqual(sorted(row), sorted(marks["documentKeys"]))
            places[row["place"]] = row
        self.assertEqual(sorted(places), ["unit/pdfs/Quiz 1 - Solutions.pdf", "unit/pdfs/Quiz 1.pdf"],
                         "documents only: no page, stylesheet or font is listed")
        self.assertEqual(places["unit/pdfs/Quiz 1.pdf"]["start"], "shared")
        self.assertEqual(places["unit/pdfs/Quiz 1 - Solutions.pdf"]["start"], "notShared")
        self.assertEqual(places["unit/pdfs/Quiz 1 - Solutions.pdf"]["answerKey"], "hint")
        self.assertRegex(text, re.escape(marks["begin"]) + r" 2026 protected:no tick:no ownFiles:\d+\n")
        self.assertNotIn("PLANTOIR_PLAN_LISTS_SHARED:", text)
        self.assertNotIn("PLANTOIR_PLAN_LISTS_LEFT_OUT:", text)
        self.assertLess(text.index(marks["begin"]), text.index(marks["end"]))
        self.answer_the_lists = "yes"
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertIn("PLANTOIR_PLAN_SHARED", text)

    def test_an_empty_answer_shares_nothing(self):
        self.answer_the_lists = ""
        status, text = self.run_share()
        self.assertEqual(status, 0)
        self.assertEqual(self.cloudflare.staged, [])

    def test_a_protected_share_is_asked_too(self):
        """Russell, 2026-11-13, ruling 5: the sheet before every share."""
        words = share_plan.share_words()["openShareLists"]
        self.answer_the_lists = "n"
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertEqual(self.questions, [words["questionProtected"]])
        self.assertIn(words["sharedHeadingProtected"], text)
        self.assertEqual(self.cloudflare.staged, [])
        starts = {}
        for row in document_lines(text):
            starts[row["place"]] = row["start"]
        self.assertEqual(starts["unit/pdfs/Quiz 1 - Solutions.pdf"], "shared",
                         "in a protected share answer keys start in Shared")
        self.assertFalse(self.cred_file.exists())

    def test_no_sentence_says_the_share_holds_no_answers(self):
        for key, value in share_plan.share_words()["openShareLists"].items():
            if key == "rule" or not isinstance(value, str):
                continue
            self.assertNotIn("no answer", value.lower())


class SettledListTests(ShareTestCase):
    """unitPlanning.share.rememberedChoices: the app writes the places the
    teacher settled into the year's marker before it answers yes, and the
    share sends exactly those (#833)."""

    def answer_as_the_app(self, choices, also=None):
        def answering(question=""):
            self.questions.append(question)
            path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
            marker = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}
            marker["documents"] = choices
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(json.dumps(marker, indent=2), encoding="utf-8")
            if also is not None:
                also()
            return "y"
        import builtins
        original = builtins.input
        builtins.input = answering
        self.addCleanup(setattr, builtins, "input", original)
        self.answer_the_lists = "y"

    def test_a_document_held_back_in_the_tables_is_not_sent_and_is_remembered(self):
        self.answer_as_the_app({"unit/pdfs/Quiz 1.pdf": "notShared"})
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        files = self.cloudflare.staged[-1]["files"]
        self.assertNotIn("unit/pdfs/Quiz 1.pdf", files)
        self.assertNotIn("unit/pdfs/Quiz 1 - Solutions.pdf", files)
        self.assertIn("unit/index.html", files)
        marker = self.marker()
        self.assertEqual(marker["documents"], {"unit/pdfs/Quiz 1.pdf": "notShared"})
        self.assertEqual(marker["documentsShared"], 0)
        self.assertEqual(marker["documentsHeldBack"], 2)
        self.assertIn("documents:0 heldBack:2", text)
        # The next share, from the command line, starts it where it was put.
        self.answer_the_lists = None
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        starts = {}
        for row in document_lines(text):
            starts[row["place"]] = row["start"]
        self.assertEqual(starts["unit/pdfs/Quiz 1.pdf"], "notShared")
        self.assertNotIn("unit/pdfs/Quiz 1.pdf", self.cloudflare.staged[-1]["files"])

    def test_a_key_dragged_into_shared_goes_and_the_marker_says_so(self):
        self.answer_as_the_app({"unit/pdfs/Quiz 1 - Solutions.pdf": "shared"})
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertIn("unit/pdfs/Quiz 1 - Solutions.pdf", self.cloudflare.staged[-1]["files"])
        self.assertEqual(self.marker()["answerKeys"], "in")
        self.assertEqual(self.marker()["answerKeysLeftOut"], 0)

    def test_a_list_naming_a_file_it_would_never_share_is_refused(self):
        planning = self.course_dir / ".internal" / "planning"
        (planning / "unit" / "Lesson 3.docx").write_bytes(b"PK invented")
        for choices in ({"unit/Lesson 3.docx": "shared"}, {"unit/.htpasswd": "shared"},
                        {"../secret.pdf": "shared"}, {"unit/pdfs/Quiz 1.pdf": "yes"}):
            with self.subTest(choices=choices):
                self.cloudflare.staged = []
                path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
                if path.exists():
                    path.unlink()
                self.answer_as_the_app(choices)
                status, text = self.run_share()
                self.assertEqual(status, 1, text)
                self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D listNotShareable", text)
                self.assertEqual(self.cloudflare.staged, [])

    def test_a_file_that_cannot_be_shared_is_listed_and_cannot_move(self):
        planning = self.course_dir / ".internal" / "planning"
        (planning / "unit" / "Lesson 3.docx").write_bytes(b"PK invented")
        self.answer_the_lists = "n"
        status, text = self.run_share()
        rows = {}
        for row in document_lines(text):
            rows[row["place"]] = row
        self.assertFalse(rows["unit/Lesson 3.docx"]["movable"])
        self.assertEqual(rows["unit/Lesson 3.docx"]["start"], "notShared")
        self.assertIn(share_plan.share_words()["wordsForTheTables"]["noteCannotShare"], text)

    def test_a_document_that_appears_after_the_lists_is_held_back(self):
        planning = self.course_dir / ".internal" / "planning"

        def drop_one_in():
            (planning / "unit" / "pdfs" / "Late Handout.pdf").write_bytes(b"%PDF-1.4 late")
        self.answer_as_the_app({}, also=drop_one_in)
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertNotIn("unit/pdfs/Late Handout.pdf", self.cloudflare.staged[-1]["files"])

    def test_a_renamed_file_is_forgotten(self):
        planning = self.course_dir / ".internal" / "planning"
        self.answer_as_the_app({"unit/pdfs/Quiz 1.pdf": "notShared"})
        self.run_share()
        (planning / "unit" / "pdfs" / "Quiz 1.pdf").rename(planning / "unit" / "pdfs" / "Quiz One.pdf")
        self.answer_the_lists = None
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertIn("unit/pdfs/Quiz One.pdf", self.cloudflare.staged[-1]["files"])
        self.assertEqual(self.marker()["documents"], {})

    def test_a_marker_from_before_has_no_choices(self):
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        path.parent.mkdir(parents=True)
        path.write_text(json.dumps({"name": "snc2d-plans-2026-27-gordon-abcdefgh",
                                    "subdomain": "x.pages.dev", "year": 2026}), encoding="utf-8")
        self.assertEqual(unit_plan_site.remembered_choices(json.loads(path.read_text())), {})

    def test_the_answer_keys_folder_is_a_key_whatever_its_name(self):
        planning = self.course_dir / ".internal" / "planning"
        keys = planning / "unit" / "Answer Keys"
        keys.mkdir()
        (keys / "Quiz 2.pdf").write_bytes(b"%PDF-1.4 invented")
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertNotIn("unit/Answer Keys/Quiz 2.pdf", self.cloudflare.staged[-1]["files"])
        self.assertEqual(self.marker()["answerKeysLeftOut"], 2)


class UnattendedKeysTests(ShareTestCase):
    """unitPlanning.share.unattendedKeys (#833 review M2, the director's
    ruling): with nobody at the lists, an open share sends no answer key on
    the strength of a remembered choice or the tick alone."""

    def remember(self, choices):
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps({"documents": choices}), encoding="utf-8")

    def add_folder_key(self):
        keys = self.course_dir / ".internal" / "planning" / "unit" / "Answer Keys"
        keys.mkdir()
        (keys / "Quiz 1.pdf").write_bytes(b"%PDF-1.4 invented key")
        return "unit/Answer Keys/Quiz 1.pdf"

    def test_every_unattended_case(self):
        words = share_plan.share_words()["openShareLists"]
        for case in share_plan.share_words()["unattendedKeys"]["cases"]:
            with self.subTest(case=case["name"]):
                self.tearDown_folder()
                place = "unit/pdfs/Quiz 1 - Solutions.pdf"
                if case.get("answerKey") != "hint":
                    place = self.add_folder_key()
                if case["remembered"]:
                    self.remember({place: case["remembered"]})
                flags = []
                if case["protected"]:
                    self.give_credential()
                    flags.append("--protect")
                if case["tick"]:
                    flags.append("--include-answer-keys")
                if case["flag"]:
                    flags.append("--send-answer-keys-openly")
                self.answer_the_lists = None if case["nonInteractive"] else "y"
                status, text = self.run_share(*flags)
                self.assertEqual(status, 0, text)
                sent = place in self.cloudflare.staged[-1]["files"]
                self.assertEqual(sent, case["sent"], text)
                if not case["sent"]:
                    # The hint's case holds the folder's key back too.
                    sentence = words["keysHeldBackUnattended"].replace("{n}", "2") \
                        if "🔒 2 " in text else words["keysHeldBackUnattendedOne"]
                    self.assertIn("🔒 " + sentence, text)

    def tearDown_folder(self):
        """A fresh plan and marker for the next case."""
        keys = self.course_dir / ".internal" / "planning" / "unit" / "Answer Keys"
        if keys.exists():
            shutil.rmtree(keys)
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        if path.exists():
            path.unlink()


class ReviewLowTests(ShareTestCase):
    """The #833 implementation review's LOW findings."""

    @unittest.skipIf(os.name == "nt", "NTFS refuses a line break in a file name (OSError Errno 22), so no "
                                      "such file can reach a share on Windows; the case runs on the mac")
    def test_a_line_break_in_a_name_cannot_start_a_marker_line(self):
        pdfs = self.course_dir / ".internal" / "planning" / "unit" / "pdfs"
        (pdfs / "Quiz\nPLANTOIR_PLAN_LISTS_BEGIN: 2026 protected:no tick:no ownFiles:0.pdf").write_bytes(b"%PDF")
        self.answer_the_lists = "n"
        status, text = self.run_share()
        begins = 0
        for line in text.splitlines():
            if line.startswith("PLANTOIR_PLAN_LISTS_BEGIN:"):
                begins += 1
        self.assertEqual(begins, 1, text)

    def test_a_remembered_shared_entry_for_a_link_is_refused(self):
        planning = self.course_dir / ".internal" / "planning"
        outside = self.tmp / "outside"
        outside.mkdir()
        (outside / "Secret.pdf").write_bytes(b"%PDF")
        try:
            (planning / "unit" / "linked").symlink_to(outside, target_is_directory=True)
        except OSError as error:
            # WinError 1314: this Windows account may not make symbolic links
            # (Developer Mode off; measured on Windows 11 Pro 26200).
            if getattr(error, "winerror", None) == 1314:
                self.skipTest("this Windows account may not make symbolic links (WinError 1314, "
                              "Developer Mode off); the case runs on the mac")
            raise
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        path.parent.mkdir(parents=True)
        path.write_text(json.dumps({"documents": {"unit/linked/Secret.pdf": "shared"}}), encoding="utf-8")
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertIn("PLANTOIR_PLAN_REFUSED: SNC2D listNotShareable", text)

    def test_a_first_share_that_fails_leaves_no_marker(self):
        path = self.course_dir / ".cloudflare_sites" / "plans-2026.json"
        path.parent.mkdir(parents=True)
        path.write_text(json.dumps({"documents": {"unit/pdfs/Quiz 1.pdf": "notShared"}}), encoding="utf-8")

        def refused(*arguments, **keywords):
            raise RuntimeError("Cloudflare API error 403: no")
        original = share_plan.make_project
        share_plan.make_project = refused
        self.addCleanup(setattr, share_plan, "make_project", original)
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertFalse(path.exists(), "a marker naming no site was left behind")

    def test_a_marker_with_a_site_is_kept_when_a_share_fails(self):
        status, text = self.run_share()
        self.assertEqual(status, 0, text)

        def failing(public, name, token, account, message=""):
            raise RuntimeError("Cloudflare's deploy tool exited with code 1")
        share_plan.deploy_to_cloudflare = failing
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertIsNotNone(self.marker())


class NewPasswordTests(ShareTestCase):
    """unitPlanning.share.changePasswordCases (#833)."""

    def test_saved_while_shared_marks_the_marker_until_a_share_proves_it(self):
        self.give_credential()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertNotIn("newPasswordWaiting", self.marker())
        status, text = self.run_share("--new-password-waiting")
        self.assertEqual(status, 0, text)
        self.assertIn("PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting", text)
        self.assertTrue(self.marker()["newPasswordWaiting"])
        self.assertEqual(len(self.cloudflare.staged), 1, "saving a password sends nothing")
        # A share that fails keeps it.
        def failing(public, name, token, account, message=""):
            raise RuntimeError("Cloudflare's deploy tool exited with code 1")
        original = share_plan.deploy_to_cloudflare
        share_plan.deploy_to_cloudflare = failing
        self.give_credential()
        status, text = self.run_share()
        self.assertEqual(status, 1, text)
        self.assertTrue(self.marker()["newPasswordWaiting"])
        # Declined at the lists keeps it.
        share_plan.deploy_to_cloudflare = original
        self.give_credential()
        self.answer_the_lists = "n"
        self.run_share()
        self.assertTrue(self.marker()["newPasswordWaiting"])
        # A share that succeeds removes it.
        self.answer_the_lists = None
        self.give_credential()
        status, text = self.run_share()
        self.assertEqual(status, 0, text)
        self.assertNotIn("newPasswordWaiting", self.marker())

    def test_saved_while_not_shared_writes_nothing(self):
        status, text = self.run_share("--new-password-waiting")
        self.assertEqual(status, 0, text)
        self.assertIn("PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 notShared", text)
        self.assertIsNone(self.marker())


class CredentialFileTests(ShareTestCase):

    def private_file(self, text):
        folder = Path(tempfile.mkdtemp(prefix="plan_cred.", dir=self.tmp))
        os.chmod(folder, 0o700)
        path = folder / "cred"
        path.write_text(text, encoding="utf-8")
        os.chmod(path, 0o600)
        return path

    def test_each_share_reads_its_own_file_and_deletes_it_and_its_folder(self):
        first = self.private_file(f"{USERNAME}:{PASSWORD}")
        second = self.private_file("someone:Another-password-9")
        self.cred_file = first
        status, text = self.run_share("--protect")
        self.assertEqual(status, 0, text)
        self.assertFalse(first.exists())
        self.assertFalse(first.parent.exists())
        self.assertTrue(second.exists(), "a share read another share's file")
        self.cred_file = second
        def failing(public, name, token, account, message=""):
            raise RuntimeError("Cloudflare's deploy tool exited with code 1")
        share_plan.deploy_to_cloudflare = failing
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertFalse(second.parent.exists())

    def test_the_file_goes_when_the_plan_is_refused_before_anything_is_sent(self):
        path = self.private_file(f"{USERNAME}:{PASSWORD}")
        self.cred_file = path
        (self.course_dir / ".internal" / "planning" / "robots.txt").unlink()
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertFalse(path.parent.exists())

    def test_no_file_named_is_no_password(self):
        self.cred_file = self.tmp / "never-written"
        status, text = self.run_share("--protect")
        self.assertEqual(status, 1)
        self.assertIn("noPassword", text)

    def test_a_sigterm_before_the_credential_is_used_still_removes_it(self):
        """The app's Cancel is a SIGTERM (fix review LOW). A real child
        process, stopped while it waits on the network before the share."""
        path = self.private_file(f"{USERNAME}:{PASSWORD}")
        program = (
            "import sys, time, signal, os\n"
            f"sys.path.insert(0, {str(REPOSITORY / 'scripts')!r})\n"
            "import share_plan\n"
            "def slow(token):\n"
            "    open(sys.argv[2], 'w').write('waiting')\n"
            "    time.sleep(60)\n"
            "share_plan.discover_cloudflare_account = slow\n"
            "os.environ['CLOUDFLARE_API_TOKEN'] = 'x'\n"
            "os.environ.pop('CLOUDFLARE_ACCOUNT_ID', None)\n"
            "share_plan.toolchain_paths.COURSES_DIR = __import__('pathlib').Path(sys.argv[3])\n"
            "sys.exit(share_plan.main(['--course', 'SNC2D', '--year', '2026', '--protect',\n"
            "                          '--non-interactive', '--credential-file', sys.argv[1]]))\n"
        )
        flag = self.tmp / "waiting"
        environment = dict(os.environ)
        environment.pop("CLOUDFLARE_ACCOUNT_ID", None)
        import subprocess
        import time as clock
        child = subprocess.Popen([sys.executable, "-c", program, str(path), str(flag), str(self.courses)],
                                 env=environment)
        for _ in range(200):
            if flag.exists():
                break
            clock.sleep(0.05)
        self.assertTrue(flag.exists(), "the share never reached its network call")
        child.terminate()
        child.wait(timeout=30)
        self.assertFalse(path.exists(), "a SIGTERM left the credential file")
        self.assertFalse(path.parent.exists(), "a SIGTERM left the credential folder")

    def test_a_folder_a_killed_share_left_is_cleared_by_the_next_and_nothing_else(self):
        root = self.tmp / "tmp-root"
        root.mkdir()
        original = share_plan.CREDENTIAL_ROOT
        share_plan.CREDENTIAL_ROOT = root
        self.addCleanup(setattr, share_plan, "CREDENTIAL_ROOT", original)
        stale = root / "plan_cred.Ab12Cd"
        fresh = root / "plan_cred.Ef34Gh"
        other = root / "plan_cred.notours-x"
        for folder in (stale, fresh, other):
            folder.mkdir()
            (folder / "cred").write_text("x:y")
        old = clock_time() - share_plan.STALE_SECONDS - 60
        os.utime(stale, (old, old))
        os.utime(other, (old, old))
        self.run_share()
        self.assertFalse(stale.exists(), "a stale folder was left")
        self.assertTrue(fresh.exists(), "a share still reading its file lost it")
        self.assertTrue(other.exists(), "a folder Plantoir does not make was removed")


def clock_time():
    import time
    return time.time()


class VerifiedStopTests(ShareTestCase):

    ANSWERS = {
        "530": (530, {}), "522": (522, {}), "403": (403, {}), "502": (502, {}), "404": (404, {}),
        "noAnswer": (None, {}), "nameNotFound": (None, {share_plan.GONE_KEY: "nameNotFound"}),
        "nameNotFoundOffline": (None, {share_plan.GONE_KEY: "nameNotFound"}),
        "handshakeRefused": (None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}),
        "handshakeRefusedStillListed": (None, {share_plan.REFUSED_HANDSHAKE_KEY: "yes"}),
    }

    def after_the_delete_cloudflare(self, gives):
        """What Cloudflare's API answers about the project once Stop Sharing
        has asked for its delete: `gives` returns it, or raises."""
        real = self.cloudflare.api
        deletes = []

        def api(method, path, token, payload=None, timeout=None):
            is_the_project = len(path.split("/")) == 6
            if method == "GET" and is_the_project and deletes:
                return gives()
            if method == "DELETE" and is_the_project:
                deletes.append(path)
            return real(method, path, token, payload, timeout)

        share_plan.cloudflare_api = api

    def test_every_stop_case(self):
        def no_network():
            raise urllib.error.URLError("offline")

        for case in share_plan.share_words()["stopCases"]["cases"]:
            with self.subTest(case=case["name"]):
                self.setUp()
                self.run_share()
                name = self.marker()["name"]
                address = self.marker()["address"]
                deployment = self.cloudflare.projects[name]["deployments"][-1]
                if case["delete"] == "alreadyGone":
                    del self.cloudflare.projects[name]
                answers = list(case["answers"])
                copy_answers = list(case.get("copy", ["530"]))
                fetches = []
                if "nameNotFoundOffline" in answers:
                    self.after_the_delete_cloudflare(no_network)
                if "handshakeRefusedStillListed" in copy_answers:
                    self.after_the_delete_cloudflare(lambda: {"name": name})
                cloudflare = self.cloudflare

                def answering(url, credential=None):
                    if url != address:
                        self.assertEqual(url, "https://dep1." + address[len("https://"):])
                        word = copy_answers.pop(0) if len(copy_answers) > 1 else copy_answers[0]
                        return (200, {}) if word == "200" else self.ANSWERS[word]
                    fetches.append(url)
                    word = answers.pop(0) if len(answers) > 1 else answers[0]
                    if case.get("repeats") == "all":
                        answers.append(word)
                    if word == "200":
                        return cloudflare.answer(deployment, url, address, credential)
                    return self.ANSWERS[word]

                share_plan.fetch_address = answering
                status, text = self.run_share("--stop")
                if case["outcome"] == "unconfirmed":
                    self.assertEqual(status, 1, text)
                    self.assertGreaterEqual(self.clock.seconds, 60)
                    self.assertIn(" unconfirmed", text)
                    self.assertEqual(self.marker()["state"], "stopping")
                    words = share_plan.share_words()["words"]
                    for key in ("stopUnconfirmedMessage", "stopNotCheckedMessage"):
                        if "says" in case:
                            self.assertEqual(words[key] in text, key == case["says"], text)
                else:
                    self.assertEqual(status, 0, text)
                    self.assertIn(" " + case["outcome"], text)
                    self.assertIsNone(self.marker())

    def test_a_stop_whose_address_still_answers_is_not_called_stopped(self):
        self.run_share()
        name = self.marker()["name"]
        address = self.marker()["address"]
        project = self.cloudflare.projects[name]
        deployment = project["deployments"][-1]
        cloudflare = self.cloudflare

        def still_up(url, credential=None):
            return cloudflare.answer(deployment, url, address, credential)

        share_plan.fetch_address = still_up
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1, text)
        self.assertIn(" unconfirmed", text)
        for key in ("stopUnconfirmedTitle", "stopUnconfirmedMessage", "stopUnconfirmedAdvice"):
            self.assertIn(share_plan.share_words()["words"][key], text)
        self.assertEqual(self.marker()["state"], "stopping")
        self.assertEqual(bar_for(self.marker()), "stopping")

    def test_a_stop_cloudflare_will_not_list_the_copies_for_deletes_nothing(self):
        self.run_share()
        real = self.cloudflare.api

        def no_list(method, path, token, payload=None, timeout=None):
            if path.endswith("/deployments"):
                raise RuntimeError("Cloudflare API error 500: internal")
            return real(method, path, token, payload, timeout)

        share_plan.cloudflare_api = no_list
        before = self.marker()
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1, text)
        self.assertIn(" failed", text)
        self.assertEqual(self.marker(), before)
        self.assertIn(before["name"], self.cloudflare.projects)

    def test_the_copies_are_on_the_list_before_the_project_goes(self):
        # A Try Again needs them, and the project is gone by then (H1).
        self.run_share()
        copy = "https://dep1." + self.marker()["subdomain"] + "/"
        share_plan.fetch_address = lambda url, credential=None: (200 if url == copy else 530, {})
        self.assertEqual(self.run_share("--stop")[0], 1)
        self.assertEqual(self.marker()["stillOpen"], [copy])
        self.assertEqual(bar_for(self.marker()), "stopping")
        self.assertEqual(self.run_share("--stop")[0], 1, "the second time, from the list alone")
        share_plan.fetch_address = lambda url, credential=None: (404 if url == copy else 530, {})
        self.assertEqual(self.run_share("--stop")[0], 0)
        self.assertIsNone(self.marker())

    def test_a_404_from_the_delete_alone_is_not_proof(self):
        self.run_share()
        address = self.marker()["address"]
        name = self.marker()["name"]
        deployment = self.cloudflare.projects[name]["deployments"][-1]
        del self.cloudflare.projects[name]
        cloudflare = self.cloudflare

        def another_accounts_site(url, credential=None):
            return cloudflare.answer(deployment, url, address, credential)

        share_plan.fetch_address = another_accounts_site
        status, text = self.run_share("--stop")
        self.assertEqual(status, 1, text)
        self.assertIn(" unconfirmed", text)
        self.assertIsNotNone(self.marker())


if __name__ == "__main__":
    unittest.main(verbosity=1)
