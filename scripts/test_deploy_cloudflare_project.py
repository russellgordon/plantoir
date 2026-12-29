#!/usr/bin/env python3
"""
Publishing to Cloudflare Pages must never leave wrangler a question to ask.

deploy.py hands the upload to wrangler, Cloudflare's own CLI, and always runs
it with CI set — its documented "no questions" switch — because a publish can
come from anywhere: a teacher's Deploy button (a pseudo-terminal), a scheduled
deploy from launchd (no terminal at all), the assistant's windowless deploy
(--non-interactive) and verify-deploy.sh. Under CI, a question wrangler would
have asked is an ERROR instead: "This command cannot be run in a
non-interactive context", exit 1.

So everything that would make wrangler ask must be settled before it runs:

  * the flags that answer its questions (project, branch, dirty tree) are
    passed, and CI is set, whatever the caller's environment. --branch is
    load-bearing twice since wrangler 4.108 (#699): it is also an argument
    wrangler's Pages-to-Workers delegation refuses, so an AI agent's deploy
    of a new project stays on Pages (documentation/07);
  * the project must EXIST. A section's saved project whose Cloudflare project
    was deleted in the dashboard made wrangler ask "create it?", and every
    publish of that section failed. Found 2026-09-30, when verify-deploy.sh
    went red on every Cloudflare leg after its test project had been deleted
    by hand; it was 53/0/0 the run before. deploy.py now checks the saved name
    and, on a 404, makes the project again under the same name.

Pure stdlib, no Docker, no network, no credentials. Run with:

    python3 scripts/test_deploy_cloudflare_project.py
"""
import http.client
import io
import json
import subprocess
import tempfile
import unittest
import urllib.error
from contextlib import redirect_stdout
from pathlib import Path
from unittest import mock

import deploy


class FakeCloudflare:
    """Stands in for cloudflare_api: a set of projects that exist, and a log."""

    def __init__(self, existing: set, get_failure: str | None = None,
                 post_failure: str | None = None, upload_refusals: int = 0,
                 upload_refusal: Exception | None = None):
        self.existing = set(existing)
        self.get_failure = get_failure
        self.post_failure = post_failure
        # How many times the upload's own question is answered "Project not
        # found" before Cloudflare knows a project it has just made (#1072).
        self.upload_refusals = upload_refusals
        self.upload_refusal = upload_refusal or RuntimeError("Cloudflare API error 404: Project not found.")
        self.upload_time_limits: list = []
        self.calls: list = []

    def __call__(self, method, path, token, payload=None, timeout=None):
        self.calls.append((method, path, payload))
        if method == "GET" and path.endswith("/upload-token"):
            self.upload_time_limits.append(timeout)
            if self.upload_refusals > 0:
                self.upload_refusals -= 1
                raise self.upload_refusal
            return {"jwt": "not-a-token"}
        if method == "GET":
            if self.get_failure is not None:
                raise RuntimeError(self.get_failure)
            name = path.rsplit("/", 1)[-1]
            if name in self.existing:
                return {"name": name, "id": "old-id", "subdomain": f"{name}.pages.dev"}
            raise RuntimeError("Cloudflare API error 404: Project not found. The specified project name does not match any of your existing projects.")
        if method == "POST":
            if self.post_failure is not None:
                raise RuntimeError(self.post_failure)
            name = payload["name"]
            self.existing.add(name)
            # A recreated project can come back on a different address.
            return {"name": name, "id": "new-id", "subdomain": f"{name}-7x2.pages.dev"}
        raise AssertionError(f"unexpected {method} {path}")

    def upload_questions(self) -> list:
        result = []
        for method, path, _payload in self.calls:
            if method == "GET" and path.endswith("/upload-token"):
                result.append(path)
        return result

    def posted(self) -> list:
        result = []
        for method, _path, payload in self.calls:
            if method == "POST":
                result.append(payload)
        return result


def refusal(status: int, code: int, message: str) -> urllib.error.HTTPError:
    """Cloudflare's own envelope for a refusal."""
    body = json.dumps({"success": False, "errors": [{"code": code, "message": message}], "result": None})
    return urllib.error.HTTPError("https://api", status, "refused", None, io.BytesIO(body.encode("utf-8")))


class TheAccountIsFull(unittest.TestCase):
    """#723: recognised by Cloudflare's code, never by its words."""

    def ask(self, answer):
        with mock.patch.object(deploy.urllib.request, "urlopen", side_effect=answer):
            deploy.cloudflare_api("POST", "/accounts/a/pages/projects", "a-token", {"name": "x"})

    def test_the_code_is_what_tells_it(self):
        with self.assertRaises(deploy.CloudflareAccountFull):
            self.ask(refusal(400, 8000027, "(Cloudflare's own words)"))

    def test_another_refusal_is_not_it(self):
        for code, words in ((8000007, "Project not found"), (10000, "maximum number of projects")):
            with self.assertRaises(RuntimeError) as caught:
                self.ask(refusal(400, code, words))
            self.assertNotIsInstance(caught.exception, deploy.CloudflareAccountFull)

    def test_it_is_told_apart_from_a_name_taken(self):
        with mock.patch.object(deploy, "cloudflare_api", side_effect=[
                RuntimeError("Cloudflare API error 404: Project not found."),
                deploy.CloudflareAccountFull("Cloudflare API error 409: (its own words)")]):
            with self.assertRaises(deploy.CloudflareAccountFull):
                deploy.remake_pages_project_if_gone("t", "a", "x")

    def test_a_deploy_says_the_contracts_lines(self):
        rules = json.loads((Path(__file__).resolve().parents[1] / "contracts" / "app-rules.json")
                           .read_text(encoding="utf-8"))
        expected = None
        for case in rules["failureExplanations"]["cases"]:
            if "no room for another website" in case["output"]:
                expected = case["output"]
        said = io.StringIO()
        with tempfile.TemporaryDirectory() as folder, redirect_stdout(said), \
                mock.patch.dict("os.environ", {"CLOUDFLARE_API_TOKEN": "t", "CLOUDFLARE_ACCOUNT_ID": "a"}), \
                mock.patch.object(deploy, "note_cloudflare_refusals"), \
                mock.patch.object(deploy, "cloudflare_api", side_effect=[
                    RuntimeError("Cloudflare API error 404: Project not found."),
                    deploy.CloudflareAccountFull("Cloudflare API error 400: (Cloudflare's own words)")]):
            public = Path(folder) / "section1" / "public"
            public.mkdir(parents=True)
            with self.assertRaises(SystemExit) as left:
                deploy.publish_to_cloudflare(public, Path(folder), "ICS3U", "1", "gordon")
        self.assertEqual(left.exception.code, 1)
        self.assertEqual(said.getvalue().rstrip("\n"), expected)


class WranglerIsInvokedSoItCannotAsk(unittest.TestCase):

    def run_deploy_to_cloudflare(self, environment: dict) -> tuple:
        seen: dict = {}

        def fake_run(command, env=None, **kwargs):
            seen["command"] = command
            seen["env"] = env
            seen["kwargs"] = kwargs
            return subprocess.CompletedProcess(command, 0)

        with mock.patch.dict("os.environ", environment, clear=True), \
             mock.patch.object(deploy.subprocess, "run", fake_run):
            deploy.deploy_to_cloudflare(Path("/tmp/site/public"), "ada1o-s1", "a-token", "an-account")
        return seen["command"], seen["env"]

    def test_ci_is_set_whatever_the_caller_had(self):
        # A terminal-less caller, a caller with a terminal, and a caller that
        # itself said CI=false: wrangler gets CI=1 every time.
        for environment in ({}, {"TERM": "xterm-256color"}, {"CI": "false"}):
            _command, env = self.run_deploy_to_cloudflare(environment)
            self.assertEqual(env.get("CI"), "1", f"CI not forced for caller environment {environment}")

    def test_every_question_wrangler_could_ask_is_answered_by_a_flag(self):
        command, env = self.run_deploy_to_cloudflare({})
        self.assertEqual(command[1:3], ["pages", "deploy"])
        self.assertIn("--project-name=ada1o-s1", command)
        self.assertIn("--branch=main", command)
        self.assertIn("--commit-dirty=true", command)
        self.assertEqual(env.get("CLOUDFLARE_ACCOUNT_ID"), "an-account",
                         "without the account wrangler asks which one to use")
        self.assertEqual(env.get("CLOUDFLARE_API_TOKEN"), "a-token")


class APublishWhoseSavedProjectWasDeleted(unittest.TestCase):

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.course_dir = Path(self.temporary.name) / "ADA1O"
        self.public_dir = Path(self.temporary.name) / "section1" / "public"
        self.public_dir.mkdir(parents=True)
        (self.public_dir / "index.html").write_text("<html></html>", encoding="utf-8")
        deploy.save_cloudflare_marker(self.course_dir, "1", {
            "name": "ada1o-s1-2026-testing", "id": "old-id",
            "subdomain": "ada1o-s1-2026-testing.pages.dev", "account_id": "an-account",
        })
        self.uploaded_to: list = []

    def tearDown(self):
        self.temporary.cleanup()

    def publish(self, fake: FakeCloudflare, non_interactive: bool = False) -> str:
        def fake_upload(public_dir, project_name, token, account_id):
            self.uploaded_to.append(project_name)

        output = io.StringIO()
        environment = {"CLOUDFLARE_API_TOKEN": "a-token", "CLOUDFLARE_ACCOUNT_ID": "an-account"}
        with mock.patch.dict("os.environ", environment, clear=True), \
             mock.patch.object(deploy, "cloudflare_api", fake), \
             mock.patch.object(deploy, "deploy_to_cloudflare", fake_upload), \
             mock.patch.object(deploy, "ensure_base_url_and_rebuild", lambda *arguments: None), \
             mock.patch.object(deploy, "NON_INTERACTIVE", non_interactive), \
             redirect_stdout(output):
            deploy.publish_to_cloudflare(self.public_dir, self.course_dir, "ADA1O", "1", "Gordon")
        return output.getvalue()

    def saved_marker(self) -> dict:
        return json.loads(deploy._cf_marker_path(self.course_dir, "1").read_text(encoding="utf-8"))

    def test_a_deleted_project_is_made_again_under_the_same_name(self):
        fake = FakeCloudflare(existing=set())
        output = self.publish(fake)
        self.assertEqual(fake.posted(), [{"name": "ada1o-s1-2026-testing", "production_branch": "main"}])
        self.assertEqual(self.uploaded_to, ["ada1o-s1-2026-testing"],
                         "the upload must go to the project that now exists")
        marker = self.saved_marker()
        self.assertEqual(marker["id"], "new-id")
        self.assertEqual(marker["subdomain"], "ada1o-s1-2026-testing-7x2.pages.dev")
        self.assertIn("https://ada1o-s1-2026-testing-7x2.pages.dev", output,
                      "the address given must be the recreated project's, which can differ")
        self.assertIn("The Cloudflare project ada1o-s1-2026-testing was not in this Cloudflare account, "
                      "so it has been made again", output,
                      "a teacher must be told; the project may still exist in another account, "
                      "so the line must not say it is gone from Cloudflare")

    def test_the_remake_leaves_the_marker_the_trail_is_written_from(self):
        # contracts/shared-rules.json -> activityTrail.mustRecord."cloudflare
        # project made again": the app writes the trail line from this marker.
        fake = FakeCloudflare(existing=set())
        output = self.publish(fake)
        self.assertIn("PLANTOIR_CLOUDFLARE_REMADE: ADA1O/1 ada1o-s1-2026-testing "
                      "ada1o-s1-2026-testing-7x2.pages.dev", output.splitlines())

    def test_a_project_that_is_left_alone_leaves_no_marker(self):
        fake = FakeCloudflare(existing={"ada1o-s1-2026-testing"})
        output = self.publish(fake)
        self.assertNotIn("PLANTOIR_CLOUDFLARE_REMADE:", output)

    def test_a_name_already_taken_means_the_project_exists_and_the_upload_goes_ahead(self):
        # A spurious 404 followed by a 409 on the remake: the project is there,
        # so the publish must go on as it would have before this check existed.
        fake = FakeCloudflare(existing=set(),
                              post_failure="Cloudflare API error 409: A project with this name already exists.")
        output = self.publish(fake)
        self.assertEqual(self.uploaded_to, ["ada1o-s1-2026-testing"])
        self.assertEqual(self.saved_marker()["id"], "old-id")
        self.assertNotIn("PLANTOIR_CLOUDFLARE_REMADE:", output)

    def test_any_other_refusal_to_remake_it_is_reported(self):
        fake = FakeCloudflare(existing=set(),
                              post_failure="Cloudflare API error 403: Authentication error")
        with self.assertRaises(RuntimeError):
            self.publish(fake)
        self.assertEqual(self.uploaded_to, [])

    def test_remaking_it_asks_nothing_so_a_windowless_publish_does_it_too(self):
        fake = FakeCloudflare(existing=set())
        self.publish(fake, non_interactive=True)
        self.assertEqual(len(fake.posted()), 1)
        self.assertEqual(self.uploaded_to, ["ada1o-s1-2026-testing"])

    def test_a_project_that_exists_is_left_alone(self):
        fake = FakeCloudflare(existing={"ada1o-s1-2026-testing"})
        self.publish(fake)
        self.assertEqual(fake.posted(), [])
        self.assertEqual(self.saved_marker()["id"], "old-id")
        self.assertEqual(self.uploaded_to, ["ada1o-s1-2026-testing"])

    def test_a_check_that_fails_for_another_reason_does_not_stop_the_publish(self):
        fake = FakeCloudflare(existing=set(), get_failure="Cloudflare API error 503: try again")
        self.publish(fake)
        self.assertEqual(fake.posted(), [], "only a 404 means the project is gone")
        self.assertEqual(self.uploaded_to, ["ada1o-s1-2026-testing"])


class FakeClock:
    """Stands in for the clock: a sleep moves it on and takes no time."""

    def __init__(self):
        self.seconds = 0.0

    def monotonic(self) -> float:
        return self.seconds

    def sleep(self, seconds: float):
        self.seconds += seconds


class ASectionRolledOverToANewAddress(unittest.TestCase):
    """#915: two websites for one section in one calendar year."""

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.course_dir = Path(self.temporary.name) / "ADA1O"
        self.public_dir = Path(self.temporary.name) / "section1" / "public"
        self.public_dir.mkdir(parents=True)
        (self.public_dir / "index.html").write_text("<html></html>", encoding="utf-8")
        self.records = self.course_dir / ".cloudflare_sites"
        self.records.mkdir(parents=True)
        self.old_name = deploy.suggest_pages_name("ADA1O", "1", "Testing")
        self.uploaded_to: list = []

    def publish(self, fake: FakeCloudflare, last_name="Testing"):
        def fake_upload(public_dir, project_name, token, account_id):
            self.uploaded_to.append(project_name)

        environment = {"CLOUDFLARE_API_TOKEN": "a-token", "CLOUDFLARE_ACCOUNT_ID": "an-account"}
        with mock.patch.dict("os.environ", environment, clear=True), \
             mock.patch.object(deploy, "cloudflare_api", fake), \
             mock.patch.object(deploy, "deploy_to_cloudflare", fake_upload), \
             mock.patch.object(deploy, "ensure_base_url_and_rebuild", lambda *arguments: None), \
             mock.patch.object(deploy, "get_or_prompt_teacher_last_name", self.fail), \
             redirect_stdout(io.StringIO()):
            deploy.publish_to_cloudflare(self.public_dir, self.course_dir, "ADA1O", "1", last_name)

    def leave_a_name(self, word: str):
        (self.records / "section1.address.json").write_text(
            json.dumps({"name": f"{self.old_name}-{word}", "word": word}), encoding="utf-8")

    def saved(self) -> dict:
        return json.loads((self.records / "section1.json").read_text(encoding="utf-8"))

    def test_the_new_class_gets_a_website_of_its_own(self):
        self.leave_a_name("fall")
        fake = FakeCloudflare(existing={self.old_name})
        self.publish(fake, last_name=None)
        self.assertEqual(self.uploaded_to, [f"{self.old_name}-fall"])
        self.assertEqual(self.saved()["name"], f"{self.old_name}-fall")
        self.assertEqual(self.saved()["word"], "fall")

    def test_twice_in_one_year_is_two_more_websites(self):
        existing = {self.old_name}
        for word in ["fall", "late"]:
            record = self.records / "section1.json"
            if record.exists():
                record.rename(self.records / f"section1.previous-{word}.json")
            self.leave_a_name(word)
            self.publish(FakeCloudflare(existing=existing))
            existing.add(self.uploaded_to[-1])
        self.assertEqual(self.uploaded_to, [f"{self.old_name}-fall", f"{self.old_name}-late"])

    def test_the_sections_own_record_comes_first(self):
        deploy.save_cloudflare_marker(self.course_dir, "1", {"name": self.old_name})
        self.leave_a_name("fall")
        self.publish(FakeCloudflare(existing={self.old_name}))
        self.assertEqual(self.uploaded_to, [self.old_name])

    def test_a_website_made_again_keeps_its_word(self):
        deploy.save_cloudflare_marker(
            self.course_dir, "1", {"name": f"{self.old_name}-fall", "word": "fall"})
        self.publish(FakeCloudflare(existing=set()))
        self.assertEqual(self.saved()["word"], "fall")

    def test_a_file_that_cannot_be_read_is_no_name(self):
        for text in ["", "[]", "null", "{}", '{"name": ""}']:
            (self.records / "section1.address.json").write_text(text, encoding="utf-8")
            self.assertIsNone(deploy.load_name_for_a_new_website(self.course_dir, "1"), text)

    def test_a_longest_name_from_the_contract_is_taken_whole(self):
        contract = json.loads((Path(__file__).resolve().parent.parent / "contracts" / "shared-rules.json")
                              .read_text(encoding="utf-8"))
        cases = contract["subjectMenus"]["rollOverSheet"]["addressWord"]["cases"]
        named = 0
        for case in cases:
            if case["name"]:
                self.assertEqual(deploy.sanitize_pages_name(case["name"]), case["name"], case["why"])
                named += 1
        self.assertGreaterEqual(named, 5)


class TheUploadWaitsUntilCloudflareKnowsANewProject(unittest.TestCase):
    """#1072: a project made seconds earlier can be known to one part of
    Cloudflare and not yet to the one wrangler asks for its upload token,
    which then fails the publish with "Project not found" (8000007)."""

    NAME = "ada1o-s1-2026-testing"
    QUESTION = f"/accounts/an-account/pages/projects/{NAME}/upload-token"

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.course_dir = Path(self.temporary.name) / "ADA1O"
        self.public_dir = Path(self.temporary.name) / "section1" / "public"
        self.public_dir.mkdir(parents=True)
        (self.public_dir / "index.html").write_text("<html></html>", encoding="utf-8")
        self.clock = FakeClock()
        self.refusals_left_at_upload: list = []

    def save_marker(self):
        deploy.save_cloudflare_marker(self.course_dir, "1", {
            "name": self.NAME, "id": "old-id",
            "subdomain": f"{self.NAME}.pages.dev", "account_id": "an-account",
        })

    def publish(self, fake: FakeCloudflare):
        def fake_upload(public_dir, project_name, token, account_id):
            self.assertEqual(project_name, self.NAME)
            self.refusals_left_at_upload.append(fake.upload_refusals)

        environment = {"CLOUDFLARE_API_TOKEN": "a-token", "CLOUDFLARE_ACCOUNT_ID": "an-account"}
        with mock.patch.dict("os.environ", environment, clear=True), \
             mock.patch.object(deploy, "cloudflare_api", fake), \
             mock.patch.object(deploy, "time", self.clock), \
             mock.patch.object(deploy, "suggest_pages_name", lambda *arguments: self.NAME), \
             mock.patch.object(deploy, "deploy_to_cloudflare", fake_upload), \
             mock.patch.object(deploy, "ensure_base_url_and_rebuild", lambda *arguments: None), \
             redirect_stdout(io.StringIO()):
            replaced, _ = deploy.publish_to_cloudflare(self.public_dir, self.course_dir, "ADA1O", "1", "Testing")
            return replaced

    def test_a_first_publish_uploads_only_once_cloudflare_knows_the_project(self):
        fake = FakeCloudflare(existing=set(), upload_refusals=3)
        self.publish(fake)
        self.assertEqual(self.refusals_left_at_upload, [0])
        self.assertEqual(fake.upload_questions(), [self.QUESTION] * 4)

    def test_a_project_made_again_is_waited_for_too(self):
        self.save_marker()
        fake = FakeCloudflare(existing=set(), upload_refusals=3)
        self.publish(fake)
        self.assertEqual(self.refusals_left_at_upload, [0])
        self.assertEqual(fake.upload_questions(), [self.QUESTION] * 4)

    def test_a_project_cloudflare_never_shows_is_left_to_the_upload_to_report(self):
        fake = FakeCloudflare(existing=set(), upload_refusals=10_000)
        self.publish(fake)
        self.assertEqual(len(self.refusals_left_at_upload), 1, "the upload must still be tried")
        self.assertLessEqual(self.clock.seconds, 31)
        self.assertGreaterEqual(self.clock.seconds, 29)

    def test_what_was_live_before_is_read_only_once_the_project_is_known(self):
        """The project's own record can answer 404 for a moment too. Read
        then, what was live before is "unknown", and Undo of this first
        deploy is refused."""
        name = self.NAME

        class SlowRecord(FakeCloudflare):
            def __call__(self, method, path, token, payload=None, timeout=None):
                if method == "GET" and path.endswith(f"/{name}") and self.posted() and self.upload_refusals > 0:
                    raise RuntimeError("Cloudflare API error 404: Project not found.")
                return super().__call__(method, path, token, payload, timeout)

        done = self.publish(SlowRecord(existing=set(), upload_refusals=3))
        self.assertIsNone(done["before"], "nothing was live before a first deploy")

    def test_each_question_has_a_time_limit_of_its_own(self):
        # The 30 s are counted between questions, so one Cloudflare accepts
        # and never answers would hold the publish for good.
        fake = FakeCloudflare(existing=set(), upload_refusals=1)
        self.publish(fake)
        self.assertEqual(len(fake.upload_time_limits), 2)
        for limit in fake.upload_time_limits:
            self.assertIsNotNone(limit)
            self.assertLessEqual(limit, 30)

    def test_the_time_limit_reaches_the_connection(self):
        given: list = []

        def fake_open(request, data=None, timeout=None, context=None):
            given.append(timeout)
            return io.BytesIO(b'{"success": true, "result": {}}')

        with mock.patch.object(deploy.urllib.request, "urlopen", fake_open):
            deploy.cloudflare_api("GET", "/accounts", "a-token", timeout=7)
        self.assertEqual(given, [7])

    def test_an_answer_cut_off_halfway_is_asked_for_again(self):
        fake = FakeCloudflare(existing=set(), upload_refusals=2,
                              upload_refusal=http.client.IncompleteRead(b"{"))
        self.publish(fake)
        self.assertEqual(self.refusals_left_at_upload, [0])

    def test_a_section_that_has_published_before_asks_nothing_more(self):
        self.save_marker()
        fake = FakeCloudflare(existing={self.NAME}, upload_refusals=3)
        self.publish(fake)
        self.assertEqual(fake.upload_questions(), [])
        self.assertEqual(self.clock.seconds, 0)
        self.assertEqual(len(self.refusals_left_at_upload), 1)


class TheMarkerIsTheContractsOwn(unittest.TestCase):

    def test_the_prefix_deploy_py_prints_is_the_one_both_apps_read(self):
        rules_path = Path(__file__).resolve().parent.parent / "contracts" / "shared-rules.json"
        rules = json.loads(rules_path.read_text(encoding="utf-8"))
        entries = rules["activityTrail"]["mustRecord"]
        found = None
        for entry in entries:
            if entry["event"] == "cloudflare project made again":
                found = entry
        self.assertIsNotNone(found, "the contract has no 'cloudflare project made again' event")
        self.assertEqual(found["marker"]["prefix"], deploy.CLOUDFLARE_REMADE_MARKER)


class LiveInputHeadersTests(unittest.TestCase):
    """#583: the live input block goes into public/_headers AFTER any rebuild
    (which empties public/) and BEFORE wrangler uploads the folder."""

    def test_the_block_is_written_between_the_rebuild_and_the_upload(self):
        import inspect
        source = inspect.getsource(deploy.publish_to_cloudflare)
        rebuild_at = source.index("ensure_base_url_and_rebuild(")
        live_at = source.index('isolation_headers.publish_headers(public_dir, "cloudflare")')
        upload_at = source.index("deploy_to_cloudflare(public_dir")
        self.assertLess(rebuild_at, live_at)
        self.assertLess(live_at, upload_at)


if __name__ == "__main__":
    unittest.main(verbosity=2)
