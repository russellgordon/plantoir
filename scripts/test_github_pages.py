#!/usr/bin/env python3
"""
GitHub Pages (#669): github_pages.py and deploy.py's --target github, against
a GitHub made up here. No network, no Docker, no real token.

The made-up GitHub (FakeGitHub) stands at github_pages.send, the one door to
the network. It keeps repositories the way git does: it takes a pushed pack
apart, checks every object's name against its bytes, and moves the branch only
from the version the push names. So a pack that git would refuse is refused
here; test_git_itself_reads_the_pack asks the real git as well.

Run with:

    python3 scripts/test_github_pages.py
"""
import base64
import contextlib
import datetime
import hashlib
import http.server
import io
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import threading
import unittest
import urllib.error
import urllib.parse
import zlib
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
import contracts  # noqa: E402
import deploy  # noqa: E402
import test_deploy_sh_questions as launcher_harness  # noqa: E402
import test_deploy_tokens as tokens_harness  # noqa: E402
import github_pages  # noqa: E402
import launcher_test_trail  # noqa: E402,F401  keeps these runs out of the real trail
import toolchain_paths  # noqa: E402

REPO = Path(__file__).resolve().parent.parent
TOKEN = "github_pat_madeup_11EXAMPLE"
RULES = json.loads((REPO / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))["githubPages"]
KINDS = {1: "commit", 2: "tree", 3: "blob"}


def refused(status, message, **headers):
    return github_pages.Answer(status, headers, json.dumps({"message": message}).encode())


def said(value, status=200):
    return github_pages.Answer(status, {}, json.dumps(value).encode())


class FakeGitHub:
    def __init__(self):
        self.login = "Quill"
        self.repositories = {}
        self.next_id = 100
        self.calls = []
        self.answers_first = []  # (words in "METHOD path", answer), used once each
        self.builds_put_up = True
        self.build_status = "building"
        self.sent_blobs = []
        self.never_sent = []  # What a refused push named, and GitHub does not have.

    def make(self, name, owner=None):
        self.next_id += 1
        repository = {"id": self.next_id, "name": name, "owner": owner or self.login,
                      "objects": {}, "head": None, "pages": False, "served": None}
        self.repositories[f"{repository['owner']}/{name}".lower()] = repository
        return repository

    @staticmethod
    def shape(repository):
        return {"id": repository["id"], "name": repository["name"], "owner": {"login": repository["owner"]}}

    def only(self):
        assert len(self.repositories) == 1, self.repositories.keys()
        return next(iter(self.repositories.values()))

    def files(self, repository, commit=None, tree=None):
        """{path: (id, bytes)} of a version, by its commit or its top folder."""
        commit = commit or repository["head"]
        found = {}

        def walk(tree, before):
            data = repository["objects"][tree][1]
            position = 0
            while position < len(data):
                space = data.index(b" ", position)
                zero = data.index(b"\0", space)
                name = data[space + 1:zero].decode()
                identity = data[zero + 1:zero + 21].hex()
                if data[position:space] == b"40000":
                    walk(identity, before + name + "/")
                else:
                    found[before + name] = (identity, repository["objects"][identity][1])
                position = zero + 21
        walk(tree or repository["objects"][commit][1][5:45].decode(), "")
        return found

    def send(self, request, data=None, *, timeout, into=None):
        url = request.full_url
        method = request.get_method()
        path = url.replace(github_pages.API, "").replace(github_pages.GIT, "")
        self.calls.append(f"{method} {path}")
        for index, (words, answer) in enumerate(self.answers_first):
            if words in f"{method} {path}":
                self.answers_first.pop(index)
                if isinstance(answer, Exception):
                    raise answer
                return answer
        if ".github.io/" in url:
            return self.visit(url)
        sign_in = request.get_header("Authorization")
        if url.startswith(github_pages.GIT):
            wanted = "Basic " + base64.b64encode(f"x-access-token:{TOKEN}".encode()).decode()
            if sign_in != wanted:
                return refused(401, "Invalid username or token.")
            return self.take_a_push(path, data.read())
        if sign_in != f"Bearer {TOKEN}":
            return refused(401, "Bad credentials")
        answer = self.api(method, path, json.loads(data) if data else None)
        if into is not None and answer.status == 200:
            into.write(answer.body)
        return answer

    def api(self, method, path, payload):
        if (method, path) == ("GET", "/user"):
            return said({"login": self.login})
        if (method, path) == ("POST", "/user/repos"):
            if f"{self.login}/{payload['name']}".lower() in self.repositories:
                return github_pages.Answer(422, {}, json.dumps({
                    "message": "Repository creation failed.",
                    "errors": [{"message": "name already exists on this account"}]}).encode())
            assert payload["private"] is False and payload["auto_init"] is False
            return said(self.shape(self.make(payload["name"])), 201)
        found = re.match(r"/repos/([^/]+/[^/]+)(.*)$", path)
        repository = self.repositories.get(found.group(1).lower())
        if repository is None:
            return refused(404, "Not Found")
        rest = found.group(2)
        if rest == "":
            return said(self.shape(repository))
        if rest == "/git/ref/heads/site":
            if repository["head"] is None:
                return refused(409, "Git Repository is empty.")
            return said({"object": {"sha": repository["head"]}})
        if rest.startswith("/git/commits/"):
            text = repository["objects"][rest.rsplit("/", 1)[1]][1].decode()
            seconds = int(re.search(r"committer .* (\d+) \+0000", text).group(1))
            moment = datetime.datetime.fromtimestamp(seconds, datetime.timezone.utc)
            return said({"tree": {"sha": text[5:45]}, "message": text.split("\n\n", 1)[1],
                         "committer": {"date": moment.strftime("%Y-%m-%dT%H:%M:%SZ")}})
        if rest.startswith("/git/trees/"):
            entries = [{"path": "Concepts", "type": "tree", "sha": "0" * 40}]
            for name, (identity, _) in self.files(repository, tree=rest.split("/")[-1].split("?")[0]).items():
                entries.append({"path": name, "type": "blob", "sha": identity})
            return said({"tree": entries, "truncated": False})
        if rest.startswith("/git/blobs/"):
            return github_pages.Answer(200, {}, repository["objects"][rest.rsplit("/", 1)[1]][1])
        if rest.startswith("/tarball/"):
            if rest.rsplit("/", 1)[1] not in repository["objects"]:
                return refused(404, "Not Found")
            held = io.BytesIO()
            with tarfile.open(fileobj=held, mode="w:gz") as archive:
                for name, (_, data) in self.files(repository, rest.rsplit("/", 1)[1]).items():
                    member = tarfile.TarInfo("quill-site-abc/" + name)
                    member.size = len(data)
                    archive.addfile(member, io.BytesIO(data))
            return github_pages.Answer(200, {}, held.getvalue())
        if rest == "/pages" and method == "GET":
            return said({}) if repository["pages"] else refused(404, "Not Found")
        if rest == "/pages" and method == "POST":
            assert payload == {"build_type": "legacy", "source": {"branch": "site", "path": "/"}}
            repository["pages"] = True
            self.put_up(repository)
            return said({}, 201)
        if rest == "/pages/builds/latest":
            return said({"commit": repository["head"], "status": self.build_status, "error": {"message": "Page build failed."}})
        raise AssertionError(f"not made up: {method} {path}")

    def add_by_hand(self, repository, path, data):
        """A file added on GitHub's own pages: a commit with a parent, by a
        person, on the branch the website is served from."""
        files = {name: identity for name, (identity, _) in self.files(repository).items()}
        files[path] = github_pages.git_id("blob", data)
        repository["objects"][files[path]] = ("blob", data)
        top, folders = github_pages.folders_of(files)
        for identity, folder in folders.items():
            repository["objects"][identity] = ("tree", folder)
        who = "Quill <quill@example.com> 1800000500 +0000"
        commit = f"tree {top}\nparent {repository['head']}\nauthor {who}\ncommitter {who}\n\nAdd {path}\n".encode()
        repository["head"] = github_pages.git_id("commit", commit)
        repository["objects"][repository["head"]] = ("commit", commit)
        self.put_up(repository)
        return repository["head"]

    def put_up(self, repository):
        if self.builds_put_up and repository["pages"]:
            repository["served"] = repository["head"]

    def take_a_push(self, path, data):
        repository = self.repositories.get(path.replace(".git/git-receive-pack", "").strip("/").lower())
        if repository is None:
            return github_pages.Answer(404, {}, b"Repository not found.")
        length = int(data[:4], 16)
        old, new, branch = data[4:length].split(b"\0")[0].decode().split(" ")
        assert data[length:length + 4] == b"0000"
        pack = data[length + 4:]
        assert pack[-20:] == hashlib.sha1(pack[:-20]).digest(), "the pack's checksum"
        kind, version, count = struct.unpack(">4sII", pack[:12])
        assert (kind, version) == (b"PACK", 2)
        position = 12
        objects = {}
        for _ in range(count):
            byte = pack[position]
            position += 1
            number, size, shift = (byte >> 4) & 7, byte & 15, 4
            while byte & 0x80:
                byte = pack[position]
                position += 1
                size |= (byte & 0x7F) << shift
                shift += 7
            opener = zlib.decompressobj()
            body = opener.decompress(pack[position:-20])
            position = len(pack) - 20 - len(opener.unused_data)
            assert len(body) == size
            identity = hashlib.sha1(f"{KINDS[number]} {size}\0".encode() + body).hexdigest()
            objects[identity] = (KINDS[number], body)
            if KINDS[number] == "blob":
                self.sent_blobs.append(identity)
        assert position == len(pack) - 20
        shown = repository["head"] or "0" * 40
        if old != shown:
            line = f"ng {branch} cannot lock ref '{branch}': is at {shown} but expected {old}\n"
        else:
            held = {**repository["objects"], **objects}
            try:
                self.files({"objects": held}, new)  # Every object the version names is there.
            except KeyError as missing:
                self.never_sent.append(missing.args[0])
                line = f"ng {branch} missing necessary objects\n"
            else:
                repository["objects"] = held
                repository["head"] = new
                self.put_up(repository)
                line = f"ok {branch}\n"
        report = "".join(f"{len(piece) + 4:04x}{piece}" for piece in ("unpack ok\n", line)) + "0000"
        return github_pages.Answer(200, {}, report.encode())

    def visit(self, url):
        host, name, rest = re.match(r"https://([^/]+)/([^/]+)/([^?]*)", url).groups()
        repository = self.repositories.get(f"{host.split('.')[0]}/{name}")
        if repository is None or repository["served"] is None:
            return github_pages.Answer(404, {}, b"")
        found = self.files(repository, repository["served"]).get(urllib.parse.unquote(rest) or "index.html")
        return github_pages.Answer(200, {}, found[1]) if found else github_pages.Answer(404, {}, b"")


class WithAFakeGitHub(unittest.TestCase):
    def setUp(self):
        self.temp = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.temp, ignore_errors=True)
        self.hub = FakeGitHub()
        self.clock = [1000.0]
        self.wall = [1_800_000_000]
        contracts.reset_cache()
        self.addCleanup(contracts.reset_cache)
        self.course = self.temp / "courses" / "ICS3U"
        self.section = self.temp / "builds" / "ICS3U" / "section1"
        self.public = self.section / "public"
        self.public.mkdir(parents=True)
        self.course.mkdir(parents=True)
        (self.course / "course_config.json").write_text('{"course_code":"ICS3U","deploy_target":"github_pages"}')
        self.write("index.html", '<html><body>one <a href="/Concepts/Loops">Loops</a></body></html>')
        self.write("Concepts/Loops.html", "<html><body>Loops</body></html>")
        self.write("Concepts/Same.html", "<html><body>never changes</body></html>")
        self.rebuilt_for = []
        self.kept = self.temp / "kept"

        def sleep(seconds):
            self.clock[0] += seconds

        def rebuild(section_dir, address, *_):
            self.rebuilt_for.append(address)
        for patch in (
                mock.patch.object(toolchain_paths, "CONTRACTS_DIR", REPO / "contracts"),
                mock.patch.object(toolchain_paths, "COURSES_DIR", self.temp / "courses"),
                mock.patch.object(toolchain_paths, "merged_output_root", lambda course: self.temp / "builds" / course.name),
                mock.patch.object(toolchain_paths, "site_carries_preview_client", lambda public: False),
                mock.patch.object(deploy, "COURSES_ROOT", self.temp / "courses"),
                mock.patch.object(deploy, "ensure_base_url_and_rebuild", rebuild),
                mock.patch.object(deploy, "load_teacher_last_name", lambda: "quillfeather"),
                mock.patch.object(deploy, "NON_INTERACTIVE", False),
                mock.patch.object(github_pages, "send", self.hub.send),
                mock.patch.object(github_pages.time, "sleep", sleep),
                mock.patch.object(github_pages.time, "monotonic", lambda: self.clock[0]),
                mock.patch.object(github_pages.time, "time", self.now),
                mock.patch.dict(os.environ, {"GITHUB_PAGES_TOKEN": TOKEN})):
            patch.start()
            self.addCleanup(patch.stop)

    def now(self):
        self.wall[0] += 1
        return self.wall[0]

    def write(self, path, text):
        file = self.public / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text, encoding="utf-8")

    def run_deploy(self, *more, at_a_terminal=False):
        """(exit status, what was printed) of deploy.py --target github, with
        nobody there to answer unless a test says so, wherever it is started."""
        out = io.StringIO()
        status = 0
        arguments = ["deploy.py", "--target", "github", "--course", "ICS3U", "--section", "1", *more]
        with mock.patch.object(sys, "argv", arguments), mock.patch("sys.stdin.isatty", return_value=at_a_terminal), \
                contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            try:
                deploy.main()
            except SystemExit as stopped:
                status = stopped.code
        self.assertNotIn(TOKEN, out.getvalue())
        return status, out.getvalue()

    def deployed(self, *more):
        status, out = self.run_deploy(*more)
        self.assertEqual(status, 0, out)
        return self.marker(out, "PLANTOIR_DEPLOY_REPLACED:"), out

    def marker(self, out, name):
        lines = [line for line in out.splitlines() if line.startswith(name)]
        self.assertEqual(len(lines), 1, out)
        return json.loads(lines[0][len(name):])

    def record(self):
        return json.loads((self.course / ".github_sites" / "section1.json").read_text())

    def page(self, path="index.html"):
        repository = self.hub.only()
        return self.hub.files(repository, repository["served"])[path][1].decode()

    def assertStoppedBy(self, key, status, out):
        self.assertEqual(status, 1, out)
        for line in RULES["failures"][key]["lines"]:
            for piece in re.split(r"\{\w+\}", line):
                self.assertIn(piece, out)
        self.assertNotIn("PLANTOIR_DEPLOY_REPLACED:", out)
        self.assertNotIn("Deploy complete", out)


class ADeploy(WithAFakeGitHub):
    def test_the_first_deploy_makes_one_repository_and_ends_when_it_is_served(self):
        line, out = self.deployed()
        repository = self.hub.only()
        self.assertEqual(repository["name"], f"ics3u-s1-{deploy.NOW.year}-quillfeather")
        self.assertEqual(self.record(), {"name": repository["name"], "owner": "Quill", "id": repository["id"],
                                         "address": f"quill.github.io/{repository['name']}"})
        self.assertEqual(repository["served"], repository["head"])
        self.assertEqual(line, {"destination": "github_pages", "repository": f"Quill/{repository['name']}",
                                "before": None, "after": repository["head"]})
        self.assertEqual(self.rebuilt_for, [f"quill.github.io/{repository['name']}"])
        progress = RULES["progress"]
        lines = [progress["making"], progress["ready"].replace("{repository}", repository["name"]), progress["uploading"],
                 progress["waiting"], progress["live"].replace("{address}", self.record()["address"]), progress["done"]]
        printed = [text for text in out.splitlines() if text in lines]
        self.assertEqual(printed, lines)

    def test_what_is_sent(self):
        (self.public / "_headers").write_text("/*\n  X: y\n")
        self.write("_under/page.html", "<html></html>")
        self.write("Concepts/Théâtre, à côté.html", "<html></html>")
        self.deployed()
        files = self.hub.files(self.hub.only())
        self.assertEqual(files[".nojekyll"][1], b"")
        self.assertIn("_under/page.html", files)
        self.assertIn("Concepts/Théâtre, à côté.html", files)
        self.assertNotIn("_headers", files)
        # Links typed from the top are moved in what is sent, never on the disk.
        self.assertIn(f'href="/{self.record()["name"]}/Concepts/Loops"', self.page())
        self.assertIn('href="/Concepts/Loops"', (self.public / "index.html").read_text())

    def test_each_deploy_is_one_fresh_copy(self):
        first, _ = self.deployed()
        (self.public / "Concepts" / "Loops.html").unlink()
        self.write("index.html", "<html>two</html>")
        self.hub.sent_blobs.clear()
        second, out = self.deployed()
        repository = self.hub.only()
        commit = repository["objects"][second["after"]][1].decode()
        self.assertNotIn("parent", commit)
        self.assertIn("Plantoir <noreply@plantoir.app>", commit)
        self.assertNotEqual(first["after"], second["after"])
        self.assertNotIn("Concepts/Loops.html", self.hub.files(repository))
        self.assertEqual(self.page(), "<html>two</html>")
        # The page and the version file; what GitHub has is not sent again.
        self.assertEqual(len(self.hub.sent_blobs), 2)
        self.assertIn(RULES["progress"]["existing"].replace("{repository}", repository["name"]), out)

    def test_the_pages_are_recorded_as_published(self):
        (self.section / ".visible-pages.json").write_text('{"buildId": "b1", "places": []}')
        (self.section / ".build-id").write_text("b1")
        self.deployed()
        kept = list((self.course / ".publish_state" / "section1.published-pages").iterdir())
        self.assertEqual(len(kept), 1)
        self.assertTrue(kept[0].name.endswith("-github.json"))

    def test_the_record_says_when_the_website_was_seen_to_be_up(self):
        (self.section / ".visible-pages.json").write_text('{"buildId": "b1", "places": []}')
        (self.section / ".build-id").write_text("b1")
        moments = iter(["20261228T140000Z", "20261228T140050Z"])
        seen = []
        waited = github_pages.wait_until_served

        def wait(*arguments):
            folder = self.course / ".publish_state" / "section1.published-pages"
            seen.append([json.loads(one.read_text(encoding="utf-8")).get("servedAt") for one in folder.iterdir()])
            return waited(*arguments)

        with mock.patch.object(deploy, "moment_now", lambda: next(moments)), \
                mock.patch.object(github_pages, "wait_until_served", wait):
            self.deployed()
        kept = list((self.course / ".publish_state" / "section1.published-pages").iterdir())
        self.assertEqual([one.name for one in kept], ["20261228T140000Z-github.json"])
        self.assertEqual(json.loads(kept[0].read_text(encoding="utf-8")).get("servedAt"), "20261228T140050Z")
        # Written while the files are only sent, it names no moment yet.
        self.assertEqual(seen, [[None]])

    def test_a_name_roll_over_chose_is_used(self):
        folder = self.course / ".github_sites"
        folder.mkdir()
        (folder / "section1.address.json").write_text('{"name": "ics3u-s1-2026-quillfeather-maple", "word": "maple"}')
        self.deployed()
        self.assertEqual(self.hub.only()["name"], "ics3u-s1-2026-quillfeather-maple")
        self.assertEqual(self.record()["word"], "maple")

    def test_a_repository_deleted_on_github_is_made_again(self):
        self.deployed()
        name = self.hub.only()["name"]
        self.hub.repositories.clear()
        line, out = self.deployed()
        self.assertEqual(self.hub.only()["name"], name)
        self.assertIsNone(line["before"])
        self.assertIn("so it has been made again", out)

    def test_a_website_turned_off_on_github_is_turned_on(self):
        self.deployed()
        self.hub.only()["pages"] = False
        self.write("index.html", "<html>two</html>")
        self.deployed()
        self.assertEqual(self.page(), "<html>two</html>")


class WhatStopsADeploy(WithAFakeGitHub):
    def test_no_token(self):
        with mock.patch.dict(os.environ, {"GITHUB_PAGES_TOKEN": ""}):
            self.assertStoppedBy("tokenMissing", *self.run_deploy())
        self.assertEqual(self.hub.calls, [])

    def test_a_token_github_refuses_or_that_has_ended(self):
        with mock.patch.dict(os.environ, {"GITHUB_PAGES_TOKEN": "github_pat_other"}):
            self.assertStoppedBy("tokenRefused", *self.run_deploy())
        self.assertEqual(self.hub.repositories, {})

    def test_a_token_without_the_permission(self):
        self.hub.answers_first = [("POST /user/repos", refused(403, "Resource not accessible by personal access token"))]
        self.assertStoppedBy("tokenCannotDoThis", *self.run_deploy())

    def test_a_token_of_another_account_makes_nothing(self):
        self.deployed()
        self.hub.login = "someone-else"
        status, out = self.run_deploy()
        self.assertStoppedBy("anotherAccount", status, out)
        self.assertIn("Your token is for another GitHub account, someone-else.", out)
        self.assertEqual(len(self.hub.repositories), 1)

    def test_a_repository_plantoir_did_not_make_is_never_touched(self):
        theirs = self.hub.make(f"ics3u-s1-{deploy.NOW.year}-quillfeather")
        for flags in ([], ["--non-interactive"]):  # Nobody at a terminal, and nobody at all.
            with self.subTest(flags=flags):
                status, out = self.run_deploy(*flags)
                self.assertEqual(status, deploy.NEEDS_AN_ANSWER, out)
                self.assertIn(RULES["nameTaken"]["sheet"]["explanation"], out)
                self.assertEqual(self.hub.only(), theirs, "the next name is not taken by itself")
                self.assertIsNone(theirs["head"])
                self.assertFalse(theirs["pages"])
                self.assertFalse((self.course / ".github_sites").exists())

    def test_nor_one_made_since_with_a_recorded_name(self):
        self.deployed()
        name = self.hub.only()["name"]
        self.hub.repositories.clear()
        theirs = self.hub.make(name)
        before = self.record()
        self.assertEqual(self.run_deploy()[0], deploy.NEEDS_AN_ANSWER)
        self.assertIsNone(theirs["head"])
        self.assertEqual(self.record(), before)
        status, out, _ = self.deploy_answering("")
        self.assertEqual(status, 0, out)
        self.assertIsNone(theirs["head"])
        self.assertEqual(self.record()["name"], name + "-2")
        self.assertNotIn("has been made again", out)
        self.assertStoppedBy("nameTaken", *self.put_back_with_the_record(before))

    def put_back_with_the_record(self, record):
        """Undo Deploy asks nobody anything, so there the name stops it."""
        (self.course / ".github_sites" / "section1.json").write_text(json.dumps(record))
        return self.run_deploy("--put-back-version", "a" * 40, "--replacing", "b" * 40, "--keep-replaced-in", str(self.kept))

    def deploy_answering(self, *answers):
        """(exit status, what was printed, the prompts), run by the app, with
        these answers typed; EOFError stands for the end of the input."""
        prompts = []
        waiting = list(answers)

        def typed(words):
            prompts.append(words)
            answer = waiting.pop(0)
            if answer is EOFError:
                raise EOFError
            return answer
        with mock.patch("builtins.input", typed), mock.patch.dict(os.environ, {"PLANTOIR_RUN_BY_APP": "1"}):
            status, out = self.run_deploy(at_a_terminal=True)
        self.assertEqual(waiting, [], "an answer was never asked for")
        return status, out, prompts

    def test_a_taken_name_is_asked_about_until_one_is_free(self):
        rules = RULES["nameTaken"]
        name = f"ics3u-s1-{deploy.NOW.year}-quillfeather"
        theirs = [self.hub.make(taken) for taken in (name, name + "-2", "maple-ics3u")]
        # Enter takes the one filled in; the second answer is tidied.
        status, out, prompts = self.deploy_answering("", " Maple_ICS3U ", "")
        self.assertEqual(status, 0, out)
        asked = [(name, name + "-2"), (name + "-2", name + "-3"), ("maple-ics3u", "maple-ics3u-2")]
        self.assertEqual(prompts, [f"{rules['question']} [{suggested}]: " for _, suggested in asked])
        marker = "PLANTOIR_QUESTION: repositoryNameConflict "
        lines = [json.loads(line[len(marker):]) for line in out.splitlines() if line.startswith(marker)]
        self.assertEqual(lines, [{"taken": taken, "suggested": suggested} for taken, suggested in asked])
        self.assertEqual(self.record()["name"], "maple-ics3u-2")
        self.assertIn("https://quill.github.io/maple-ics3u-2/", out)
        self.assertTrue(all(one["head"] is None and not one["pages"] for one in theirs))
        self.deployed()  # Recorded, so nobody is asked again.

    def test_backing_out_of_the_question_makes_nothing(self):
        theirs = self.hub.make(f"ics3u-s1-{deploy.NOW.year}-quillfeather")
        for answer in ("q", EOFError):
            with self.subTest(answer=answer):
                status, out, _ = self.deploy_answering(answer)
                self.assertEqual(status, 1, out)
                self.assertIn(RULES["nameTaken"]["cancelled"], out)
                self.assertEqual(self.hub.only(), theirs)
                self.assertFalse((self.course / ".github_sites").exists())

    def test_the_word_roll_over_chose_goes_when_the_name_does(self):
        folder = self.course / ".github_sites"
        folder.mkdir()
        (folder / "section1.address.json").write_text('{"name": "ics3u-maple", "word": "maple"}')
        self.hub.make("ics3u-maple")
        self.assertEqual(self.deploy_answering("ics3u-other")[0], 0)
        self.assertNotIn("word", self.record())

    def test_githubs_limit_on_requests_is_not_a_bad_token(self):
        for answer in (refused(403, "API rate limit exceeded", **{"X-RateLimit-Remaining": "0"}),
                       refused(403, "You have exceeded a secondary rate limit."), refused(429, "Slow down")):
            with self.subTest(answer=answer.words()):
                self.hub.answers_first = [("POST /user/repos", answer)]
                self.assertStoppedBy("tooManyRequests", *self.run_deploy())

    def test_no_connection(self):
        self.hub.answers_first = [("POST /user/repos", urllib.error.URLError("no route"))]
        self.assertStoppedBy("didNotAnswer", *self.run_deploy())

    def test_a_networks_own_sign_in_page(self):
        self.hub.answers_first = [("POST /user/repos", github_pages.Answer(200, {}, b"<html>Sign in to the Wi-Fi</html>"))]
        self.assertStoppedBy("didNotAnswer", *self.run_deploy())

    def test_a_file_over_the_limit_is_named_and_nothing_is_sent(self):
        with (self.public / "long video.mp4").open("wb") as handle:
            handle.truncate(RULES["limits"]["largestFile"]["bytes"] + 1)
        status, out = self.run_deploy()
        self.assertStoppedBy("fileTooLarge", status, out)
        self.assertIn("long video.mp4 — 100.0 MB", out)
        self.assertIn(RULES["failures"]["fileTooLarge"]["after"][0], out)
        self.assertEqual(self.hub.calls, [])

    def test_a_website_over_the_limit(self):
        for number in range(11):
            with (self.public / f"{number}.mp4").open("wb") as handle:
                handle.truncate(RULES["limits"]["largestFile"]["bytes"])
        self.assertStoppedBy("websiteTooLarge", *self.run_deploy())
        self.assertEqual(self.hub.calls, [])

    def test_another_deploy_got_there_first(self):
        self.deployed()
        repository = self.hub.only()
        real = github_pages.replace_website

        def beaten(*given):
            repository["head"] = "9" * 40
            return real(*given)
        with mock.patch.object(github_pages, "replace_website", beaten):
            self.assertStoppedBy("changedMeanwhile", *self.run_deploy())
        self.assertEqual(repository["head"], "9" * 40)

    def test_github_does_not_take_the_push(self):
        report = b"000eunpack ok\n0035ng refs/heads/site pre-receive hook declined\n0000"
        self.hub.answers_first = [("git-receive-pack", github_pages.Answer(200, {}, report))]
        status, out = self.run_deploy()
        self.assertStoppedBy("didNotTakeIt", status, out)
        self.assertIn(" Details: pre-receive hook declined\n", out)

    def test_the_website_never_comes_up(self):
        self.hub.builds_put_up = False
        start = self.clock[0]
        status, out = self.run_deploy()
        self.assertStoppedBy("neverCameUp", status, out)
        self.assertIn("had not put it up after 12 minutes", out)
        self.assertGreaterEqual(self.clock[0] - start, RULES["waiting"]["giveUpAfterSeconds"])
        self.assertLess(self.clock[0] - start, RULES["waiting"]["giveUpAfterSeconds"] + 60)

    def test_github_says_its_own_work_failed(self):
        self.hub.builds_put_up = False
        self.hub.build_status = "errored"
        start = self.clock[0]
        status, out = self.run_deploy()
        self.assertStoppedBy("couldNotPutItUp", status, out)
        self.assertIn("Page build failed.", out)
        self.assertLess(self.clock[0] - start, 60)

    def test_a_moment_without_an_answer_does_not_end_the_wait(self):
        real = self.hub.put_up
        self.hub.put_up = lambda repository: None
        self.hub.answers_first = [("/pages/builds/latest", urllib.error.URLError("dropped"))]

        def later(seconds):
            self.clock[0] += seconds
            real(self.hub.only())
        with mock.patch.object(github_pages.time, "sleep", later):
            self.deployed()

    def test_a_first_deploy_whose_website_is_not_turned_on_says_the_files_are_there(self):
        for answer in (urllib.error.URLError("dropped"), refused(403, "Resource not accessible by personal access token")):
            with self.subTest(answer=answer):
                self.hub.repositories.clear()
                self.hub.answers_first = [("POST /repos/", answer)]
                status, out = self.run_deploy()
                self.assertStoppedBy("sentButNotUp", status, out)
                self.assertNotIn("nothing was deployed", out)
                self.assertIsNotNone(self.hub.only()["head"])
        self.deployed()  # And the next one puts it right.

    def test_a_later_deploy_that_cannot_turn_the_website_on_has_changed_nothing(self):
        first, _ = self.deployed()
        self.write("index.html", "<html>two</html>")
        self.hub.answers_first = [("/pages", urllib.error.URLError("dropped"))]
        self.assertStoppedBy("didNotAnswer", *self.run_deploy())
        self.assertEqual(self.hub.only()["head"], first["after"])
        self.assertEqual(self.hub.only()["served"], first["after"])

    def test_a_token_refused_during_the_wait_does_not_undo_the_words(self):
        self.deployed()
        self.write("index.html", "<html>two</html>")
        self.hub.builds_put_up = False
        real = github_pages.time.sleep

        def later(seconds):
            real(seconds)
            self.hub.builds_put_up = True
            self.hub.put_up(self.hub.only())
        self.hub.answers_first = [("/pages/builds/latest", refused(401, "Bad credentials"))]
        with mock.patch.object(github_pages.time, "sleep", later):
            self.deployed()
        self.assertEqual(self.page(), "<html>two</html>")

    def test_a_token_that_cannot_be_sent_is_not_printed(self):
        """The made-up GitHub stands aside: the real door refuses the header."""
        def the_real_refusal(request, *_, **__):
            raise ValueError(f"Invalid header value {request.get_header('Authorization').encode()!r}")
        with mock.patch.object(github_pages, "send", the_real_refusal):
            status, out = self.run_deploy()  # run_deploy looks for the token.
        self.assertStoppedBy("didNotAnswer", status, out)

    def test_the_words_for_a_taken_name_never_say_to_delete_or_rename(self):
        words = " ".join(RULES["failures"]["nameTaken"]["lines"]).lower()
        for word in ("delete", "rename", "remove"):
            self.assertNotIn(word, words)

    def test_nobody_is_there_to_give_a_surname(self):
        with mock.patch.object(deploy, "load_teacher_last_name", lambda: None):
            status, _ = self.run_deploy("--non-interactive")
        self.assertEqual(status, deploy.NEEDS_AN_ANSWER)
        self.assertEqual(self.hub.repositories, {})


class UndoDeploy(WithAFakeGitHub):
    def two_deploys(self):
        self.deployed("--keep-replaced-in", str(self.kept))
        (self.public / "Concepts" / "Loops.html").unlink()
        self.write("index.html", "<html>two</html>")
        line, _ = self.deployed("--keep-replaced-in", str(self.kept))
        return line

    def put_back(self, version, replacing):
        return self.run_deploy("--put-back-version", version, "--replacing", replacing, "--keep-replaced-in", str(self.kept))

    def test_undo_sends_the_earlier_website_again_and_redo_the_later(self):
        line = self.two_deploys()
        self.assertRegex(line["before"], "^[0-9a-f]{40}$")
        # The two files the second deploy replaced, its version file, and no other.
        self.assertEqual(len(list((self.kept / "files").iterdir())), 3)
        status, out = self.put_back(line["before"], line["after"])
        self.assertEqual(status, 0, out)
        self.assertEqual(self.marker(out, "PLANTOIR_PUT_BACK:"),
                         {"destination": "github_pages", "repository": line["repository"],
                          "version": line["before"], "served": True})
        self.assertEqual(self.hub.only()["head"], line["before"])
        self.assertIn("one ", self.page())
        self.assertEqual(self.page("Concepts/Loops.html"), "<html><body>Loops</body></html>")
        status, out = self.put_back(line["after"], line["before"])
        self.assertEqual(status, 0, out)
        self.assertEqual(self.hub.only()["head"], line["after"])
        self.assertEqual(self.page(), "<html>two</html>")

    def test_a_file_added_by_hand_on_github_is_replaced_and_undo_has_it(self):
        for many in (False, True):  # One by one, and as one archive.
            with self.subTest(many=many), mock.patch.object(
                    github_pages, "MOST_FILES_FETCHED_ONE_BY_ONE", 0 if many else 100):
                self.hub.repositories.clear()
                self.deployed("--keep-replaced-in", str(self.kept))
                repository = self.hub.only()
                by_hand = self.hub.add_by_hand(repository, "README.md", b"mine")
                self.write("index.html", f"<html>two {many}</html>")
                line, out = self.deployed("--keep-replaced-in", str(self.kept))
                self.assertNotIn(RULES["progress"]["notKept"], out,
                                 "the website changed by hand could not be fetched from GitHub, so Undo has no copy of it")
                self.assertNotIn("README.md", self.hub.files(repository))
                self.assertRegex(line["before"], "^[0-9a-f]{40}$")
                self.assertNotEqual(line["before"], by_hand)
                status, out = self.put_back(line["before"], line["after"])
                self.assertEqual(status, 0, out)
                self.assertTrue(self.marker(out, "PLANTOIR_PUT_BACK:")["served"], out)
                self.assertEqual(self.page("README.md"), "mine")
                status, out = self.put_back(line["after"], line["before"])
                self.assertEqual(status, 0, out)
                self.assertNotIn("README.md", self.hub.files(repository))
                shutil.rmtree(self.kept)

    def test_the_same_pages_again_after_a_change_by_hand(self):
        """What a hand-changed website is read as holds a version file GitHub
        never had, so a deploy may not count on it being there."""
        self.deployed()
        self.hub.add_by_hand(self.hub.only(), "README.md", b"mine")
        self.write("README.md", "mine")
        status, out = self.run_deploy("--keep-replaced-in", str(self.kept))
        self.assertEqual(self.hub.never_sent, [], "the deploy left out a file GitHub does not have, as if it were there")
        self.assertEqual(status, 0, out)
        self.assertEqual(self.hub.only()["served"], self.marker(out, "PLANTOIR_DEPLOY_REPLACED:")["after"])

    def test_a_dropped_connection_after_the_pages_question_leaves_an_undo_done(self):
        """Everything that can stop an Undo is asked before the push, so exit
        1 always means nothing was changed."""
        line = self.two_deploys()
        self.hub.answers_first = [("/pages", urllib.error.URLError("dropped"))]
        self.assertEqual(self.put_back(line["before"], line["after"])[0], 1)
        self.assertEqual(self.hub.only()["head"], line["after"])
        real = self.hub.send
        sent = []

        def dropped_after_the_push(request, data=None, **more):
            if sent:
                raise urllib.error.URLError("dropped")
            if "git-receive-pack" in request.full_url:
                sent.append(True)
            return real(request, data, **more)
        with mock.patch.object(github_pages, "send", dropped_after_the_push):
            status, out = self.put_back(line["before"], line["after"])
        self.assertEqual(status, 0, out)
        self.assertFalse(self.marker(out, "PLANTOIR_PUT_BACK:")["served"])
        self.assertEqual(self.hub.only()["head"], line["before"])

    def test_a_website_changed_since_is_left_alone(self):
        line = self.two_deploys()
        self.write("index.html", "<html>three</html>")
        third, _ = self.deployed()
        self.hub.calls.clear()
        self.assertEqual(self.put_back(line["before"], line["after"])[0], 4)
        self.assertEqual(self.hub.only()["head"], third["after"])
        self.assertFalse(any("git-receive-pack" in call for call in self.hub.calls), "nothing is even sent")

    def test_a_kept_file_gone_or_changed_changes_nothing(self):
        line = self.two_deploys()
        kept = sorted((self.kept / "files").iterdir())[0]
        for spoil in (lambda: kept.write_bytes(b"other"), kept.unlink):
            spoil()
            status, out = self.put_back(line["before"], line["after"])
            self.assertEqual(status, 5, out)
            self.assertEqual(self.hub.only()["head"], line["after"])

    def test_no_answer_is_exit_1_and_changes_nothing(self):
        line = self.two_deploys()
        self.hub.answers_first = [("GET /user", urllib.error.URLError("offline"))]
        self.assertEqual(self.put_back(line["before"], line["after"])[0], 1)
        self.assertEqual(self.hub.only()["head"], line["after"])

    def test_github_slow_to_put_it_up_is_still_put_back(self):
        line = self.two_deploys()
        self.hub.builds_put_up = False
        status, out = self.put_back(line["before"], line["after"])
        self.assertEqual(status, 0, out)
        self.assertFalse(self.marker(out, "PLANTOIR_PUT_BACK:")["served"])

    def test_a_deploy_goes_ahead_when_the_copy_cannot_be_made(self):
        self.deployed()
        self.write("index.html", "<html>two</html>")
        self.hub.answers_first = [("/git/blobs/", urllib.error.URLError("dropped"))]
        line, out = self.deployed("--keep-replaced-in", str(self.kept))
        self.assertEqual(line["before"], "unknown")
        self.assertIn(RULES["progress"]["notKept"], out)
        self.assertEqual(self.page(), "<html>two</html>")

    def test_many_files_come_as_one_archive(self):
        for number in range(github_pages.MOST_FILES_FETCHED_ONE_BY_ONE + 5):
            self.write(f"p/{number}.html", f"<html>one {number}</html>")
        self.deployed()
        shutil.rmtree(self.public / "p")
        self.hub.calls.clear()
        line, _ = self.deployed("--keep-replaced-in", str(self.kept))
        self.assertTrue(any("/tarball/" in call for call in self.hub.calls))
        self.assertFalse(any("/git/blobs/" in call for call in self.hub.calls))
        self.assertEqual(self.put_back(line["before"], line["after"])[0], 0)
        self.assertEqual(self.page("p/3.html"), "<html>one 3</html>")

    def test_the_one_page_stands_in_and_redo_brings_the_class_back(self):
        first, _ = self.deployed("--keep-replaced-in", str(self.kept))
        one = self.temp / "one page"
        one.mkdir()
        (one / "index.html").write_text("<html>not available</html>")
        line, _ = self.deployed("--one-page", str(one), "--keep-replaced-in", str(self.kept))
        self.assertEqual(line["before"], first["after"])
        self.assertEqual(self.page(), "<html>not available</html>")
        self.assertIn("Plantoir one page", self.hub.only()["objects"][line["after"]][1].decode())
        self.assertEqual(self.put_back(first["after"], line["after"])[0], 0)
        self.assertIn("one ", self.page())

    def test_neither_makes_a_repository(self):
        one = self.temp / "one page"
        one.mkdir()
        (one / "index.html").write_text("<html></html>")
        self.assertEqual(self.run_deploy("--one-page", str(one))[0], 1)
        self.assertEqual(self.put_back("a" * 40, "b" * 40)[0], 1)
        self.assertEqual(self.hub.repositories, {})

    def test_the_flags_go_together(self):
        for flags in (["--put-back-version", "a" * 40], ["--replacing", "a" * 40],
                      ["--put-back-version", "a" * 40, "--replacing", "b" * 40]):
            self.assertEqual(self.run_deploy(*flags)[0], 2)
        with mock.patch.object(sys, "argv", ["deploy.py", "--course", "ICS3U", "--section", "1", "--keep-replaced-in", "x"]), \
                contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            deploy.main()


class TheRules(WithAFakeGitHub):
    def test_every_link_case(self):
        built = set(RULES["links"]["built"])
        for case in RULES["links"]["cases"]:
            with self.subTest(link=case["link"]):
                page = f'<html><body>\n<p title=">">x</p><a class="a" href="{case["link"]}">x</a></body></html>'
                self.assertEqual(github_pages.moved_page(page, "/" + RULES["links"]["repository"], built),
                                 page.replace(f'href="{case["link"]}"', f'href="{case["sent"]}"'))

    def test_every_case_of_deleting_the_website_after_an_undo_of_roll_over(self):
        """The apps do the deleting; the two checks are a deploy's own, so
        they are asked of recorded_repository."""
        cases = RULES["undoDeploy"]["removingTheWebsiteCases"]
        self.assertEqual({case["expect"] for case in cases}, {"delete", "notDeleted", "countsAsDeleted", "notOffered"})
        for case in cases:
            with self.subTest(case=case["name"]):
                new, kept = case["newRecord"], case["keptRecord"]
                if kept is None or kept["id"] == new["id"]:
                    self.assertEqual(case["expect"], "notOffered")
                    continue
                self.hub.login = case["tokenIsFor"]
                self.hub.repositories.clear()
                if case["github"]["status"] == 200:
                    self.hub.make(new["name"], new["owner"])["id"] = case["github"]["id"]
                try:
                    found = github_pages.recorded_repository(github_pages.GitHub(TOKEN), new)
                    said = "delete" if found else "countsAsDeleted"
                except github_pages.GitHubProblem:
                    said = "notDeleted"
                self.assertEqual(said, case["expect"])

    def test_every_address_case(self):
        for case in RULES["repository"]["addressCases"]:
            self.assertEqual(github_pages.address_of(case["owner"], case["repository"]), case["address"])

    def test_the_branch_and_the_files_beside_the_pages(self):
        self.assertEqual(github_pages.BRANCH, RULES["repository"]["branch"])
        self.assertEqual([github_pages.NO_JEKYLL_FILE, github_pages.VERSION_FILE], RULES["repository"]["alsoSent"])
        self.assertEqual(list(github_pages.OTHER_HOSTS_FILES), RULES["repository"]["neverSent"])

    def test_the_end_date_cases_follow_their_rule(self):
        link = RULES["token"]["link"]
        for case in link["cases"]:
            today = datetime.date.fromisoformat(case["today"])
            days = (datetime.date(today.year, 7, 31) - today).days
            if days < 60:
                days = (datetime.date(today.year + 1, 7, 31) - today).days
            self.assertEqual(min(days, 366), case["days"], case["today"])
        pairs = "&".join(f"{name}={value}" for name, value in link["parameters"])
        self.assertEqual(link["example"], f"{link['base']}?{pairs}".replace("{days}", str(link["cases"][0]["days"])))

        self.assertIn(["name", "Class%20websites"], link["parameters"])

    def test_the_step_for_a_token_that_ends_in_june(self):
        """Ruling 304.6. By the end date, not the month it is made in."""
        for case in RULES["token"]["link"]["cases"]:
            ends = datetime.date.fromisoformat(case["today"]) + datetime.timedelta(days=case["days"])
            self.assertEqual((str(ends), ends.month == 6), (case["ends"], case["endsInJune"]), case["today"])
        words = RULES["words"]
        self.assertEqual(words["sheetFirstStepWhenItEndsInJune"],
                         words["sheetSteps"][0].replace("after your school year", "next June"))

    def test_every_failure_has_three_parts(self):
        """Ruling 304.5: what went wrong, the likely cause, what to do."""
        failures = {key: value for key, value in RULES["failures"].items() if key != "note"}
        for key, value in failures.items():
            with self.subTest(key=key):
                lines = value["lines"] + value.get("after", [])
                self.assertEqual(len(lines), 3)
                self.assertTrue(lines[0].startswith("❌ "))
                self.assertTrue(all(re.match(r"   \S", line) for line in lines[1:]))
                self.assertNotIn("'", "".join(lines), "the ruled words have the curly apostrophe")

    def test_the_words_the_owner_approved(self):
        """Page forty-one, 5a and 8a, and page forty-three, 12a, 13a and 15a, letter for letter."""
        def said(key):
            return "\n".join(line.replace("❌ ", "").strip() for line in RULES["failures"][key]["lines"])
        self.assertEqual(RULES["progress"]["waiting"].strip(),
                         "Waiting for GitHub to put the new version up. This takes about a minute…")
        self.assertEqual(said("tokenRefused"), """GitHub did not accept your token, so nothing was deployed.
The token has probably reached its end date, or it was deleted on GitHub.
In Settings ▸ Deploying, choose Change Token… and follow the steps. Then choose Deploy again.""")
        self.assertEqual(said("tokenCannotDoThis"), """Your GitHub token is not allowed to make or change this section’s website, so nothing was deployed.
“All repositories” was probably not chosen when the token was made, or the form was filled in without Plantoir’s link.
In Settings ▸ Deploying, choose Change Token… and open GitHub’s form with the link there. Choose “All repositories”. Then choose Deploy again.""")
        self.assertEqual(said("didNotAnswer"), """GitHub did not answer, so nothing was deployed.
This computer may be offline, or GitHub may be having trouble.
Check your internet connection, then choose Deploy again.""")
        self.assertEqual(said("neverCameUp"), """GitHub has the new website, but had not put it up after {minutes} minutes.
GitHub may be having trouble. The new version may still appear by itself.
Look at the website later. If the new version is not there, choose Deploy again.""")
        shared = json.loads((REPO / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))
        self.assertEqual(shared["undo"]["wording"]["undoRollOverNewWebsiteAlsoDeleted"]["github_pages"],
                         "Its repository on GitHub will be deleted too, with anything you added to it. "
                         "Its pages may stay visible for up to 10 minutes.")

    def test_the_ten_rarer_messages(self):
        """Ruling 313.12, letter for letter."""
        ruled = {
            "tokenMissing": (
                "No GitHub token was given to this deploy, so nothing was deployed.",
                "The token has probably not been added on this computer yet, or it was removed.",
                "In Settings ▸ Deploying, choose Add Token… and follow the steps. Then choose Deploy again."),
            "anotherAccount": (
                "This section’s website belongs to the GitHub account {owner}, so nothing was deployed.",
                "Your token is for another GitHub account, {account}.",
                "Sign in to GitHub as {owner}. In Settings ▸ Deploying, choose Change Token… and follow the steps. Then choose Deploy again."),
            "fileTooLarge": (
                "Some files are too large for GitHub Pages, so nothing was deployed.",
                "GitHub refuses any single file bigger than 100 MB. These are bigger:",
                "Make each one smaller, or take it out of the course. Then choose Deploy again."),
            "websiteTooLarge": (
                "This website is too large for GitHub Pages, so nothing was deployed.",
                "It is {size}, probably because of large files such as videos. GitHub allows 1 GB for each website.",
                "Make the largest files smaller, or take them out of the course. Then choose Deploy again."),
            "tooManyRequests": (
                "GitHub is refusing more requests for now, so nothing was deployed.",
                "This usually means that many deploys were made close together.",
                "Wait an hour, then choose Deploy again."),
            "didNotTakeIt": (
                "GitHub did not take the website, so nothing was deployed.",
                "GitHub may be having trouble. The reason it gave is in the details.",
                "Choose Deploy again. If it happens again, choose Report a Problem… from the Help menu."),
            "changedMeanwhile": (
                "This section’s website was changed while this deploy was running, so nothing was deployed.",
                "Another deploy of this section, perhaps from another computer, probably finished first.",
                "Choose Deploy again to put this version up instead."),
            "couldNotPutItUp": (
                "GitHub has the new website but could not put it up.",
                "GitHub may be having trouble. The website still shows what it showed before.",
                "Wait a few minutes, then choose Deploy again."),
            "sentButNotUp": (
                "This section’s files are on GitHub, but the website could not be put up.",
                "GitHub may not have answered, or your token may not be allowed to do this.",
                "Choose Deploy again. If it happens again, go to Settings ▸ Deploying, choose Change Token… and follow the steps."),
            "keptCopyGone": (
                "The earlier website Plantoir kept on this computer is no longer whole, so nothing was changed.",
                "Some of its files were probably deleted or changed outside Plantoir.",
                "Change the section’s pages to what you want students to see, then choose Deploy."),
        }
        self.assertEqual(len(ruled), 10)
        for key, words in ruled.items():
            with self.subTest(key=key):
                failure = RULES["failures"][key]
                lines = failure["lines"] + failure.get("after", [])
                self.assertEqual(tuple(line.replace("❌ ", "").strip() for line in lines), words)

    def test_the_token_sheet_says_why_all_repositories(self):
        """Ruling 314, in both contract files and in both launchers' steps."""
        step = ("Under “Repository access”, choose “All repositories”. Plantoir makes a new repository for each section, "
                "and GitHub lets a token make repositories only with this choice.")
        self.assertEqual(RULES["words"]["sheetSteps"][1], step)
        asked = json.loads((REPO / "contracts" / "app-rules.json").read_text(encoding="utf-8"))["credentialRequests"]["requests"]
        sheets = [request for request in asked if request["name"] == "githubToken"]
        self.assertEqual([request["steps"] for request in sheets], [RULES["words"]["sheetSteps"]])
        on_windows = (REPO / "deploy.ps1").read_text(encoding="utf-8-sig")
        for name, mark in (("open", "“"), ("close", "”"), ("apostrophe", "’")):
            on_windows = on_windows.replace("${" + name + "}", mark)
        launchers = {"deploy.sh": (REPO / "deploy.sh").read_text(encoding="utf-8"), "deploy.ps1": on_windows}
        for name, launcher in launchers.items():
            with self.subTest(launcher=name):
                self.assertTrue("2. " + step in " ".join(launcher.split()), "its second step is not the sheet's")

    def test_every_case_of_the_name_filled_in(self):
        for case in RULES["nameTaken"]["cases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(deploy.another_repository_name(case["tried"]), case["suggested"])
                self.assertLessEqual(len(case["suggested"]), 58)
        self.assertEqual(max(len(case["suggested"]) for case in RULES["nameTaken"]["cases"]), 58)

    def test_the_website_build_is_given_no_token(self):
        """None of the three services' tokens, whichever way it is started;
        everything else the build may read is still there."""
        tokens = ("GITHUB_PAGES_TOKEN", "NETLIFY_AUTH_TOKEN", "CLOUDFLARE_API_TOKEN")
        given = {**{name: "made-up-" + name.lower() for name in tokens}, "PLANTOIR_BUILD_ROOT": "kept"}
        for address in ("quill.github.io/ics3u-s1", ""):
            with self.subTest(address=address), mock.patch.dict(os.environ, given), \
                    mock.patch.object(deploy.subprocess, "run") as run, contextlib.redirect_stdout(io.StringIO()):
                deploy.rebuild_for_production("ICS3U", "1", "mac", address)
                build = run.call_args.kwargs["env"]
                self.assertEqual(set(tokens) & set(build), set())
                self.assertFalse([value for value in build.values() if "made-up-" in value])
                self.assertEqual(build["PLANTOIR_BUILD_ROOT"], "kept")
                self.assertEqual({name: os.environ[name] for name in given}, given, "deploy.py keeps its own")

    def test_a_problem_report_never_holds_a_github_token(self):
        """The apps do the removing, by this pattern; its cases are run by
        their own tests. Here: the pattern does what the cases say."""
        section = json.loads((REPO / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))["problemReportRedaction"]
        order = section["ruleOrder"]["order"]
        self.assertEqual(order[order.index("netlifyToken") + 1], "githubToken")
        pattern = re.compile(section["githubToken"]["pattern"])
        cases = [case for case in section["cases"] if "github_pat_" in case["input"]]
        self.assertEqual([case["expect"] for case in cases],
                         ["using [removed: token]", "argument '[removed: token]' is not valid"])
        for case in cases:
            self.assertEqual(pattern.sub(section["placeholders"]["token"], case["input"]), case["expect"])
        for start in ("github_pat_", "ghp_", "gho_", "ghu_", "ghs_", "ghr_"):
            self.assertEqual(pattern.sub("gone", f"({start}madeUpValue123)"), "(gone)")
        for kept in ("github_pages", "GITHUB_PAGES_TOKEN", "github_pat_short", "scripts/github_pages.py"):
            self.assertEqual(pattern.sub("gone", kept), kept)

    def test_the_ten_minutes_cases_follow_their_rule(self):
        for case in RULES["tenMinutesCases"]:
            line = json.loads(case["line"].split(": ", 1)[1])
            self.assertEqual(line["destination"] == "github_pages" and line["before"] is not None, case["shown"])

    def test_the_public_files_sentence_is_one_sentence_everywhere(self):
        words = RULES["words"]
        app = json.loads((REPO / "contracts" / "app-rules.json").read_text(encoding="utf-8"))["publishingDestinations"]
        self.assertEqual(words["caption"], "Free. " + words["publicFiles"])
        self.assertIn(words["publicFiles"], words["sheetExplanation"])
        self.assertEqual(app["sentences"]["githubPagesCaption"], words["caption"])
        self.assertEqual(app["pickerOrder"], ["cloudflare_pages", "netlify", "github_pages", "local_folder"])

    def test_every_problem_raised_has_its_words(self):
        source = ((REPO / "scripts" / "github_pages.py").read_text(encoding="utf-8")
                  + (REPO / "scripts" / "deploy.py").read_text(encoding="utf-8"))
        raised = set(re.findall(r'GitHubProblem\(\s*"(\w+)"', source))
        self.assertEqual(raised, set(RULES["failures"]) - {"note", "fileTooLarge"})

    @unittest.skipUnless(shutil.which("git"), "git is not on this computer")
    def test_git_itself_reads_the_pack(self):
        """Names git sorts differently from Python (a folder beside a file
        whose name starts the same), a large file and an accent."""
        contents = {"a.html": b"1", "a/b.html": b"2", "a-c.html": b"3", "é/x y.html": b"4", "big.bin": bytes(3_000_000)}
        files, sources = {}, {}
        for path, data in contents.items():
            files[path] = github_pages.git_id("blob", data)
            sources[files[path]] = data
        version = github_pages.Version(files, 1_800_000_000)
        sent = {}

        def send(request, data=None, **_):
            sent["body"] = data.read()
            return github_pages.Answer(200, {}, b"000eunpack ok\n0019ok refs/heads/site\n0000")
        with mock.patch.object(github_pages, "send", send):
            github_pages.replace_website(github_pages.GitHub(TOKEN), "q/r", version, sources, None, set())
        store = self.temp / "store.git"
        git = ["git", "--git-dir", str(store)]
        subprocess.run(["git", "init", "-q", "--bare", str(store)], check=True)
        taken = subprocess.run(git + ["index-pack", "--stdin", "--strict"],
                               input=sent["body"][sent["body"].index(b"PACK"):], capture_output=True)
        self.assertEqual(taken.returncode, 0, "git refuses the pack: " + taken.stderr.decode("utf-8", "replace"))
        subprocess.run(git + ["update-ref", "refs/heads/site", version.identity], check=True)
        subprocess.run(git + ["fsck", "--strict", "--full"], check=True, capture_output=True)
        # git writes names in UTF-8 on every computer; Windows would read them as something else.
        listed = subprocess.run(git + ["-c", "core.quotePath=false", "ls-tree", "-r", "--name-only", "site"],
                                check=True, capture_output=True, encoding="utf-8").stdout.split("\n")
        self.assertEqual(set(listed) - {""}, set(contents))


class TheOneDoor(unittest.TestCase):
    """github_pages.send itself, between two servers on this computer."""

    def test_the_token_does_not_follow_a_redirect_to_another_host(self):
        heard = {}

        def server(name, answer):
            class Handler(http.server.BaseHTTPRequestHandler):
                def do_GET(self):
                    heard[name + self.path] = self.headers.get("Authorization")
                    status, where = answer(self.path)
                    self.send_response(status)
                    if where:
                        self.send_header("Location", where)
                    self.send_header("Content-Length", "0")
                    self.end_headers()

                def log_message(self, *_):
                    pass
            made = http.server.HTTPServer(("127.0.0.1", 0), Handler)
            self.addCleanup(made.server_close)
            self.addCleanup(made.shutdown)
            threading.Thread(target=made.serve_forever, daemon=True).start()
            return f"http://127.0.0.1:{made.server_port}"
        other = server("other", lambda path: (200, None))
        first = server("first", lambda path: {"/away": (302, other + "/there"), "/home": (302, "/here")}.get(path, (200, None)))
        with mock.patch.object(github_pages, "API", first):
            for path in ("/away", "/home"):
                self.assertEqual(github_pages.GitHub(TOKEN).ask("GET", path).status, 200)
        signed_in = f"Bearer {TOKEN}"
        self.assertEqual(heard, {"first/away": signed_in, "other/there": None,
                                 "first/home": signed_in, "first/here": signed_in})


@unittest.skipUnless(launcher_harness.ON_A_MAC and shutil.which("bash"), "deploy.sh runs only on a Mac")
class TheLauncher(unittest.TestCase):
    """deploy.sh's own part, with its token store and curl stood in for."""

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = tokens_harness.AWorkingFolder(temp.name, stop_before_the_builder=True)
        built = self.folder.folder / "courses" / "MPM2D" / ".merged_output" / "section3" / "public"
        built.mkdir(parents=True)
        (built / "index.html").write_text("<html></html>")
        (built.parent / ".built-with-toolchain").write_text("unused:tag\n")

    def run_launcher(self, *more, given=""):
        return self.folder.run(["MPM2D", "3", "--image", "unused:tag", "--target", "github", *more], given)

    def ready(self):
        self.folder.save("github", tokens_harness.GOOD_TOKEN)
        self.folder.answer({"githubUser": {"status": 200, "body": '{"login": "Quill"}'}})

    def test_the_link_in_the_steps_is_the_contracts(self):
        function = "".join(tokens_harness._cut_from_deploy_sh(f"github_token_{part}") for part in ("days", "link", "ends"))
        for case in RULES["token"]["link"]["cases"]:
            said = subprocess.run(["/bin/bash", "-c", function + f'\ngithub_token_link {case["today"]}'],
                                  capture_output=True, text=True, check=True).stdout.strip()
            wanted = RULES["token"]["link"]["example"].replace("expires_in=215", f'expires_in={case["days"]}')
            self.assertEqual(said, wanted, case["today"])
            ends = subprocess.run(["/bin/bash", "-c", function + f'\ngithub_token_ends {case["today"]}'],
                                  capture_output=True, text=True, check=True).stdout.strip()
            self.assertEqual(ends, "next June" if case["endsInJune"] else "after your school year", case["today"])

    def test_the_steps_say_the_sheets_sentences(self):
        code, out, err = self.run_launcher("--non-interactive")
        self.assertEqual(code, 3, out + err)
        printed = " ".join(out.split())
        self.assertRegex(printed, "already filled in, with an end date (after your school year|next June)[.] After that date, "
                                  "deploys stop until you make a new token[.]")
        for sentence in RULES["words"]["sheetExplanation"] + [RULES["words"]["sheetTitle"]] + RULES["words"]["sheetSteps"][1:4]:
            self.assertIn(sentence, printed)

    def test_a_pasted_token_is_saved_only_when_github_accepts_it(self):
        self.folder.answer({"githubUser": {"status": 200, "body": '{"login": "Quill"}'}})
        code, out, err = self.run_launcher(given=tokens_harness.GOOD_TOKEN + "\n")
        self.assertIn("REACHED-THE-WEBSITE-BUILDER", out, err)
        self.assertEqual(self.folder.store("github"), tokens_harness.GOOD_TOKEN)
        self.assertNotIn(tokens_harness.GOOD_TOKEN, out + err + self.folder.arguments_given_to_curl())
        self.folder.save("github", "")
        code, out, err = self.run_launcher(given="github_pat_another\n")
        self.assertEqual(code, 1, out + err)
        self.assertIn("❌ GitHub did not accept that token. Nothing was saved.", out)
        self.assertEqual(self.folder.store("github"), "")

    def test_the_kept_website_must_be_where_the_website_builder_can_see_it(self):
        self.ready()
        code, out, err = self.run_launcher("--keep-replaced-in", str(self.folder.folder / "elsewhere"))
        self.assertEqual(code, 1, out + err)
        self.assertIn("takes a folder inside courses", out)
        code, out, err = self.run_launcher("--keep-replaced-in", str(self.folder.folder / "courses" / "_backups" / "one"))
        self.assertIn("REACHED-THE-WEBSITE-BUILDER", out, err)

    def test_the_launcher_answers_to_each_flag_the_contract_gives(self):
        """Read as the Mac's own test reads it: the word, then a bracket."""
        rules = json.loads((REPO / "contracts" / "app-rules.json").read_text(encoding="utf-8"))
        launcher = (REPO / "deploy.sh").read_text(encoding="utf-8")
        for entry in rules["launcherFlags"]["deployExtras"]:
            self.assertIn(entry["flag"].split(" ")[0] + ")", launcher)

    def test_an_undo_needs_all_three_and_github(self):
        self.ready()
        versions = ["--put-back-version", "a" * 40, "--replacing", "b" * 40]
        kept = ["--keep-replaced-in", str(self.folder.folder / "courses" / "_backups" / "one")]
        for flags in (versions, versions[:2] + kept, versions[2:] + kept, ["--put-back-version", "short"],
                      versions + kept + ["--target", "netlify"]):
            code, out, err = self.run_launcher(*flags)
            self.assertEqual(code, 1, out + err)
            self.assertNotIn("REACHED-THE-WEBSITE-BUILDER", out)

    def test_an_undo_needs_no_built_site(self):
        self.ready()
        shutil.rmtree(self.folder.folder / "courses" / "MPM2D" / ".merged_output")
        code, out, err = self.run_launcher("--put-back-version", "a" * 40, "--replacing", "b" * 40, "--keep-replaced-in",
                                           str(self.folder.folder / "courses" / "_backups" / "one"))
        self.assertIn("REACHED-THE-WEBSITE-BUILDER", out, err)

    def test_reset_token_clears_githubs_alone(self):
        self.ready()
        self.folder.save("netlify", "n")
        code, out, err = self.run_launcher("--reset-token")
        self.assertEqual(code, 0, out + err)
        self.assertIsNone(self.folder.store("github"))
        self.assertEqual(self.folder.store("netlify"), "n")


if __name__ == "__main__":
    unittest.main()
