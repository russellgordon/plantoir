#!/usr/bin/env python3
"""
verify-deploy.sh's fetches past a host's saved copies (#597), the REAL
functions cut from it, against a stand-in host on 127.0.0.1. Nothing is sent
anywhere else.

On 2026-12-31 a website deployed without one of its files passed the check on
Cloudflare, whose main address still answered from a copy saved before the
deploy. The stand-in does the same: a plain address answers from its saved
copies, and an address it was never asked before answers from the deploy.

    python3 scripts/test_deploy_check_sees_the_new_deploy.py
"""
import http.server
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
SCRIPT = (REPOSITORY / "verify-deploy.sh").read_text(encoding="utf-8")

HARNESS = r'''
set -u
WORK="$1"; FIRST_PUBLISH=false
NS_POLL=0; NS_WAIT=0; NS_PLAIN_FIRST=0; NS_CALL_WAIT=60; NS_CALL_DEADLINE=""
NS_RETRY_LOG="$WORK/retries.tsv"
MEASURED=()
ok() { echo "OK $1"; }
no() { echo "NO $1"; }
'''


def cut(name):
    """One function of verify-deploy.sh, from its first line to its closing brace."""
    found = re.search(r"(?m)^" + name + r"\(\) \{.*?^\}\n", SCRIPT, re.S)
    if found is None:
        raise AssertionError(f"verify-deploy.sh has no function {name}")
    return found.group(0)


class StandInHost(http.server.ThreadingHTTPServer):
    daemon_threads = True

    def __init__(self, deployed, saved):
        self.deployed, self.saved, self.asked = deployed, saved, []
        super().__init__(("127.0.0.1", 0), Answers)
        self.address = f"http://127.0.0.1:{self.server_port}"


class Answers(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        host = self.server
        host.asked.append(self.path)
        path = self.path.split("?")[0]
        body = host.saved.get(self.path, host.deployed.get(path))
        if body is not None:
            host.saved[self.path] = body
        self.send_response(404 if body is None else 200)
        self.send_header("Content-Type", "text/html")
        self.send_header("Cross-Origin-Embedder-Policy", "require-corp")
        self.send_header("Content-Length", str(len(body or b"")))
        self.end_headers()
        self.wfile.write(body or b"")

    def log_message(self, *args):
        pass


@unittest.skipIf(sys.platform == "win32", "verify-deploy.ps1 has its own -SelfTest")
class SeesTheNewDeploy(unittest.TestCase):
    FILE = "/static/mermaid/mermaid.mjs"
    PAGE = b'<a href="/Lesson-One">one</a> <a href="/Lesson-Two">two</a>'

    def host(self, deployed, saved):
        host = StandInHost(deployed, dict(saved))
        thread = threading.Thread(target=host.serve_forever)
        thread.start()
        self.addCleanup(thread.join)
        self.addCleanup(host.server_close)
        self.addCleanup(host.shutdown)
        return host

    def run_script(self, *lines):
        work = tempfile.mkdtemp(prefix="plantoir-sees-deploy-")
        self.addCleanup(shutil.rmtree, work)
        names = ("last_header_block", "past_saved_copies", "fetch_headers", "measure_new_site_retries", "check_page_links")
        text = HARNESS + "".join(cut(name) for name in names) + "\n".join(lines) + "\n"
        return subprocess.run(["/bin/bash", "-c", text, "bash", work], capture_output=True, text=True, timeout=60)

    def test_a_file_only_a_saved_copy_holds_is_not_there(self):
        host = self.host({}, {self.FILE: b"old"})
        for want in ("200", "page", "coep"):
            ran = self.run_script(f"fetch_headers {want} '{host.address}{self.FILE}'")
            self.assertEqual(ran.stdout.split()[1], "404", want + ran.stderr)
            self.assertIn("answers from a copy saved earlier", ran.stderr)

    def test_a_file_in_the_deploy_passes_with_the_main_addresss_own_headers(self):
        host = self.host({self.FILE: b"new"}, {})
        ran = self.run_script(f"fetch_headers coep '{host.address}{self.FILE}'")
        self.assertIn(" 200 ", ran.stdout.splitlines()[0])
        self.assertIn("Cross-Origin-Embedder-Policy: require-corp", ran.stdout)
        self.assertEqual(ran.stderr, "")
        self.assertEqual(host.asked[0], self.FILE, "the address a student opens is asked first")

    def test_the_same_file_is_never_asked_for_twice_by_one_address(self):
        host = self.host({self.FILE: b"new"}, {})
        self.run_script(f"fetch_headers 200 '{host.address}{self.FILE}'", f"fetch_headers 200 '{host.address}{self.FILE}?a=1'")
        past = [address for address in host.asked if "plantoir-check=" in address]
        self.assertEqual(len(past), 2, host.asked)
        self.assertNotEqual(past[0].split("plantoir-check=")[1], past[1].split("plantoir-check=")[1])
        self.assertTrue(past[1].startswith(self.FILE + "?a=1&plantoir-check="), past[1])

    def test_a_linked_page_only_a_saved_copy_holds_is_a_broken_link(self):
        site = {"/": self.PAGE, "/Runner-Deploy-Check": self.PAGE, "/Lesson-One": b"one"}
        host = self.host(site, {"/Lesson-Two": b"old"})
        ran = self.run_script(f"check_page_links case '{host.address}/' cloudflare")
        self.assertIn("NO case's page links", ran.stdout)
        self.assertIn("/Lesson-Two -> HTTP 404 from this deploy", ran.stdout)
        self.assertNotIn("/Lesson-One ->", ran.stdout)

    def test_links_to_pages_the_deploy_holds_pass(self):
        site = {"/": self.PAGE, "/Runner-Deploy-Check": self.PAGE, "/Lesson-One": b"one", "/Lesson-Two": b"two"}
        host = self.host(site, {})
        ran = self.run_script(f"check_page_links case '{host.address}/' cloudflare")
        self.assertIn("OK case's page links: 2 same-site links, 2 answered 200", ran.stdout, ran.stderr)


if __name__ == "__main__":
    unittest.main()
