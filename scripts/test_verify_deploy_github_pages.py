#!/usr/bin/env python3
"""
verify-deploy.sh's GitHub Pages leg (#669, ruling 318.5), the REAL functions
and the REAL leg cut from it, against a stand-in host on 127.0.0.1. Nothing is
deployed, and GitHub is never asked. verify-deploy.ps1's twin is read here, and
its own -SelfTest runs it.

    python3 scripts/test_verify_deploy_github_pages.py
"""
import http.server
import json
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import unittest
from pathlib import Path

import launcher_test_trail  # noqa: F401  every launcher run here keeps its trail in a temp folder (#738)

sys.dont_write_bytecode = True

REPOSITORY = Path(__file__).resolve().parent.parent
MAC = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")
WINDOWS = (REPOSITORY / "verify-deploy.ps1").read_text(encoding="utf-8")
FOLDER = "/ics3u-s1-2026-testing/"
MARK = "plantoir-verify-deploy-run-20270101T000000Z-1"

HARNESS = r'''
set -u
WORK="$1"; FIRST_PUBLISH=false; COURSE=ICS3U; SECTION=1; SCRIPT_REPO="$2"; CONFIG="$WORK/none.json"
RUN_MARK="plantoir-verify-deploy-run-20270101T000000Z-1"; PUBLIC_DIR="$WORK/public"
NS_POLL=0; NS_WAIT=0; NS_PLAIN_FIRST=0; NS_CALL_WAIT=60; NS_CALL_DEADLINE=""
GH_POLL=0; GH_WAIT=5
NS_RETRY_LOG="$WORK/retries.tsv"; GH_TEST_NAME="plantoir-pages-test-"
MEASURED=(); SECOND_DEPLOY_RESULTS=(); RENDER_TARGETS=(); PASS=0; FAIL=0
ok() { echo "OK $1"; PASS=$((PASS+1)); }
no() { echo "NO $1"; FAIL=$((FAIL+1)); }
skip() { echo "SKIP $1"; }
hdr() { :; }
'''


def cut(name):
    found = re.search(r"(?m)^" + name + r"\(\) \{.*?^\}\n", MAC, re.S)
    if found is None:
        raise AssertionError(f"verify-deploy.sh has no function {name}")
    return found.group(0)


def block(name):
    found = re.search(rf"^# BEGIN {name}\n.*?^# END {name}\n", MAC, re.M | re.S)
    if found is None:
        raise AssertionError(f"verify-deploy.sh has no block {name}")
    return found.group(0)


def windows_function(name):
    found = re.search(r"^function " + re.escape(name) + r"\b.*?^\}\n", WINDOWS, re.M | re.S)
    if found is None:
        raise AssertionError(f"verify-deploy.ps1 has no function {name}")
    return found[0]


class StandInHost(http.server.ThreadingHTTPServer):
    """Serves `files` (path -> bytes); `old` answers a path's first askings at
    its plain address, as GitHub's saved copies do; `codes` answers a path,
    asked past the saved copies, with these statuses first."""
    daemon_threads = True

    def __init__(self, files, old=None, codes=None):
        self.files, self.old, self.codes = files, old or {}, codes or {}
        self.asked, self.extra, self.broken = [], {}, {}
        super().__init__(("127.0.0.1", 0), Answers)
        self.address = f"http://127.0.0.1:{self.server_port}"


class Answers(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        host = self.server
        host.asked.append(self.path)
        path, _, question = self.path.partition("?")
        body, status = host.files.get(path), 200
        if question and host.codes.get(path):
            body, status = b"", host.codes[path].pop(0)
        elif not question and host.old.get(path):
            body = host.old[path].pop(0)
        if path in host.broken:
            body, status = b"", host.broken[path]
        if body is None:
            body, status = b"", 404
        kind = {"wasm": "application/wasm", "css": "text/css", "mjs": "application/javascript", "js": "application/javascript"}
        self.send_response(status)
        self.send_header("Content-Type", kind.get(path.rsplit(".", 1)[-1], "text/html"))
        for name, value in host.extra.items():
            self.send_header(name, value)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass


BUILT_FRONT = b'<a href="./Lesson-One">one</a> <a href="/Lesson-Two">two</a>'
SENT_FRONT = b'<a href="./Lesson-One">one</a> <a href="/ics3u-s1-2026-testing/Lesson-Two">two</a>'
PROGRAM = "static/swift-wasm/" + "a" * 64 + ".wasm"
RUNNER = f'<div class="plantoir-runner" data-runner-wasm="{PROGRAM}"></div> This run: {MARK}.'.encode()
ENGINE = ["static/pyodide/" + name for name in ("pyodide.asm.wasm", "pyodide.asm.mjs", "pyodide.mjs", "plantoir-worker.js",
                                               "python_stdlib.zip", "pyodide-lock.json")]
ENGINE += ["static/swift/plantoir-swift-worker.js", "static/swift/plantoir-wasi.mjs", "static/katex/katex.min.css",
           "static/katex/fonts/KaTeX_Main-Regular.woff2"]


def the_site():
    files = {"": SENT_FRONT, "Runner-Deploy-Check": RUNNER, "Lesson-One": b"one", "Lesson-Two": b"two", PROGRAM: b"\0asm rest"}
    for name in ENGINE:
        files[name] = b"engine"
    return {FOLDER + name: body for name, body in files.items()}


@unittest.skipIf(sys.platform == "win32", "verify-deploy.ps1 has its own -SelfTest")
class GitHubPagesLegTests(unittest.TestCase):
    def setUp(self):
        self.work = Path(tempfile.mkdtemp(prefix="plantoir-github-leg-"))
        self.addCleanup(shutil.rmtree, self.work, True)
        public = self.work / "public"
        public.mkdir()
        (public / "index.html").write_bytes(BUILT_FRONT)
        (public / "Runner-Deploy-Check.html").write_bytes(RUNNER)
        self.log = self.work / "deploy.log"

    def host(self, files=None, **more):
        host = StandInHost(the_site() if files is None else files, **more)
        thread = threading.Thread(target=host.serve_forever)
        thread.start()
        self.addCleanup(thread.join)
        self.addCleanup(host.server_close)
        self.addCleanup(host.shutdown)
        return host

    def run_script(self, *lines, needs=()):
        names = ("last_header_block", "past_saved_copies", "fetch_headers", "measure_new_site_retries") + tuple(needs)
        text = HARNESS + "".join(cut(name) for name in names) + "\n".join(lines) + "\n"
        ran = subprocess.run(["/bin/bash", "-c", text, "bash", str(self.work), str(REPOSITORY)], capture_output=True, text=True, timeout=90)
        self.assertNotIn("command not found", ran.stderr)
        self.assertNotIn("unbound variable", ran.stderr)
        return ran

    def run_leg(self, host, *before, deploy_says="Live URL"):
        address = f"{host.address}{FOLDER}"
        said = "\r\n".join((" Deploying from local build: courses/ICS3U/.merged_output/section1/public", f" {deploy_says}: {address}", ""))
        (self.work / "says.log").write_bytes(said.encode())
        needs = ("render_target", "snapshot_cloudflare_upload", "github_page_as_built", "wait_for_github_pages", "github_url_from_log",
                 "name_the_first_repository", "check_engine", "check_page_links")
        return self.run_script('GITHUB_NOT_READY=""; SURNAME=Testingabcdef; WORKING_FOLDER="$WORK/folder"', 'set_destination() { echo "SET $1"; }',
                               'measure_deploy() { echo "DEPLOY ${*:3}"; cat "$WORK/says.log" >>"$2"; }',
                               'check_url() { echo "OK $1 is live ($2, $3)"; }', *before, block("github_leg"),
                               'echo "TARGET ${RENDER_TARGETS[*]:-none} WHY ${RENDER_WHY_github:-}"', needs=needs)

    def test_a_healthy_website_passes_every_check_and_is_rendered(self):
        host = self.host()
        ran = self.run_leg(host)
        self.assertNotIn("NO ", ran.stdout, ran.stderr)
        self.assertIn("SET github_pages\n", ran.stdout)
        self.assertIn("DEPLOY ICS3U 1 --target github\n", ran.stdout)
        self.assertIn(f"TARGET github|{host.address}{FOLDER}|0 WHY", ran.stdout)
        self.assertIn("OK GitHub Pages's page links: 2 same-site links, 2 answered 200", ran.stdout)

    def test_an_old_version_is_waited_for_until_the_new_one_shows(self):
        old = {FOLDER: [b"an older front page"] * 2, FOLDER + "Runner-Deploy-Check": [b"an older run"] * 3}
        ran = self.run_leg(self.host(old=old))
        self.assertIn("OK GitHub Pages — shows this deploy's front page and page of runnable code", ran.stdout)
        self.assertNotIn("NO ", ran.stdout, ran.stderr)

    def test_a_version_that_stays_old_could_not_be_checked_and_nothing_else_is_said_of_it(self):
        host = self.host(old={FOLDER: [b"an older front page"] * 100000})
        ran = self.run_leg(host, "GH_WAIT=1; GH_POLL=0.2")
        failed = [line for line in ran.stdout.splitlines() if line.startswith("NO ")]
        self.assertEqual(len(failed), 1, ran.stdout)
        self.assertIn("could not be checked", failed[0])
        self.assertIn("for up to 10 minutes", failed[0])
        self.assertIn("TARGET none WHY could not be checked", ran.stdout)
        self.assertFalse([path for path in host.asked if "pyodide" in path], "a page that could not be checked is not judged")

    def test_a_deploy_that_printed_no_address_is_not_reached(self):
        ran = self.run_leg(self.host(), deploy_says="Nowhere")
        self.assertIn("NO no GitHub Pages address in the output", ran.stdout)
        self.assertIn("TARGET none WHY its publish printed no address", ran.stdout)

    def test_a_missing_file_fails_in_the_same_words_as_on_the_other_hosts(self):
        files = the_site()
        del files[FOLDER + "static/pyodide/pyodide.mjs"]
        host = self.host(files)
        said = []
        for kind in ("github", ""):
            ran = self.run_script(f"check_engine Host '{host.address}{FOLDER}' {kind}", needs=("check_engine",))
            self.assertIn("NO Host answered HTTP 404 for static/pyodide/pyodide.mjs\n", ran.stdout)
            said.append([path.split("?")[0] for path in host.asked])
            host.asked.clear()
        self.assertEqual(set(said[0]), set(said[1]), "the same files are asked for")

    def test_only_github_pages_may_leave_the_page_of_runnable_code_unisolated(self):
        host = self.host()
        base = f"{host.address}{FOLDER}"
        ran = self.run_script(f"check_engine Host '{base}' github", needs=("check_engine",))
        self.assertNotIn("NO ", ran.stdout)
        self.assertIn("OK Host sends no COOP or COEP on the page of runnable code", ran.stdout)
        ran = self.run_script(f"check_engine Host '{base}'", needs=("check_engine",))
        self.assertIn("NO Host does not send COOP and COEP on the page of runnable code", ran.stdout)
        host.extra["Cross-Origin-Embedder-Policy"] = "require-corp"
        ran = self.run_script(f"check_engine Host '{base}' github", needs=("check_engine",))
        self.assertIn("NO Host sends COOP or COEP on the page of runnable code", ran.stdout)

    def test_a_host_that_gives_no_useful_answer_is_asked_once_more_at_once(self):
        page = FOLDER + "Lesson-One"
        for status in (429, 503):
            host = self.host(codes={page: [status]})
            ran = self.run_script(f"fetch_headers 200 '{host.address}{page}'")
            self.assertEqual(ran.stdout.split()[1], "200")
            self.assertEqual(ran.stderr, "")
            past = [path for path in host.asked if "plantoir-check=" in path]
            self.assertEqual(len(set(past)), 2, past)

    def test_no_useful_answer_twice_could_not_be_judged_and_still_fails(self):
        page = FOLDER + "Lesson-One"
        host = self.host(codes={page: [429, 503]})
        ran = self.run_script(f"fetch_headers 200 '{host.address}{page}'")
        self.assertEqual(ran.stdout.split()[1], "503")
        self.assertIn("could not be judged, since the host gave no useful answer twice", ran.stderr)
        self.assertNotIn("saved earlier", ran.stderr)

    def test_a_link_without_a_useful_answer_is_asked_once_more_then_could_not_be_judged(self):
        for statuses, passes in (([429], True), ([429, 503], False)):
            host = self.host(codes={FOLDER + "Lesson-One": list(statuses)})
            ran = self.run_script(f"check_page_links Host '{host.address}{FOLDER}' github", needs=("check_page_links",))
            self.assertEqual("OK Host's page links" in ran.stdout, passes, ran.stdout)
            self.assertEqual("could not be judged, since the host gave no useful answer twice" in ran.stdout, not passes, ran.stdout)

    def test_a_link_out_of_the_websites_own_folder_is_a_broken_link(self):
        files = the_site()
        files[FOLDER] = BUILT_FRONT
        ran = self.run_script(f"check_page_links Host '{self.host(files).address}{FOLDER}' github", needs=("check_page_links",))
        self.assertIn("/Lesson-Two -> HTTP 404", ran.stdout)

    def test_a_second_deploy_must_build_nothing(self):
        for line, words in (("Updating Quartz baseUrl to 'x'", "NO case: a second deploy with nothing changed BUILT AGAIN"),
                            ("", "OK case: a second deploy with nothing changed built nothing")):
            self.log.write_text(f" Uploading the built site to GitHub…\n{line}\n", encoding="utf-8")
            ran = self.run_script(f"judge_second_deploy case github '{self.log}' 0", needs=("judge_second_deploy",))
            self.assertIn(words, ran.stdout)
        self.log.write_text("nothing said\n")
        ran = self.run_script(f"judge_second_deploy case github '{self.log}' 0", needs=("judge_second_deploy",))
        self.assertIn("NO case: a second deploy with nothing changed said nothing about its upload", ran.stdout)

    def test_a_sharing_picture_of_another_website_on_the_account_fails(self):
        front = self.work / "front.html"
        for folder, words in (("ics3u-s1-2026-testing", "OK case's og:image is on its own host"), ("another", "NO case's og:image is not this website's own")):
            front.write_text(f'<meta property="og:image" content="https://quill.github.io/{folder}/static/og-image.png"/>')
            ran = self.run_script(f"judge_og_image case https://quill.github.io{FOLDER} '{front}' github_pages",
                                  needs=("leg_custom_domain", "judge_og_image"))
            self.assertIn(words, ran.stdout)

    def test_a_repository_name_already_taken_takes_the_suggested_one(self):
        ran = self.run_script('SURNAME=Testing', "launcher_answers", needs=("launcher_answers",))
        answer = [line for line in ran.stdout.splitlines() if "GitHub repository name" in line]
        self.assertEqual(len(answer), 1, ran.stdout)
        self.assertIn('send "\\r"', answer[0])

    def readiness(self, token, allowed, login):
        return self.run_script(f'VERIFY_DEPLOY_GITHUB_ACCOUNT="{allowed}"',
                               f'security() {{ [ -n "{token}" ] && echo "{token}"; }}',
                               f'curl() {{ cat >/dev/null; echo "ASKED" >>"$WORK/asked"; echo \'{{"login": "{login}", "id": 7}}\'; }}',
                               'echo "WHY $(github_not_ready)"', needs=("github_not_ready",)).stdout

    def test_only_the_named_test_account_is_ever_deployed_to(self):
        self.assertIn("WHY no GitHub token", self.readiness("", "Test-Account", "test-account"))
        self.assertIn("WHY VERIFY_DEPLOY_GITHUB_ACCOUNT does not name the test account", self.readiness("made-up", "", "test-account"))
        self.assertFalse((self.work / "asked").exists(), "GitHub is asked nothing until both are there")
        self.assertIn("WHY the saved GitHub token is not the test account's", self.readiness("made-up", "Test-Account", "a-teacher"))
        ready = self.readiness("made-up", "Test-Account", "test-account")
        self.assertEqual(ready, "WHY \n")

    def delete(self, name, owner, allowed="test-account"):
        return self.run_script(f'VERIFY_DEPLOY_GITHUB_ACCOUNT="{allowed}"; SITES_REPORT=()',
                               f"SITES_MADE=($'github\\t{name}\\t{owner}\\tTestingabcdef')",
                               'security() { echo made-up; }', 'curl() { cat >/dev/null; echo "ASKED ${*: -1}" >&2; printf 204; }',
                               "delete_sites_made", 'echo "${SITES_REPORT[0]}"', needs=("delete_sites_made",))

    def test_a_first_publish_deletes_only_its_own_repository_on_the_test_account(self):
        mine = "plantoir-pages-test-testingabcdef"
        ran = self.delete(mine, "test-account")
        self.assertIn(f"ASKED https://api.github.com/repos/test-account/{mine}\n", ran.stderr)
        self.assertIn("DELETED (HTTP 204)", ran.stdout)
        for name, owner, allowed in ((mine, "a-teacher", "test-account"), (mine, "test-account", ""), ("plantoir-pages-test-own", "test-account", "test-account")):
            ran = self.delete(name, owner, allowed)
            self.assertNotIn("ASKED", ran.stderr)
            self.assertIn("NOT deleted", ran.stdout)


    def test_no_repository_of_another_name_is_ever_deleted(self):
        for name in ("ics3u-s1-2026-testingabcdef", "my-plantoir-pages-test-testingabcdef", "plantoir-pages-test-testingabcdef/../own"):
            ran = self.delete(name, "test-account")
            self.assertNotIn("ASKED", ran.stderr)
            self.assertIn("NOT deleted (only a repository whose name begins plantoir-pages-test- may be deleted)", ran.stdout)

    def test_a_first_publish_names_its_repository_so_that_it_may_be_deleted(self):
        ran = self.run_leg(self.host(), "FIRST_PUBLISH=true", 'dig() { echo 127.0.0.1; }')
        left = self.work / "folder/courses/ICS3U/.github_sites/section1.address.json"
        self.assertTrue(left.exists(), ran.stderr)
        self.assertIn("NO the first publish's repository was not given a name that may be deleted", ran.stdout)
        sys.path.insert(0, str(REPOSITORY / "scripts"))
        import deploy  # The product's own reading of it, not this test's.
        self.assertEqual(deploy.load_name_for_a_new_website(self.work / "folder/courses/ICS3U", 1, ".github_sites"),
                         ("plantoir-pages-test-testingabcdef", ""))
        left.unlink()
        self.run_leg(self.host())
        self.assertFalse(left.exists(), "a plain run keeps the section's own repository")

    def test_github_is_not_tried_with_a_kept_course_when_the_account_was_refused(self):
        for why, tried in (("another account's", False), ("", True)):
            ran = self.run_script(f'FOLDER_TARGET=x; GITHUB_NOT_READY="{why}"', "reference_cases",
                                  'printf "%s\\n" "${REFERENCE_CASES[@]}"', needs=("reference_cases",))
            self.assertEqual("--target github\n" in ran.stdout, tried)
            self.assertEqual("SKIP " in ran.stdout, not tried)
        self.assertIn('\nreference_cases\nfor _case in "${REFERENCE_CASES[@]}"; do\n', MAC)

    def test_a_plain_address_whose_last_answer_says_nothing_could_not_be_judged(self):
        page = FOLDER + "Lesson-One"
        host = self.host()
        host.broken = {page: 503}
        words = "could not be judged, since the host's last answer says nothing about it (HTTP 503)"
        ran = self.run_script(f"fetch_headers 200 '{host.address}{page}'")
        self.assertEqual(ran.stdout.split()[1], "503")
        self.assertIn(words, ran.stderr)
        ran = self.run_script(f"check_page_links Host '{host.address}{FOLDER}' github", needs=("check_page_links",))
        self.assertIn("NO Host's page links", ran.stdout)
        self.assertIn(words, ran.stdout)


class BothComputersTests(unittest.TestCase):
    """What the Windows script must share with the Mac's; read, not run."""

    def test_github_pages_is_a_host_a_release_must_reach(self):
        self.assertIn("\nRENDER_HOSTS=(netlify cloudflare github)\n", MAC)
        self.assertIn("\n$script:RenderHosts = @('netlify', 'cloudflare', 'github')\n", WINDOWS)
        self.assertIn('      github)     set_destination "github_pages" "" ""\n', cut("run_second_deploys"))
        self.assertIn("github = 'github_pages'", windows_function("Invoke-SecondDeploys"))

    def test_a_first_publish_hides_the_section_repositorys_record(self):
        self.assertIn('"$WORKING_FOLDER/courses/$COURSE/.github_sites/section$SECTION.json"', block("first_publish_state"))
        self.assertIn('(Join-Path $WorkingFolder "courses\\$Course\\.github_sites\\section$Section.json")', WINDOWS)
        self.assertIn('print("github\\t"', block("first_publish_state"))
        self.assertIn("$kind = 'github'; $id = [string]$record.owner", windows_function("Restore-FirstPublishState"))

    def test_windows_deletes_by_the_macs_rules(self):
        self.assertIn('GH_TEST_NAME="plantoir-pages-test-"\n', MAC)
        self.assertIn("$script:GhTestName = 'plantoir-pages-test-'\n", WINDOWS)
        delete = windows_function("Remove-SitesMade")
        name = "if ($site.Kind -eq 'github' -and ($site.Name -cnotmatch '^[a-z0-9-]+$' -or -not $site.Name.StartsWith($script:GhTestName, [StringComparison]::Ordinal))) {"
        self.assertIn(name, delete)
        self.assertLess(delete.index(name), delete.index("Send-SiteDelete "))
        self.assertIn("$env:VERIFY_DEPLOY_GITHUB_ACCOUNT -and $site.Id -ieq $env:VERIFY_DEPLOY_GITHUB_ACCOUNT", delete)
        self.assertIn('if ($FirstPublish) { Write-FirstRepositoryName ', WINDOWS)

    def test_windows_deploys_only_to_the_named_account(self):
        ready = windows_function("Get-GitHubNotReady")
        places = []
        for piece in ("if (-not $HasToken) { return", "if (-not $env:VERIFY_DEPLOY_GITHUB_ACCOUNT) { return", "$login = Get-GitHubLogin",
                      "if (-not $login) { return", "if ($login -ine $env:VERIFY_DEPLOY_GITHUB_ACCOUNT) { return"):
            self.assertIn(piece, ready)
            places.append(ready.index(piece))
        self.assertEqual(places, sorted(places))

    def test_windows_checks_that_the_address_is_a_github_pages_one(self):
        self.assertIn('Check-Url "GitHub Pages" $githubUrl -MustEndWith "github.io"\n', WINDOWS)

    def test_a_run_that_publishes_nothing_never_asks_github(self):
        asked = [line for line in WINDOWS.splitlines() if "Get-GitHubNotReady (" in line and not line.startswith("function")]
        self.assertEqual(len(asked), 1)
        self.assertIn("if ($RenderedHere) {", asked[0])

    def test_the_ten_minutes_are_the_contracts(self):
        waits = json.loads((REPOSITORY / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))["githubPages"]
        self.assertIn("10 minutes", json.dumps(waits, ensure_ascii=False))
        for text in (MAC, WINDOWS):
            self.assertEqual(re.findall(r"(?m)^(?:GH_WAIT=.*:-|\$script:GhWait = )(\d+)", text), ["660"])

    def test_both_say_the_same(self):
        for words in ("could not be checked: GitHub Pages did not show this deploy's front page and page of runnable code within",
                      "It can show an earlier version for up to 10 minutes",
                      "shows this deploy's front page and page of runnable code (after",
                      "sends no COOP or COEP on the page of runnable code",
                      "sends COOP or COEP on the page of runnable code, which GitHub Pages never did",
                      "could not be judged, since the host gave no useful answer twice",
                      "VERIFY_DEPLOY_GITHUB_ACCOUNT does not name the test account",
                      "the saved GitHub token is not the test account's",
                      "og:image is not this website's own",
                      "only a repository whose name begins ",
                      "the first publish's repository was not given a name that may be deleted",
                      "could not be judged, since the host's last answer says nothing about it",
                      "built nothing (GitHub is sent one fresh copy each deploy, and counts no files)",
                      "no GitHub Pages address in the output"):
            for name, text in (("verify-deploy.sh", MAC), ("verify-deploy.ps1", WINDOWS)):
                self.assertIn(words, text, name)

    def test_the_windows_leg_asks_what_the_macs_asks_in_its_order(self):
        leg = WINDOWS[WINDOWS.index('Hdr "Destination 4 of 4 - GitHub Pages"'):WINDOWS.index("\nInvoke-RenderedSection\n")]
        places = [leg.index(piece) for piece in ('Set-Destination -Primary "github_pages"', '"--target", "github"', "Save-CloudflareUpload ",
                                                 "GitHubUrl-FromLog ", "Wait-GitHubPages ", "Check-Url ", "Check-Engine ", "Check-PageLinks ",
                                                 "Check-SharingCard ", "Add-RenderTarget 'github' $githubShown ")]
        self.assertEqual(places, sorted(places))


if __name__ == "__main__":
    unittest.main()
