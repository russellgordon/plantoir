"""
GitHub Pages, the third place a class website can be deployed (#669).

The rules both apps share are contracts/shared-rules.json -> githubPages; why,
what was measured and what was rejected are in documentation/07-deployment.md
-> "GitHub Pages (#669)". This module is the whole of what Plantoir says to
GitHub; deploy.py decides when.

One repository a section, made by Plantoir at the first deploy. Each deploy
REPLACES what is on GitHub with one fresh copy: a commit with no parent, put in
place of the branch, so the repository never grows a history (Russell,
2026-11-13).

The push is written here, in Python, rather than with git: the Windows app
carries no git, and one body on both computers is one thing to prove. It is
small because it is always the same push. A pack is a header, each object
compressed on its own, and a checksum; the branch is changed by one line that
names the version it replaces, so GitHub itself refuses when somebody else has
changed the website since it was read. Files GitHub already holds, by git's own
fingerprint of their contents, are not sent again.

The token travels only in a request's Authorization header. It is in no line
printed, no file and no exception's words.
"""
from __future__ import annotations

import base64
import datetime as dt
import hashlib
import html
import http.client
import json
import os
import re
import shutil
import struct
import tarfile
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
import zlib
from pathlib import Path

import contracts
import https_trust
import netlify_paths

API = "https://api.github.com"
GIT = "https://github.com"
API_VERSION = "2022-11-28"

#: The branch the website is served from. Not `gh-pages`, which GitHub turns
#: into a website by itself: turning it on here is one call whose answer can be
#: read (measured 2026-12-28).
BRANCH = "site"

NO_COMMIT = "0" * 40

#: Who made each version, as GitHub shows it to anyone. Never the teacher.
AUTHOR = "Plantoir <noreply@plantoir.app>"
MESSAGE = "Class website"

#: Served beside the pages: names the version, so that a deploy can see the
#: new one arrive. `.nojekyll` makes GitHub serve names starting with _ or .
VERSION_FILE = ".plantoir-version"
NO_JEKYLL_FILE = ".nojekyll"

#: Another host's own instructions, which GitHub would serve as ordinary files.
OTHER_HOSTS_FILES = ("_headers", "_redirects")

#: More changed files than this are fetched as one archive, not one by one.
MOST_FILES_FETCHED_ONE_BY_ONE = 100


def rules() -> dict:
    return contracts.section("shared-rules.json", "githubPages")


class GitHubProblem(RuntimeError):
    """A deploy that could not be done. `key` is a key of the contract's
    githubPages.failures; `facts` fill its lines; `details` is GitHub's own
    answer, shown as Details."""

    def __init__(self, key: str, details: str = "", **facts):
        super().__init__(f"{key}: {details}" if details else key)
        self.key = key
        self.details = details
        self.facts = facts


def failure_lines(problem: GitHubProblem) -> list[str]:
    lines = []
    for line in rules()["failures"][problem.key]["lines"]:
        for name, value in problem.facts.items():
            line = line.replace("{" + name + "}", str(value))
        lines.append(line)
    return lines


# ---------- Asking GitHub ----------

class Answer:
    def __init__(self, status: int, headers, body: bytes):
        self.status = status
        self.headers = headers
        self.body = body

    def _parsed(self):
        return json.loads(self.body.decode("utf-8")) if self.body else {}

    def json(self):
        try:
            return self._parsed()
        except ValueError as error:
            # A network's own sign-in page, say, which answers 200.
            raise GitHubProblem("didNotAnswer", f"HTTP {self.status}, not GitHub's own answer") from error

    def words(self) -> str:
        """GitHub's own words for a refusal."""
        try:
            data = self._parsed()
            said = [str(data.get("message") or "")]
            for error in data.get("errors") or []:
                if isinstance(error, dict):
                    said.append(str(error.get("message") or ""))
                else:
                    said.append(str(error))
            joined = "; ".join(piece for piece in said if piece)
        except (ValueError, AttributeError):
            joined = self.body.decode("utf-8", errors="replace").strip()[:300]
        return f"HTTP {self.status}: {joined}"


class _TheTokenStaysHome(urllib.request.HTTPRedirectHandler):
    """Follows a redirect, without the token when it leads to another host.
    An archive is handed on so, and a public repository's needs none."""

    def redirect_request(self, req, fp, code, msg, headers, newurl):
        following = super().redirect_request(req, fp, code, msg, headers, newurl)
        if following is not None:
            here = urllib.parse.urlsplit(req.full_url)
            there = urllib.parse.urlsplit(following.full_url)
            if (here.scheme, here.netloc) != (there.scheme, there.netloc):
                following.remove_header("Authorization")
        return following


def send(request, data=None, *, timeout, into=None) -> Answer:
    """The one door to the network; the tests stand a made-up GitHub here.
    A good answer goes into the open file `into`, when one is given."""
    try:
        with https_trust.opener(_TheTokenStaysHome()).open(request, data=data, timeout=timeout) as response:
            if into is not None:
                shutil.copyfileobj(response, into)
                return Answer(response.status, response.headers, b"")
            return Answer(response.status, response.headers, response.read())
    except urllib.error.HTTPError as error:
        return Answer(error.code, error.headers, error.read())


def is_a_rate_limit(answer: Answer) -> bool:
    """GitHub's two limits both answer 403 or 429, so the status alone does
    not tell one from a token without the permission."""
    if answer.status == 429:
        return True
    if answer.status != 403:
        return False
    if answer.headers.get("Retry-After") or answer.headers.get("X-RateLimit-Remaining") == "0":
        return True
    return "rate limit" in answer.words().lower()


class GitHub:
    """Calls to GitHub with one token."""

    def __init__(self, token: str):
        self._token = token

    def ask(self, method: str, path: str, payload: dict | None = None, *,
            accept: str = "application/vnd.github+json", timeout: float = 60,
            allowed: tuple = (), into=None) -> Answer:
        """One API call. A status in `allowed` is the caller's to read; any
        other refusal is raised as the problem it is."""
        body = None
        request = urllib.request.Request(API + path, method=method)
        request.add_header("Accept", accept)
        request.add_header("Authorization", f"Bearer {self._token}")
        request.add_header("X-GitHub-Api-Version", API_VERSION)
        request.add_header("User-Agent", "Plantoir")
        if payload is not None:
            body = json.dumps(payload).encode("utf-8")
            request.add_header("Content-Type", "application/json")
        answer = self._send(request, body, timeout, into)
        if answer.status < 300 or answer.status in allowed:
            return answer
        raise self.problem(answer)

    def push(self, repository: str, body, length: int, timeout: float) -> Answer:
        request = urllib.request.Request(f"{GIT}/{repository}.git/git-receive-pack", method="POST")
        sign_in = base64.b64encode(f"x-access-token:{self._token}".encode("utf-8")).decode("ascii")
        request.add_header("Authorization", f"Basic {sign_in}")
        request.add_header("Content-Type", "application/x-git-receive-pack-request")
        request.add_header("Accept", "application/x-git-receive-pack-result")
        request.add_header("Content-Length", str(length))
        request.add_header("User-Agent", "git/2.40 (Plantoir)")
        return self._send(request, body, timeout)

    def _send(self, request, body, timeout, into=None) -> Answer:
        try:
            return send(request, body, timeout=timeout, into=into)
        except (OSError, http.client.HTTPException) as error:
            # URLError, a timeout, a dropped connection and a certificate
            # refused are all OSErrors.
            raise GitHubProblem("didNotAnswer", str(error)) from error
        except ValueError:
            # Its words can hold the header they refuse, so the token.
            raise GitHubProblem("didNotAnswer", "the request could not be made") from None

    @staticmethod
    def problem(answer: Answer) -> GitHubProblem:
        if answer.status == 401:
            return GitHubProblem("tokenRefused", answer.words())
        if is_a_rate_limit(answer):
            return GitHubProblem("tooManyRequests", answer.words())
        if answer.status in (403, 404):
            return GitHubProblem("tokenCannotDoThis", answer.words())
        return GitHubProblem("didNotAnswer", answer.words())


# ---------- The section's repository ----------

def record_path(course_dir: Path, section) -> Path:
    return Path(course_dir) / ".github_sites" / f"section{section}.json"


def load_record(course_dir: Path, section) -> dict | None:
    """What Plantoir remembers of the repository it made for this section, or
    None. Only a repository named here is ever changed."""
    try:
        record = json.loads(record_path(course_dir, section).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    if isinstance(record, dict) and record.get("id") and record.get("name") and record.get("owner"):
        return record
    return None


def save_record(course_dir: Path, section, record: dict) -> None:
    path = record_path(course_dir, section)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    try:
        os.chmod(path, 0o600)
    except OSError:
        pass


def address_of(owner: str, name: str) -> str:
    """`<account>.github.io/<repository>`, with no https:// and no last slash."""
    return f"{owner.lower()}.github.io/{name}"


def record_of(repository: dict) -> dict:
    owner = repository["owner"]["login"]
    name = repository["name"]
    return {"name": name, "owner": owner, "id": repository["id"], "address": address_of(owner, name)}


def make_repository(github: GitHub, name: str) -> dict:
    """A new, empty, public repository in the teacher's own account. A name
    that is taken is never gone on with: Plantoir did not make what is there."""
    answer = github.ask("POST", "/user/repos", {
        "name": name, "private": False, "auto_init": False,
        "has_issues": False, "has_wiki": False, "has_projects": False,
    }, allowed=(422,))
    if answer.status == 422:
        if "already exists" in answer.words().lower():
            raise GitHubProblem("nameTaken", answer.words(), repository=name)
        raise GitHubProblem("didNotAnswer", answer.words())
    return record_of(answer.json())


def recorded_repository(github: GitHub, record: dict) -> dict | None:
    """The recorded repository as GitHub has it now, or None when it is gone
    from this account. The number GitHub gave it is what tells it from another
    of the same name."""
    signed_in_as = str(github.ask("GET", "/user").json().get("login") or "")
    if signed_in_as.lower() != str(record["owner"]).lower():
        raise GitHubProblem("anotherAccount", "", owner=record["owner"], account=signed_in_as)
    answer = github.ask("GET", f"/repos/{record['owner']}/{record['name']}", allowed=(404,))
    if answer.status == 404:
        return None
    found = answer.json()
    if found.get("id") != record["id"]:
        raise GitHubProblem("nameTaken", "", repository=record["name"])
    return record_of(found)


def live_version(github: GitHub, repository: str) -> str | None:
    """The version on GitHub now (its commit), or None when there is none."""
    answer = github.ask("GET", f"/repos/{repository}/git/ref/heads/{BRANCH}", allowed=(404, 409))
    if answer.status != 200:
        return None  # 409: GitHub's answer for a repository with nothing in it.
    return answer.json()["object"]["sha"]


# ---------- Git's own objects ----------

def git_id(kind: str, data: bytes) -> str:
    return hashlib.sha1(f"{kind} {len(data)}\0".encode("ascii") + data).hexdigest()


def git_id_of_file(path: Path) -> str:
    fingerprint = hashlib.sha1(f"blob {path.stat().st_size}\0".encode("ascii"))
    with path.open("rb") as handle:
        while True:
            piece = handle.read(1024 * 1024)
            if not piece:
                return fingerprint.hexdigest()
            fingerprint.update(piece)


def folders_of(files: dict) -> tuple[str, dict]:
    """(the top folder's id, {id: data}) for {path: file id}."""
    made: dict[str, bytes] = {}

    def folder(entries: dict) -> str:
        rows = []
        for name, value in entries.items():
            if isinstance(value, dict):
                rows.append((name.encode("utf-8") + b"/", b"40000 " + name.encode("utf-8"), folder(value)))
            else:
                rows.append((name.encode("utf-8"), b"100644 " + name.encode("utf-8"), value))
        rows.sort()  # Git's order: a folder sorts as if its name ended in /.
        data = b""
        for _, label, identity in rows:
            data += label + b"\0" + bytes.fromhex(identity)
        identity = git_id("tree", data)
        made[identity] = data
        return identity

    top: dict = {}
    for path, identity in files.items():
        place = top
        pieces = path.split("/")
        for piece in pieces[:-1]:
            place = place.setdefault(piece, {})
        place[pieces[-1]] = identity
    return folder(top), made


def commit_data(tree: str, seconds: int, message: str) -> bytes:
    """A commit with no parent: one fresh copy. Made of nothing but what is
    given, so a version sent again is the same version, by the same name."""
    who = f"{AUTHOR} {seconds} +0000"
    return f"tree {tree}\nauthor {who}\ncommitter {who}\n\n{message}\n".encode("utf-8")


class Version:
    """One whole website as GitHub is sent it."""

    def __init__(self, files: dict, seconds: int, message: str = MESSAGE):
        self.files = files
        self.seconds = seconds
        self.message = message
        #: {id: bytes} of files in it that GitHub has never held.
        self.added_here: dict[str, bytes] = {}
        tree, self.folders = folders_of(files)
        self.data = commit_data(tree, seconds, message)
        self.identity = git_id("commit", self.data)

    def as_kept(self) -> dict:
        return {"version": self.identity, "seconds": self.seconds, "message": self.message, "files": self.files}


_PACK_KINDS = {"commit": 1, "tree": 2, "blob": 3}


def _pack_object_header(kind: str, size: int) -> bytes:
    first = (_PACK_KINDS[kind] << 4) | (size & 0x0F)
    size >>= 4
    header = bytearray()
    while size:
        header.append(first | 0x80)
        first = size & 0x7F
        size >>= 7
    header.append(first)
    return bytes(header)


def write_pack(handle, objects) -> None:
    """`objects`: a list of (kind, size, a function giving its pieces)."""
    fingerprint = hashlib.sha1()

    def out(data: bytes) -> None:
        fingerprint.update(data)
        handle.write(data)

    out(b"PACK" + struct.pack(">II", 2, len(objects)))
    for kind, size, pieces in objects:
        out(_pack_object_header(kind, size))
        packer = zlib.compressobj()
        for piece in pieces():
            out(packer.compress(piece))
        out(packer.flush())
    handle.write(fingerprint.digest())


def _pieces_of(source):
    """A function giving the bytes of `source`, bytes or a file, in pieces."""
    if isinstance(source, bytes):
        return lambda: iter((source,))

    def read():
        with Path(source).open("rb") as handle:
            while True:
                piece = handle.read(1024 * 1024)
                if not piece:
                    return
                yield piece
    return read


def _size_of(source) -> int:
    return len(source) if isinstance(source, bytes) else Path(source).stat().st_size


def replace_website(github: GitHub, repository: str, version: Version, sources: dict,
                    replacing: str | None, already_there: set) -> None:
    """Put `version` in place of `replacing`, or of nothing. `sources` gives
    each file's bytes, or the file holding them, by its id. GitHub makes the
    change only while the website still shows `replacing`."""
    if version.identity == replacing:
        return
    objects = [("commit", len(version.data), _pieces_of(version.data))]
    for data in version.folders.values():
        objects.append(("tree", len(data), _pieces_of(data)))
    for identity in sorted(set(version.files.values()) - already_there):
        source = sources[identity]
        objects.append(("blob", _size_of(source), _pieces_of(source)))
    line = f"{replacing or NO_COMMIT} {version.identity} refs/heads/{BRANCH}\0 report-status agent=plantoir".encode("ascii")
    with tempfile.TemporaryFile() as handle:
        handle.write(f"{len(line) + 4:04x}".encode("ascii") + line + b"0000")
        write_pack(handle, objects)
        length = handle.tell()
        handle.seek(0)
        # Time to send it on a slow connection, 100 KB a second, and never
        # less than two minutes for GitHub to take it in.
        answer = github.push(repository, handle, length, timeout=120 + length / 100_000)
    if answer.status != 200:
        raise github.problem(answer)
    report = answer.body.decode("utf-8", errors="replace")
    if f"ok refs/heads/{BRANCH}" in report and "unpack ok" in report:
        return
    # Each line of the report starts with its length, and 0000 ends it.
    said = " ".join(re.sub(r"(^|\n)[0-9a-f]{4}", " ", report).split()).removesuffix(" 0000")
    refused = re.search(rf"ng refs/heads/{BRANCH} ?(.*)", said)
    reason = refused.group(1) if refused else said
    if re.search(r"fetch first|stale info|cannot lock ref|is at [0-9a-f]{40}|failed to update ref", reason):
        raise GitHubProblem("changedMeanwhile", reason)
    raise GitHubProblem("didNotTakeIt", reason)


# ---------- What a built site sends ----------

def _names_a_built_file(path: str, built: set) -> bool:
    path = urllib.parse.unquote(path).strip("/")
    if path == "":
        return "index.html" in built
    return path in built or f"{path}.html" in built or f"{path}/index.html" in built


def moved_link(raw: str, folder: str, built: set) -> str:
    """The raw text of one link, for a website served from `folder`
    (`/<repository>`) rather than the top of its address. Only a link typed
    from the top (`/Curriculum/...`) that names something in THIS website is
    moved; anything else comes back exactly as it went in."""
    decoded = html.unescape(raw).strip()
    if not decoded.startswith("/") or decoded.startswith("//"):
        return raw
    path = re.split(r"[?#]", decoded, maxsplit=1)[0]
    if path == folder or path.startswith(folder + "/"):
        return raw
    if not _names_a_built_file(path, built):
        return raw
    leading = len(raw) - len(raw.lstrip())
    return raw[:leading] + folder + raw[leading:]


_LINKED_FROM = ("href", "src", "poster", "data")


def moved_page(text: str, folder: str, built: set) -> str:
    """A page with its links typed from the top moved into `folder`. Only the
    characters of those links change (netlify_paths reads the tags)."""
    parser = netlify_paths._StartTags()
    try:
        parser.feed(text)
        parser.close()
    except Exception:
        return text
    starts = netlify_paths._offsets_of_lines(text)
    edits = []
    for (line, column), raw_tag, _, _ in parser.tags:
        offset = starts[line - 1] + column
        if not raw_tag or text[offset:offset + len(raw_tag)] != raw_tag:
            continue
        for name, start, end in netlify_paths._value_spans(raw_tag):
            if name not in _LINKED_FROM:
                continue
            moved = moved_link(raw_tag[start:end], folder, built)
            if moved != raw_tag[start:end]:
                edits.append((offset + start, offset + end, moved))
    pieces = []
    position = 0
    for start, end, moved in edits:
        pieces.append(text[position:start])
        pieces.append(moved)
        position = end
    pieces.append(text[position:])
    return "".join(pieces)


def files_to_send(public_dir: Path, built_files, repository_name: str) -> tuple[dict, dict]:
    """({path: id}, {id: bytes or file}) of a built site as GitHub is sent it.
    The site on the disk is never written, so a folder or another service in
    the same deploy gets the build's own bytes."""
    paths = {}
    for file in built_files:
        relative = file.relative_to(public_dir).as_posix()
        if relative not in OTHER_HOSTS_FILES:
            paths[relative] = file
    built = set(paths)
    folder = f"/{repository_name}"
    files: dict[str, str] = {}
    sources: dict = {}
    for relative, file in paths.items():
        source = file
        if relative.lower().endswith((".html", ".htm")):
            data = file.read_bytes()
            try:
                text = data.decode("utf-8")
                moved = moved_page(text, folder, built)
                if moved != text:
                    source = moved.encode("utf-8")
            except UnicodeDecodeError:
                pass
        identity = git_id("blob", source) if isinstance(source, bytes) else git_id_of_file(file)
        files[relative] = identity
        sources[identity] = source

    add_the_two_beside_the_pages(files, sources)
    return files, sources


def add_the_two_beside_the_pages(files: dict, sources: dict) -> None:
    """`.nojekyll`, and the version file, which names all the others."""
    def add(relative: str, data: bytes) -> None:
        identity = git_id("blob", data)
        files[relative] = identity
        sources[identity] = data

    files.pop(VERSION_FILE, None)
    add(NO_JEKYLL_FILE, b"")
    add(VERSION_FILE, folders_of(files)[0].encode("ascii") + b"\n")


def too_large(public_dir: Path, built_files) -> tuple[list, int]:
    """([(path, size)] over GitHub's limit for one file, largest first; the
    whole website's size). Looked at before anything is sent: one such file
    stops the whole deploy (measured)."""
    limit = rules()["limits"]["largestFile"]["bytes"]
    found = []
    total = 0
    for file in built_files:
        size = file.stat().st_size
        total += size
        if size > limit:
            found.append((file.relative_to(public_dir).as_posix(), size))
    found.sort(key=lambda pair: pair[1], reverse=True)
    return found, total


# ---------- Keeping the website a deploy replaces, for Undo Deploy ----------
#
# The app gives a folder of its own (--keep-replaced-in). In it:
#   <version>.json   the whole list of a version's files, by path and id
#   files/<id>       the bytes of each of those GitHub will no longer have
# Named by content, so an Undo and a Redo of one step share the folder.

def read_version(github: GitHub, repository: str, identity: str) -> Version:
    """A version now on GitHub, as a Version that can be sent again. One made
    by hand on GitHub (a file added there) cannot be made again by the same
    number, so it comes back as Plantoir's own version of the same files, with
    a version file of its own: the one there still names the deploy before the
    change, and an Undo would wait for a name that never comes (seen live,
    2026-12-28)."""
    commit = github.ask("GET", f"/repos/{repository}/git/commits/{identity}").json()
    listing = github.ask("GET", f"/repos/{repository}/git/trees/{commit['tree']['sha']}?recursive=1").json()
    if listing.get("truncated"):
        raise GitHubProblem("didNotAnswer", "the list of files was cut short")
    files = {}
    for entry in listing["tree"]:
        if entry["type"] == "blob":
            files[entry["path"]] = entry["sha"]
    moment = dt.datetime.strptime(commit["committer"]["date"], "%Y-%m-%dT%H:%M:%SZ")
    seconds = int(moment.replace(tzinfo=dt.timezone.utc).timestamp())
    version = Version(files, seconds, commit["message"].rstrip("\n"))
    if version.identity == identity:
        return version
    on_github = set(files.values())
    added = {}
    add_the_two_beside_the_pages(files, added)
    version = Version(files, seconds)
    for file_id, data in added.items():
        if file_id not in on_github:
            version.added_here[file_id] = data
    return version


def _keep_file(folder: Path, identity: str, data: bytes) -> None:
    if git_id("blob", data) != identity:
        raise GitHubProblem("didNotAnswer", "a file from GitHub did not arrive whole")
    waiting = folder / f"{identity}.part"
    waiting.write_bytes(data)
    os.replace(waiting, folder / identity)


def _fetch_as_one_archive(github: GitHub, repository: str, showing: str, version: Version, wanted: set,
                          folder: Path) -> None:
    waiting = folder / "archive.part"
    try:
        with waiting.open("wb") as handle:
            github.ask("GET", f"/repos/{repository}/tarball/{showing}", timeout=600, into=handle)
        with tarfile.open(waiting, "r:*") as archive:
            for member in archive:
                # The archive's own top folder comes off; nothing is written
                # by the archive's names, only by content.
                identity = version.files.get(member.name.partition("/")[2])
                if member.isfile() and identity in wanted:
                    _keep_file(folder, identity, archive.extractfile(member).read())
    except (tarfile.TarError, EOFError, zlib.error, OSError) as error:
        raise GitHubProblem("didNotAnswer", str(error)) from error
    finally:
        waiting.unlink()


def keep_version(github: GitHub, repository: str, showing: str, version: Version, staying: set, keep_in: Path) -> None:
    """Keep `version`, read from `showing` on GitHub, in `keep_in`: its list, and the bytes of every file that
    is not `staying` on GitHub. The list is written last, so a folder that
    holds it holds everything."""
    folder = keep_in / "files"
    folder.mkdir(parents=True, exist_ok=True)
    for identity, data in version.added_here.items():
        _keep_file(folder, identity, data)

    def still_wanted() -> set:
        wanted = set(version.files.values()) - staying
        return {identity for identity in wanted if not (folder / identity).is_file()}

    if len(still_wanted()) > MOST_FILES_FETCHED_ONE_BY_ONE:
        _fetch_as_one_archive(github, repository, showing, version, still_wanted(), folder)
    for identity in sorted(still_wanted()):
        answer = github.ask("GET", f"/repos/{repository}/git/blobs/{identity}",
                            accept="application/vnd.github.raw+json", timeout=300)
        _keep_file(folder, identity, answer.body)
    listing = keep_in / f"{version.identity}.json"
    waiting = keep_in / f"{version.identity}.json.part"
    waiting.write_text(json.dumps(version.as_kept(), ensure_ascii=False), encoding="utf-8")
    os.replace(waiting, listing)


def load_kept(keep_in: Path, identity: str) -> Version:
    try:
        kept = json.loads((keep_in / f"{identity}.json").read_text(encoding="utf-8"))
        version = Version(kept["files"], kept["seconds"], kept["message"])
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise GitHubProblem("keptCopyGone", str(error)) from error
    if version.identity != identity:
        raise GitHubProblem("keptCopyGone", "the kept list was changed")
    return version


def put_back(github: GitHub, repository: str, identity: str, replacing: str, keep_in: Path) -> Version:
    """Send the kept version `identity` again, in place of `replacing`, which
    is kept in the same folder first, so the next change of mind has it."""
    if live_version(github, repository) != replacing:
        raise GitHubProblem("changedMeanwhile", "the website shows another version")
    version = load_kept(keep_in, identity)
    showing = read_version(github, repository, replacing)
    on_github = set(showing.files.values())
    sources = {}
    for file_id in set(version.files.values()) - on_github:
        source = keep_in / "files" / file_id
        if not source.is_file() or git_id_of_file(source) != file_id:
            raise GitHubProblem("keptCopyGone", "a kept file is gone or was changed")
        sources[file_id] = source
    keep_version(github, repository, replacing, showing, set(version.files.values()), keep_in)
    put_in_place(github, repository, version, sources, replacing, on_github)
    return version


# ---------- The website itself ----------

def turn_the_website_on(github: GitHub, repository: str) -> None:
    """Serve the branch as a website, unless GitHub already does."""
    if github.ask("GET", f"/repos/{repository}/pages", allowed=(404,)).status == 200:
        return
    github.ask("POST", f"/repos/{repository}/pages",
               {"build_type": "legacy", "source": {"branch": BRANCH, "path": "/"}}, allowed=(409,))


def put_in_place(github: GitHub, repository: str, version: Version, sources: dict,
                 replacing: str | None, already_there: set) -> None:
    """replace_website, with the website turned on. Turned on FIRST when there
    is something to serve, so that whatever fails, fails before anything has
    changed. A first version can only be served once it is there."""
    if replacing is not None:
        turn_the_website_on(github, repository)
    replace_website(github, repository, version, sources, replacing, already_there)
    if replacing is None:
        try:
            turn_the_website_on(github, repository)
        except GitHubProblem as problem:
            raise GitHubProblem("sentButNotUp", problem.details) from problem


def served_version(address: str) -> str:
    """What the website's own version file says, as any visitor would read it,
    or "" when it is not there. The moment in the address asks for it afresh."""
    request = urllib.request.Request(f"https://{address}/{VERSION_FILE}?at={time.time_ns()}")
    request.add_header("User-Agent", "Plantoir")
    try:
        answer = send(request, timeout=20)
    except (OSError, ValueError):
        return ""
    if answer.status != 200:
        return ""
    return answer.body.decode("utf-8", errors="replace").strip()


def version_file_says(version: Version) -> str:
    others = dict(version.files)
    others.pop(VERSION_FILE, None)
    return folders_of(others)[0]


def is_served_in_time(github: GitHub, repository: str, address: str, version: Version) -> bool:
    """For an Undo, which is done once GitHub has the version: whether the
    website showed it before the wait ended."""
    try:
        wait_until_served(github, repository, address, version)
    except GitHubProblem:
        return False
    return True


def wait_until_served(github: GitHub, repository: str, address: str, version: Version) -> None:
    """Return once visitors are given `version`. GitHub's own record of its
    work says when it has failed; the website itself says when it is up."""
    waiting = rules()["waiting"]
    wanted = version_file_says(version)
    give_up_at = time.monotonic() + waiting["giveUpAfterSeconds"]
    while True:
        if served_version(address) == wanted:
            return
        try:
            built = github.ask("GET", f"/repos/{repository}/pages/builds/latest", allowed=(404,), timeout=20).json()
        except GitHubProblem:
            built = {}  # Asked again: the website's own answer is what counts.
        if built.get("commit") == version.identity and built.get("status") == "errored":
            said = (built.get("error") or {}).get("message") or ""
            raise GitHubProblem("couldNotPutItUp", said)
        if time.monotonic() >= give_up_at:
            raise GitHubProblem("neverCameUp", "", minutes=waiting["giveUpAfterSeconds"] // 60)
        time.sleep(waiting["askEverySeconds"])
