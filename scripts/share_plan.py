#!/usr/bin/env python3
"""
Share a course's unit plans to Cloudflare Pages, or stop sharing them (#709).

Run by `deploy.sh <CODE> --plans`, inside the website builder (and natively by
Windows' runtime), never by hand in the ordinary course of things:

    python3 /opt/scripts/share_plan.py --host-os mac --course <CODE>
        [--protect | --remove-password] [--include-answer-keys] [--year YYYY]
        [--stop] [--new-password-waiting] [--non-interactive]

The rules are contracts/shared-rules.json -> unitPlanning.share, and the
order below is the one that keeps the worst fault away: a plan a teacher
believes is protected that can be read without the password. So nothing is
called shared until the address has been fetched and answered as promised
(`proof`), and every older deployment is deleted afterwards, because each
keeps an address of its own that served an open copy after a protected
share (measured 2026-11-12, `oldDeployments`).

The username and password reach this program in one file the launcher makes
for each share (a fresh 0600 file in its own 0700 folder) and names with
--credential-file; it is read first, deleted at once, and deleted again on
every way out, a SIGTERM or SIGHUP included. Neither is ever printed, written
to the marker, or passed on. Only a
salted hash goes into the worker. The Cloudflare token arrives in the
environment, as deploy.py's does.

Kept apart from deploy.py so that deploy.py's main() (whose source a test
reads) and its required --section stay as they are; it reuses deploy.py's
Cloudflare calls and its surname question.
"""
from __future__ import annotations

import argparse
import base64
import datetime as dt
import json
import os
import secrets
import re
import shutil
import signal
import socket
import sys
import tempfile
import time
import urllib.error
import urllib.request
from pathlib import Path

import sys as _sys
_sys.path.insert(0, str(Path(__file__).resolve().parent))
import deploy  # noqa: E402
import reference_course  # noqa: E402
import toolchain_paths  # noqa: E402
import unit_plan_site  # noqa: E402

# Where the launcher leaves the username and password. A module value so the
# tests can point it elsewhere.
# The file the launcher left the username and password in, named by
# --credential-file: a fresh one per share, 0600 inside its own 0700 folder
# (the director's ruling on the #709 review, M4: two courses shared at once
# from one website builder must never read each other's). None when no file
# was named. A module value so the tests can point it elsewhere.
CRED_FILE: Path | None = None

SHARED_MARKER = "PLANTOIR_PLAN_SHARED:"
REFUSED_MARKER = "PLANTOIR_PLAN_REFUSED:"
STOPPED_MARKER = "PLANTOIR_PLAN_STOPPED:"
PASSWORD_SAVED_MARKER = "PLANTOIR_PLAN_PASSWORD_SAVED:"

# What fetch_address puts in its headers when the name did not resolve.
GONE_KEY = "x-plantoir-gone"

# What it puts there when the answer began and its page was cut off.
CUT_OFF_KEY = "x-plantoir-cut-off"

# The resolver's two ways of saying "there is no such name". Any other
# failure of a lookup (EAI_AGAIN above all, which is a resolver that could
# not be reached) says nothing about the name.
NO_SUCH_NAME = (socket.EAI_NONAME, getattr(socket, "EAI_NODATA", socket.EAI_NONAME))

# The statuses Cloudflare answers for a Pages project that no longer exists
# (measured 2026-11-12: 522 and 530, "error code: 1016").
GONE_STATUSES = (522, 530)

# A credential folder left by a share that was killed outright: the
# launcher's own name for one (mktemp -d /tmp/plan_cred.XXXXXX) and the age
# past which no share can still be reading it.
STALE_CREDENTIAL_FOLDER = re.compile(r"^plan_cred\.[A-Za-z0-9]{6}$")
STALE_SECONDS = 600
CREDENTIAL_ROOT = Path("/tmp")

PROOF_SECONDS = 60
CLOSE_SECONDS = 60
# The main address goes on giving the version before now and then for about
# 36 s, with up to 24 s of good answers between (measured 2026-12-23,
# watchedAddresses.mainAddress): so it is watched for at least
# MAIN_WATCHED_SECONDS, the last MAIN_CLOSED_SECONDS of them all closed, and
# given up on at MAIN_GIVE_UP_SECONDS.
MAIN_WATCHED_SECONDS = 60
MAIN_CLOSED_SECONDS = 30
MAIN_GIVE_UP_SECONDS = 90
# A new project's copies have no certificate of their own for its first 120
# to 135 s (measured), so until it is this old no answer from one is waited
# out rather than given up on.
NEW_PROJECT_SETTLED_SECONDS = 150
# How long a share without a password looks at the copies on the list, only
# to take off it those that are closed.
TIDY_SECONDS = 4
PROOF_EVERY = 2
# How many answers in a row must agree before an address is called closed
# (#1087, each address counted by itself): while Cloudflare is slow, one of its servers can say an address is
# gone while another still answers with the plans.
AGREEING_ANSWERS = 3
NEW_PROJECT_SECONDS = 60
NAME_TRIES = 3

# The calls that reach the network, named here so the tests can replace them.
cloudflare_api = deploy.cloudflare_api
deploy_to_cloudflare = deploy.deploy_to_cloudflare
discover_cloudflare_account = deploy.discover_cloudflare_account
now = time.monotonic
sleep = time.sleep


def today() -> dt.date:
    return dt.date.today()


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def fetch_address(url: str, credential: str | None = None):
    """GET url, never following a redirect. Returns (status, headers with
    lower-case names); status is None when nothing answered."""
    request = urllib.request.Request(url, method="GET")
    request.add_header("User-Agent", "Plantoir")
    request.add_header("Cache-Control", "no-cache")
    if credential is not None:
        request.add_header("Authorization", "Basic " + credential)
    opener = urllib.request.build_opener(_NoRedirect)
    try:
        with opener.open(request, timeout=15) as answer:
            headers = _lower(answer.headers)
            try:
                answer.read()
            except Exception:
                # The address did answer, and that is what a watch asks: a
                # 200 whose page is cut off is an open address, not silence.
                headers[CUT_OFF_KEY] = "yes"
            return answer.status, headers
    except urllib.error.HTTPError as error:
        return error.code, _lower(error.headers)
    except urllib.error.URLError as error:
        # The one failure that can be evidence: the name no longer resolves,
        # which is how a deleted Pages project ends (measured, after about
        # 100 s). Every other failure says nothing either way, and this one
        # is believed only while the network is seen to be up
        # (`what_the_address_says`): some systems say it when offline too.
        if isinstance(error.reason, socket.gaierror) and error.reason.errno in NO_SUCH_NAME:
            return None, {GONE_KEY: "nameNotFound"}
        return None, {}
    except Exception:
        return None, {}


def _lower(headers) -> dict:
    out = {}
    if headers is None:
        return out
    for name, value in headers.items():
        out[name.lower()] = value
    return out


# ------------------------------------------------------------------ helpers

def code_word(course: str) -> str:
    return str(course).replace(" ", "+")


def share_words() -> dict:
    return unit_plan_site.share_rules()


def say_refused(course: str, key: str, count: int | None = None, **values) -> None:
    sentence = share_words()["refusals"][key]
    if values:
        sentence = sentence.format(**values)
    print(f"❌ {sentence}")
    tail = f" {count}" if count is not None else ""
    print(f"{REFUSED_MARKER} {code_word(course)} {key}{tail}", flush=True)


def say_still_open(course: str) -> None:
    """The banner's words in the console too (words.stillOpen…, #1087)."""
    words = share_words()["words"]
    print("❌ " + words["stillOpenTitle"])
    print("   " + words["stillOpenMessage"])
    print("   " + words["stillOpenAdvice"])
    print(f"{REFUSED_MARKER} {code_word(course)} stillOpenWithoutPassword", flush=True)


def marker_path(course_dir: Path, year: int) -> Path:
    return course_dir / ".cloudflare_sites" / unit_plan_site.marker_name(year)


def write_marker(path: Path, data: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name("." + path.name + ".tmp")
    temporary.write_text(json.dumps(data, indent=2), encoding="utf-8")
    try:
        os.chmod(temporary, 0o600)
    except OSError:
        pass
    os.replace(temporary, path)


def decide_protected(marker: dict | None, protect: bool, remove_password: bool) -> bool:
    """unitPlanning.share.modeCases: --protect protects, --remove-password
    opens, and neither keeps what the year's marker last asked for."""
    if protect:
        return True
    if remove_password:
        return False
    if marker is None:
        return False
    return marker.get("asked") == "protected" or marker.get("protected") is True


def read_credential() -> str | None:
    """The base64 of username:password from CRED_FILE, deleted at once.
    None when it is missing or not one username:password line. The password
    is used exactly as typed: spaces at either end are part of it."""
    if CRED_FILE is None:
        return None
    try:
        raw = CRED_FILE.read_text(encoding="utf-8")
    except OSError:
        return None
    finally:
        forget_credential()
    line = raw
    if line.endswith("\n"):
        line = line[:-1]
    if "\n" in line or "\r" in line or ":" not in line:
        return None
    username, _, password = line.partition(":")
    if not username or not password:
        return None
    return unit_plan_site.credential_b64(username, password)


PRE_READ_CREDENTIAL: str | None = None


def _leave_on_signal(number, frame):
    raise SystemExit(128 + number)


def clear_away_stale_credential_folders() -> None:
    """A share killed outright (SIGKILL) leaves its credential folder behind.
    Removed by the NEXT share: only folders named the way the launcher names
    them (plan_cred. and six letters or digits), only ones older than
    STALE_SECONDS, which no share can still be reading, and never this
    share's own."""
    try:
        entries = list(os.scandir(CREDENTIAL_ROOT))
    except OSError:
        return
    for entry in entries:
        if not STALE_CREDENTIAL_FOLDER.match(entry.name):
            continue
        if CRED_FILE is not None and Path(entry.path) == CRED_FILE.parent:
            continue
        try:
            if not entry.is_dir(follow_symlinks=False):
                continue
            if time.time() - entry.stat(follow_symlinks=False).st_mtime < STALE_SECONDS:
                continue
            shutil.rmtree(entry.path, ignore_errors=True)
        except OSError:
            continue


def forget_credential() -> None:
    """Deletes the credential file and the private folder the launcher made
    for it, on every way out."""
    if CRED_FILE is None:
        return
    try:
        CRED_FILE.unlink()
    except OSError:
        pass
    if CRED_FILE.parent.name.startswith("plan_cred."):
        try:
            CRED_FILE.parent.rmdir()
        except OSError:
            pass


def project_path(account: str, name: str) -> str:
    return f"/accounts/{account}/pages/projects/{name}"


def fail_closed_configs() -> dict:
    return {"production": {"fail_open": False}, "preview": {"fail_open": False}}


def set_fail_closed(token: str, account: str, name: str) -> bool:
    """unitPlanning.share.failClosed: PATCH both environments, then read it
    back; True only when the read-back shows false on both."""
    try:
        cloudflare_api("PATCH", project_path(account, name), token,
                       {"deployment_configs": fail_closed_configs()})
        project = cloudflare_api("GET", project_path(account, name), token)
    except Exception:
        return False
    configs = (project or {}).get("deployment_configs") or {}
    for environment in ("production", "preview"):
        if (configs.get(environment) or {}).get("fail_open") is not False:
            return False
    return True


def wait_for_project(token: str, account: str, name: str) -> dict | None:
    """A project just made can answer 404 for a moment (measured once), and
    wrangler then fails with 'Project not found'. Wait for it."""
    start = now()
    while True:
        try:
            project = cloudflare_api("GET", project_path(account, name), token)
            if project:
                return project
        except RuntimeError:
            pass
        if now() - start >= NEW_PROJECT_SECONDS:
            return None
        sleep(PROOF_EVERY)


def make_project(token: str, account: str, course: str, year: int) -> dict:
    """A new project for this year, named with a fresh suffix; a name taken in
    this account (409) gets another suffix, at most NAME_TRIES times."""
    surname = deploy.get_or_prompt_teacher_last_name()
    last_error = None
    for _ in range(NAME_TRIES):
        name = unit_plan_site.project_name(course, year, surname, unit_plan_site.new_suffix())
        try:
            return cloudflare_api("POST", f"/accounts/{account}/pages/projects", token, {
                "name": name,
                "production_branch": "main",
                "deployment_configs": fail_closed_configs(),
            })
        except deploy.CloudflareAccountFull:
            # Whatever status it came with: another name would not help.
            raise
        except RuntimeError as error:
            if "error 409" in str(error):
                last_error = error
                continue
            raise
    raise RuntimeError(f"Cloudflare kept saying the name was taken: {last_error}")


def prove(address: str, protected: bool, credential: str | None, token: str, account: str, name: str,
          share_id: str) -> bool:
    """unitPlanning.share.proof: the address answers as this share promises,
    a path the share does not hold answers 404 from the worker, and the
    project says its current deployment runs the worker. Every check is
    retried together until all hold or PROOF_SECONDS pass, because the main
    address can go on answering the PREVIOUS deployment for a moment
    (measured up to 2.2 s): after Change Password the old deployment also
    answers 401 without a password, and only the new password's 200 tells
    the two apart."""
    start = now()
    while True:
        if _proven_once(address, protected, credential, token, account, name, share_id):
            return True
        if now() - start >= PROOF_SECONDS:
            return False
        sleep(PROOF_EVERY)


def _proven_once(address: str, protected: bool, credential: str | None, token: str, account: str, name: str,
                 share_id: str) -> bool:
    # Only an answer from THIS share's deployment counts (review M1): the
    # main address answers the previous one for a moment, and when the two
    # answer alike only the share's own header tells them apart.
    status, headers = fetch_address(address)
    if headers.get("x-plantoir-share", "") != share_id or headers.get(CUT_OFF_KEY):
        return False
    if protected:
        challenge = headers.get("www-authenticate", "")
        if status != 401 or not challenge.lower().startswith("basic"):
            return False
        status, headers = fetch_address(address, credential)
        if status != 200 or headers.get("x-plantoir-share", "") != share_id or headers.get(CUT_OFF_KEY):
            return False
    elif status != 200:
        return False
    status, headers = fetch_address(address + "plantoir-not-shared-" + secrets.token_hex(4), credential)
    if status != 404 or headers.get("cache-control", "") != "no-store":
        return False
    if headers.get("x-plantoir-share", "") != share_id:
        return False
    try:
        project = cloudflare_api("GET", project_path(account, name), token)
    except Exception:
        return False
    canonical = (project or {}).get("canonical_deployment") or {}
    return canonical.get("uses_functions") is True


def network_is_up(token: str, account: str, name: str) -> bool:
    """Whether Cloudflare's API gives a definite answer about the project
    right now: its record, or that there is none. Asked only after a name did
    not resolve, because a computer that is offline can say that of every
    name."""
    try:
        cloudflare_api("GET", project_path(account, name), token, timeout=15)
        return True
    except RuntimeError as error:
        return "error 404" in str(error)
    except Exception:
        return False


class Turn:
    """One round of looks. Whether the network is up is asked at most once in
    it, however many names do not resolve."""

    def __init__(self, token: str, account: str, name: str):
        self.token = token
        self.account = account
        self.name = name
        self.up = None

    def network_is_up(self) -> bool:
        if self.up is None:
            self.up = network_is_up(self.token, self.account, self.name)
        return self.up


def what_the_address_says(address: str, turn: Turn) -> str:
    """What a visitor with no password meets, in one word: "opens" (a 200),
    "asks" (a 401), "noPage" (a 404), "gone" (522 or 530, or no such name
    while the network is up), and "unknown" for everything else: no answer, a
    timeout, a school filter's 403, a 5xx, a lookup that failed."""
    status, headers = fetch_address(address)
    if status == 200:
        return "opens"
    if status == 401:
        return "asks"
    if headers.get("x-plantoir-share"):
        return "answers"
    if status == 404:
        return "noPage"
    if status in GONE_STATUSES:
        return "gone"
    if headers.get(GONE_KEY) and turn.network_is_up():
        return "gone"
    return "unknown"


# What counts as closed, and what as still open (watchedAddresses in the
# contract). Every other word means Plantoir does not know.
# A copy's own address answers 404 once Cloudflare has deleted the copy
# (measured); a main address has not been seen to, so there it is unknown.
PASSWORD_CLOSED_MAIN = ("asks", "gone")
PASSWORD_CLOSED_COPY = ("asks", "noPage", "gone")
PASSWORD_OPEN = ("opens",)
STOP_CLOSED_COPY = ("noPage", "gone")
STOP_CLOSED_MAIN = ("gone",)
STOP_OPEN = ("opens", "asks", "answers")


class Watched:
    """One address being watched until it is seen to be closed. `settles` is
    for a main address whose earlier version may have been open: three closed
    answers are not enough there (watchedAddresses.mainAddress)."""

    def __init__(self, address: str, closed: tuple, opened: tuple, settles: bool = False):
        self.address = address
        self.closed = closed
        self.opened = opened
        self.settles = settles
        self.agreeing = 0
        self.closed_since = None
        self.seen_open = False
        self.is_closed = False

    def look(self, turn: Turn, start: float) -> None:
        looked_at = now()
        word = what_the_address_says(self.address, turn)
        if word in self.closed:
            if self.agreeing == 0:
                self.closed_since = looked_at
            self.agreeing += 1
            self.seen_open = False
            if self.agreeing >= AGREEING_ANSWERS and self.has_settled(start, looked_at):
                self.is_closed = True
            return
        self.agreeing = 0
        # An answer Plantoir cannot read leaves the last one it could, but a
        # main address is then no longer known to be closed.
        if word in self.opened:
            self.seen_open = True
        if self.seen_open or self.settles:
            self.is_closed = False

    def has_settled(self, start: float, looked_at: float) -> bool:
        if not self.settles:
            return True
        return looked_at - start >= MAIN_WATCHED_SECONDS and looked_at - self.closed_since >= MAIN_CLOSED_SECONDS


def not_closed(watched: list) -> list:
    out = []
    for item in watched:
        if not item.is_closed:
            out.append(item)
    return out


def wait_until_closed(watched: list, seconds: float, token: str, account: str, name: str,
                      silent_until: float = 0) -> list:
    """Looks at every address every PROOF_EVERY seconds until all are closed
    together, for up to `seconds`; one already closed is looked at again, and
    counts as open again if it opens. Returns the ones not seen to be closed,
    empty when all were. "Could not check" is never "closed": an answer that
    is neither starts that address's count again (#1087). `silent_until` lets
    the wait run on, up to that many seconds, while all that is missing is
    copies that give no answer Plantoir can read."""
    start = now()
    while True:
        turn = Turn(token, account, name)
        failing = False
        for item in watched:
            # Several slow addresses must not stretch the minute; a wait of
            # no seconds still looks at each of them once.
            if failing and seconds > 0 and now() - start >= max(seconds, silent_until):
                break
            item.look(turn, start)
            if item.agreeing == 0:
                failing = True
        remaining = not_closed(watched)
        if not remaining:
            return []
        elapsed = now() - start
        if elapsed >= seconds:
            silent_copies_only = True
            on_their_way = True
            for item in remaining:
                if item.settles or item.seen_open:
                    silent_copies_only = False
                if item.settles or item.agreeing == 0:
                    on_their_way = False
            # Copies part way through their three answers are let finish.
            if not on_their_way and not (silent_copies_only and elapsed < silent_until):
                return remaining
        sleep(PROOF_EVERY)


def utc_now() -> dt.datetime:
    return dt.datetime.now(dt.timezone.utc)


def seconds_until_settled(project: dict | None) -> float:
    """How long until a project is NEW_PROJECT_SETTLED_SECONDS old, by the
    moment Cloudflare says it was made; 0 when it does not say."""
    made = str((project or {}).get("created_on") or "")
    try:
        moment = dt.datetime.strptime(made[:19], "%Y-%m-%dT%H:%M:%S").replace(tzinfo=dt.timezone.utc)
    except ValueError:
        return 0
    left = NEW_PROJECT_SETTLED_SECONDS - (utc_now() - moment).total_seconds()
    # Never more than a new project needs, whatever this computer's clock says.
    return max(0, min(left, NEW_PROJECT_SETTLED_SECONDS))


def merged(*lists) -> list:
    """Every address in the lists, once each, in order."""
    out = []
    for addresses in lists:
        for address in addresses or []:
            if address not in out:
                out.append(address)
    return out


def copies_to_look_at(marker: dict | None) -> list:
    """The copies' own addresses the year's marker says were never seen to
    be closed (markerFile: `notSeenClosed`, and `stillOpen` within it)."""
    marker = marker or {}
    return merged(marker.get("notSeenClosed"), marker.get("stillOpen"))


def copy_address(deployment: dict) -> str | None:
    url = deployment.get("url")
    return url.rstrip("/") + "/" if url else None


def older_deployments(token: str, account: str, name: str) -> list | None:
    """Every deployment but the canonical one, or None when Cloudflare did
    not say."""
    try:
        project = cloudflare_api("GET", project_path(account, name), token)
        deployments = cloudflare_api("GET", project_path(account, name) + "/deployments", token)
    except Exception:
        return None
    canonical_id = ((project or {}).get("canonical_deployment") or {}).get("id")
    if not canonical_id:
        return None
    older = []
    for deployment in deployments or []:
        if deployment.get("id") and deployment.get("id") != canonical_id:
            older.append(deployment)
    return older


def delete_older_deployments(token: str, account: str, name: str, older: list | None,
                             note_addresses) -> tuple[int, bool]:
    """Deletes every deployment but the canonical one, starting from `older`.
    Returns how many are still there, and whether Cloudflare listed them all:
    a copy it did not list is one nobody can look at. `note_addresses` is
    given each round's addresses BEFORE any is deleted, because Cloudflare
    lists a deleted copy no longer."""
    remaining = 0
    every_address_known = True
    for turn in range(5):
        if turn > 0:
            older = older_deployments(token, account, name)
        if older is None:
            return max(remaining, 1), False
        if not older:
            return 0, every_address_known
        found = []
        for deployment in older:
            address = copy_address(deployment)
            if address:
                found.append(address)
            else:
                every_address_known = False
        note_addresses(found)
        remaining = 0
        deleted_any = False
        for deployment in older:
            try:
                cloudflare_api("DELETE", project_path(account, name) + f"/deployments/{deployment['id']}?force=true", token)
                deleted_any = True
            except Exception:
                remaining += 1
        if not deleted_any:
            return remaining, every_address_known
    return remaining, False


# -------------------------------------------------------------------- share

def utc_now_text() -> str:
    return dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z")


def one_line(text: str) -> str:
    return text.replace("\r", " ").replace("\n", " ")


def _note_for(document, place: str, protected: bool) -> str:
    """The words beside a name in the terminal's lists, as the tables' Note
    column says them (startingPlace.mark, startingPlace.warns)."""
    words = share_words()["wordsForTheTables"]
    mark = unit_plan_site.mark_of(document)
    if mark == "cannotShare":
        return words["noteCannotShare"]
    if unit_plan_site.warns(document, place, protected):
        return words["noteOpenKey"]
    if mark == "answerKey":
        return words["noteAnswerKey"]
    if mark == "mayBeAnswerKey":
        return words["noteMayBe"]
    return ""


def confirm_the_share(course: str, year: int, listing, settled: dict, protected: bool,
                      include_answer_keys: bool) -> bool:
    """unitPlanning.share.openShareLists: before EVERY share goes out (#833),
    the plan's documents in two lists, where each starts, and the share goes
    only on a yes (under --non-interactive, the remembered choices and the
    rule decide and the lists are printed)."""
    words = share_words()["openShareLists"]
    marks = words["markers"]
    tables = share_words()["wordsForTheTables"]
    shared_documents = []
    held_documents = []
    for document in sorted(listing.documents, key=lambda item: item.place):
        if settled.get(document.place) == unit_plan_site.SHARED:
            shared_documents.append(document)
        else:
            held_documents.append(document)
    # Each document twice: the lines a person reads at a terminal, and one
    # marker line the app reads (and keeps out of the console) to fill the
    # two tables, so the app never guesses at the console's own lines.
    print(f"{marks['begin']} {year} protected:{'yes' if protected else 'no'} "
          f"tick:{'yes' if include_answer_keys else 'no'} ownFiles:{listing.own_files}")
    print(words["sharedHeadingProtected"] if protected else words["sharedHeading"])
    if not shared_documents:
        print("   " + words["none"])
    for document in shared_documents:
        note = _note_for(document, unit_plan_site.SHARED, protected)
        # one_line: a line break in a name can never start a marker line of
        # its own (review L1); the JSON row escapes it.
        print(f"   • {one_line(document.place)}" + (f" ({note})" if note else ""))
        print(f"{marks['document']} {json.dumps(document.line(unit_plan_site.SHARED), ensure_ascii=True)}")
    print(words["leftOutHeading"])
    if not held_documents:
        print("   " + words["none"])
    for document in held_documents:
        note = _note_for(document, unit_plan_site.NOT_SHARED, protected)
        print(f"   • {one_line(document.place)}" + (f" ({note})" if note else ""))
        print(f"{marks['document']} {json.dumps(document.line(unit_plan_site.NOT_SHARED), ensure_ascii=True)}")
    print(tables["ownFilesLine"].replace("{n}", str(listing.own_files)))
    print(words["byName"])
    print(marks["end"], flush=True)
    if deploy.NON_INTERACTIVE:
        print(words["nonInteractive"], flush=True)
        return True
    try:
        answer = input(words["questionProtected"] if protected else words["question"])
    except (EOFError, OSError):
        answer = ""
    return answer.strip().lower() in ("y", "yes")


def carried(before: dict | None, choices: dict, proven: bool = False) -> dict:
    """The keys every marker this share writes carries over (#833): the
    remembered choices, and a new password still waiting for a share until
    one proves the address."""
    out = {"documents": choices}
    if not proven and (before or {}).get("newPasswordWaiting") is True:
        out["newPasswordWaiting"] = True
    return out


def forget_a_marker_that_never_shared(course_dir: Path, year: int) -> None:
    """A first share that failed leaves no marker behind (review L3): the
    app wrote the teacher's choices into a marker of their own before the
    yes, and a marker with no project name names no site, so it goes rather
    than stay where deploy.sh would read it as a year still shared."""
    path = marker_path(course_dir, year)
    marker = unit_plan_site.read_json_file(path) if path.exists() else None
    if marker is not None and not marker.get("name"):
        try:
            path.unlink()
        except OSError:
            pass


def note_new_password(course: str, course_dir: Path, year: int) -> int:
    """unitPlanning.share.changePasswordCases: Change Password saved a new
    password and shared nothing. The year's marker says the new password is
    waiting when the plans have an address, so the bar says so until a share
    proves it; with no address there is nothing to wait for."""
    path = marker_path(course_dir, year)
    marker = unit_plan_site.read_json_file(path) if path.exists() else None
    if not marker or not marker.get("address"):
        print(f"{PASSWORD_SAVED_MARKER} {code_word(course)} {year} notShared", flush=True)
        return 0
    updated = dict(marker)
    updated["newPasswordWaiting"] = True
    write_marker(path, updated)
    print("✅ " + share_words()["words"]["newPasswordNotInUse"])
    print(f"{PASSWORD_SAVED_MARKER} {code_word(course)} {year} waiting", flush=True)
    return 0


def settle_for_this_share(listing, protected: bool, include_answer_keys: bool, remembered: dict,
                          send_keys_openly: bool) -> tuple[dict, int]:
    """Where every listed document goes, and how many answer keys were held
    back because nobody is here to look (unattendedKeys): an open share under
    --non-interactive sends no key unless --send-answer-keys-openly says so."""
    settled = unit_plan_site.settle(listing, protected, include_answer_keys, remembered)
    held = 0
    if deploy.NON_INTERACTIVE and not protected and not send_keys_openly:
        held = unit_plan_site.hold_back_keys_with_nobody_to_look(listing, settled)
    return settled, held


def share(course: str, course_dir: Path, year: int, protect: bool, remove_password: bool,
          include_answer_keys: bool, token: str, account: str, send_keys_openly: bool = False) -> int:
    path = marker_path(course_dir, year)
    marker = unit_plan_site.read_json_file(path) if path.exists() else None
    protected = decide_protected(marker, protect, remove_password)
    credential = None
    if protected:
        credential = PRE_READ_CREDENTIAL
        if credential is None:
            say_refused(course, "noPassword")
            return 1
    else:
        forget_credential()

    planning_dir = course_dir / ".internal" / "planning"
    problems = unit_plan_site.check(planning_dir, unit_plan_site.bundled_assets_dir())
    if problems:
        print(f"Plantoir found {len(problems)} thing(s) to fix in {course}'s unit plans before they can be shared:")
        for problem in problems:
            print(f"   • {problem.line()}")
        only_size = True
        for problem in problems:
            if problem.kind != "tooLarge":
                only_size = False
        if only_size:
            say_refused(course, "tooLarge")
        else:
            say_refused(course, "checkFound", len(problems), n=len(problems))
        return 1

    # Advice never stops a share (unitPlanning.share.advice, #833).
    for note in unit_plan_site.advice(planning_dir):
        print(f"💡 {one_line(note.detail)}")

    # The documents the teacher sees, where each starts, and the choices
    # remembered from the last share of this year's plans (#833).
    listing = unit_plan_site.list_documents(planning_dir, unit_plan_site.bundled_assets_dir())
    remembered = unit_plan_site.remembered_choices(marker)
    if unit_plan_site.refused_choices(remembered, listing, planning_dir):
        say_refused(course, "listNotShareable")
        return 1
    settled, held = settle_for_this_share(listing, protected, include_answer_keys, remembered, send_keys_openly)

    share_id = secrets.token_hex(8)
    staging_root = Path(tempfile.mkdtemp(prefix="plantoir-plans-"))
    old_cwd = os.getcwd()
    try:
        public = staging_root / "public"
        if not confirm_the_share(course, year, listing, settled, protected, include_answer_keys):
            print(share_words()["openShareLists"]["declined"])
            print(f"{REFUSED_MARKER} {code_word(course)} notConfirmed", flush=True)
            return 0
        # The app writes the places the teacher settled into the marker
        # before it answers (rememberedChoices): read them again now, and
        # share exactly the documents that were listed and settle in Shared.
        marker = unit_plan_site.read_json_file(path) if path.exists() else None
        chosen = unit_plan_site.remembered_choices(marker)
        if unit_plan_site.refused_choices(chosen, listing, planning_dir):
            say_refused(course, "listNotShareable")
            return 1
        settled, held = settle_for_this_share(listing, protected, include_answer_keys, chosen, send_keys_openly)
        if held:
            print("🔒 " + share_words()["openShareLists"]["keysHeldBackUnattended"].replace("{n}", str(held)),
                  flush=True)
        choices = unit_plan_site.kept_choices(chosen, listing)
        staged = unit_plan_site.stage(planning_dir, public, unit_plan_site.bundled_assets_dir(),
                                      include_answer_keys, settled=settled)
        keys_in = staged.answer_keys_shared > 0

        project_is_new = True
        if marker and marker.get("name"):
            name = marker["name"]
            remade = deploy.remake_pages_project_if_gone(token, account, name)
            project_is_new = remade is not None
            project = remade or wait_for_project(token, account, name)
        else:
            project = make_project(token, account, course, year)
            name = project.get("name")
            first = {"name": name, "subdomain": project.get("subdomain"), "year": year}
            first.update(carried(marker, choices))
            write_marker(path, first)
            project = wait_for_project(token, account, name) or project
        if not project:
            print(f"❌ Cloudflare did not show the project {name}, so nothing was shared.")
            return 1
        subdomain = project.get("subdomain") or (marker or {}).get("subdomain")
        if not subdomain:
            print("❌ Cloudflare gave no address for these plans, so nothing was shared.")
            return 1
        address = f"https://{subdomain}/"

        # Before anything is sent (review H1): the marker says the least this
        # share can promise, so a Cancel or a crash at any later point leaves
        # the bar saying no more than the site does: the address is on it, so
        # Stop Sharing is offered; it is never protected until proven; and the
        # answer keys are "in" when this share or the one before carried them.
        # unitPlanning.share.interruptionCases.
        before = marker or {}
        sending = {
            "name": name, "subdomain": subdomain, "address": address, "year": year,
            "state": "sending",
            "asked": "protected" if protected else "open",
            "protected": False,
            "failClosed": bool(before.get("failClosed", False)),
            "answerKeys": "in" if (keys_in or before.get("answerKeys") == "in") else "out",
            # 0 while the address may still serve a key the last share carried
            # (fix review M1): the bar never says keys are left out then.
            "answerKeysLeftOut": 0 if (keys_in or before.get("answerKeys") == "in") else staged.answer_keys_left_out,
            "lastShared": before.get("lastShared") or utc_now_text(),
            "units": staged.units,
            "oldCopies": max(int(before.get("oldCopies") or 0), 1 if before.get("address") else 0),
            "documentsShared": staged.documents_shared,
            "documentsHeldBack": staged.documents_held_back,
        }
        sending.update(carried(before, choices))
        # Every copy never seen to be closed stays on the list, whatever this
        # share asks for. `stillOpen` does not: nothing has been looked at
        # yet, and the banner it brings speaks of a password sent (#1087).
        to_look_at = []
        for copy in copies_to_look_at(before):
            if copy != address:
                to_look_at.append(copy)
        if to_look_at:
            sending["notSeenClosed"] = to_look_at
        write_marker(path, sending)

        fail_closed = set_fail_closed(token, account, name)
        # Both kinds of share carry the worker: it answers only the files this
        # share holds, because Cloudflare's edge cache went on serving a file
        # a later share left out (measured 2026-11-12, unitPlanning.share
        # .edgeCache). An open share keeps _headers as well, which is what the
        # static files would carry if the worker were ever passed by.
        (public / "_worker.js").write_text(
            unit_plan_site.worker_js(credential if protected else None,
                                     unit_plan_site.realm_for(course), staged.files, share_id=share_id),
            encoding="utf-8")
        if not protected:
            (public / "_headers").write_text(unit_plan_site.open_headers(), encoding="utf-8")
        # wrangler uploads a functions/ folder from the folder it runs in,
        # not from the one it is handed, so it runs beside the staged folder.
        os.chdir(staging_root)
        print(f" Sending {staged.units} unit plan(s) to Cloudflare Pages…", flush=True)
        if project_is_new:
            # wait_for_project saw the project's record; the upload is
            # answered by another part of Cloudflare, later still (#1072).
            deploy.wait_until_new_project_takes_uploads(token, account, name)
        deploy_to_cloudflare(public, name, token, account)
    finally:
        os.chdir(old_cwd)
        shutil.rmtree(staging_root, ignore_errors=True)
        credential_kept = credential
        credential = None
        forget_credential()

    proven = prove(address, protected, credential_kept, token, account, name, share_id)
    credential_kept = None
    older = older_deployments(token, account, name)
    record = {
        "name": name,
        "subdomain": subdomain,
        "address": address,
        "year": year,
        # A password is not called on until every copy's own address is seen
        # to be closed as well, so a Cancel from here to there leaves the
        # share unfinished (interruptionCases, #1087).
        "state": "shared" if proven and not protected else "sending",
        "asked": "protected" if protected else "open",
        "protected": False,
        "failClosed": fail_closed,
        "answerKeys": "in" if (keys_in or not proven and (marker or {}).get("answerKeys") == "in") else "out",
        "answerKeysLeftOut": (0 if (keys_in or not proven and (marker or {}).get("answerKeys") == "in")
                              else staged.answer_keys_left_out),
        "lastShared": utc_now_text(),
        "units": staged.units,
        # Counted before the deletes, so a Cancel during them leaves the bar
        # saying an older copy may still answer (review M2).
        "oldCopies": 1 if older is None else len(older),
        "documentsShared": staged.documents_shared,
        "documentsHeldBack": staged.documents_held_back,
    }
    # A new password waiting for a share stops waiting only once the
    # address is proved (changePasswordCases).
    record.update(carried(marker, choices, proven=proven))
    if to_look_at:
        record["notSeenClosed"] = to_look_at
    write_marker(path, record)

    def note_addresses(found: list) -> None:
        record["notSeenClosed"] = merged(record.get("notSeenClosed"), found)
        write_marker(path, record)

    record["oldCopies"], all_listed = delete_older_deployments(token, account, name, older, note_addresses)
    old_copies = record["oldCopies"]
    shown_protected = False
    if protected:
        # Only a version before this one that may have been open can still be
        # given by the main address: a first share has none, and one that
        # asked for a password is no different to a visitor without it.
        was_open = bool((marker or {}).get("address")) and (marker or {}).get("protected") is not True
        watched = [Watched(address, PASSWORD_CLOSED_MAIN, PASSWORD_OPEN, settles=was_open)]
        for copy in record.get("notSeenClosed") or []:
            if copy != address:
                watched.append(Watched(copy, PASSWORD_CLOSED_COPY, PASSWORD_OPEN))
        # A share the address did not prove is not waited for: it is not
        # called protected whatever the copies say, and a copy leaves the
        # list only on its three closed answers, as ever.
        if proven:
            remaining = wait_until_closed(watched, MAIN_GIVE_UP_SECONDS if was_open else CLOSE_SECONDS,
                                          token, account, name, silent_until=seconds_until_settled(project))
        else:
            remaining = wait_until_closed(watched, 0, token, account, name)
        still_open = []
        for item in remaining:
            if item.seen_open:
                still_open.append(item.address)
        not_seen_closed = []
        for item in remaining:
            if item.address != address:
                not_seen_closed.append(item.address)
        record.pop("notSeenClosed", None)
        if not_seen_closed:
            record["notSeenClosed"] = not_seen_closed
        shown_protected = proven and not remaining and all_listed
        if shown_protected:
            record["state"] = "shared"
            record["protected"] = True
        if still_open:
            record["stillOpen"] = still_open
            if proven and all_listed:
                # The open addresses are all that is missing, so the app may
                # call the plans protected once it sees them closed
                # (unitPlanning.share.lookAgain).
                record["provedProtected"] = True
            write_marker(path, record)
            say_still_open(course)
            return 1
        proven = shown_protected
    elif proven and record.get("notSeenClosed"):
        # Open plans updated often would otherwise add an address each time.
        watched = []
        for copy in record["notSeenClosed"]:
            watched.append(Watched(copy, STOP_CLOSED_COPY, STOP_OPEN))
        del record["notSeenClosed"]
        left = []
        for item in wait_until_closed(watched, TIDY_SECONDS, token, account, name):
            left.append(item.address)
        if left:
            record["notSeenClosed"] = left
    write_marker(path, record)
    if not proven:
        if protected:
            say_refused(course, "notProtectedYet")
        else:
            say_refused(course, "notAnsweringYet")
        return 1
    if old_copies:
        print("⚠️ " + share_words()["refusals"]["oldCopyStillThere"])
    print(f"✅ Shared {course}'s unit plans for {unit_plan_site.year_label(year)}: {address}")
    print(f"{SHARED_MARKER} {code_word(course)} {year} {address} "
          f"protected:{'yes' if shown_protected else 'no'} failClosed:{'yes' if fail_closed else 'no'} "
          f"answerKeys:{record['answerKeys']} units:{staged.units} oldCopies:{old_copies} "
          f"documents:{staged.documents_shared} heldBack:{staged.documents_held_back}", flush=True)
    return 0


# --------------------------------------------------------------------- stop

def every_copys_address(token: str, account: str, name: str) -> list | None:
    """The own address of every copy Cloudflare holds of the project, empty
    when there is no such project, None when Cloudflare did not say."""
    try:
        deployments = cloudflare_api("GET", project_path(account, name) + "/deployments", token)
    except RuntimeError as error:
        return [] if "error 404" in str(error) else None
    except Exception:
        return None
    found = []
    for deployment in deployments or []:
        address = copy_address(deployment)
        if address is None:
            return None
        found.append(address)
    return found


def say_stop_failed(course: str, year: int, address: str) -> None:
    print("❌ " + share_words()["words"]["stopFailed"])
    print(f"{STOPPED_MARKER} {code_word(course)} {year} {address} failed", flush=True)


def stop(course: str, course_dir: Path, year: int, token: str, account: str) -> int:
    """unitPlanning.share.stopSharing: stopped is said only once every address
    (the main one, and each copy's own) was fetched and is closed (review M5,
    #1087). A delete Cloudflare answers with 404 proves nothing on its own:
    the token may now reach another account, and the site in the first one is
    still up."""
    path = marker_path(course_dir, year)
    marker = unit_plan_site.read_json_file(path) if path.exists() else None
    if not marker or not marker.get("name"):
        print(f"{STOPPED_MARKER} {code_word(course)} {year} none alreadyGone", flush=True)
        return 0
    name = marker["name"]
    address = marker.get("address") or f"https://{marker.get('subdomain') or name + '.pages.dev'}/"
    # Asked for before anything is deleted: afterwards Cloudflare has no list.
    try:
        project = cloudflare_api("GET", project_path(account, name), token)
    except Exception:
        project = None
    listed = every_copys_address(token, account, name)
    if listed is None:
        say_stop_failed(course, year, address)
        return 1
    copies = []
    for copy in merged(copies_to_look_at(marker), listed):
        if copy != address:
            copies.append(copy)
    stopping = dict(marker)
    stopping["state"] = "stopping"
    stopping["address"] = address
    # Nothing has been looked at yet, and every copy is on the list by its
    # own address now, a refused one included.
    stopping.pop("stillOpen", None)
    stopping["oldCopies"] = 0
    if copies:
        stopping["notSeenClosed"] = copies
    write_marker(path, stopping)
    outcome = _delete_project(token, account, name)
    if outcome == "failed":
        try:
            deployments = cloudflare_api("GET", project_path(account, name) + "/deployments", token)
            for deployment in deployments or []:
                try:
                    cloudflare_api("DELETE", project_path(account, name) + f"/deployments/{deployment.get('id')}?force=true", token)
                except Exception:
                    pass
        except Exception:
            pass
        outcome = _delete_project(token, account, name)
    if outcome == "failed":
        # Cloudflare refused the delete: the site is up as it was, but for
        # copies deleted one by one above, which stay on the list.
        restored = dict(marker)
        if copies:
            restored["notSeenClosed"] = copies
        write_marker(path, restored)
        say_stop_failed(course, year, address)
        return 1
    # A stop that cannot tell keeps the marker, the row and the saved
    # password (fix review M2).
    watched = [Watched(address, STOP_CLOSED_MAIN, STOP_OPEN, settles=True)]
    for copy in copies:
        watched.append(Watched(copy, STOP_CLOSED_COPY, STOP_OPEN))
    remaining = wait_until_closed(watched, MAIN_GIVE_UP_SECONDS, token, account, name,
                                  silent_until=seconds_until_settled(project))
    if remaining:
        still_open = []
        for item in remaining:
            if item.seen_open:
                still_open.append(item.address)
        if still_open:
            stopping["stillOpen"] = still_open
        stopping.pop("notSeenClosed", None)
        not_seen_closed = []
        for item in remaining:
            if item.address != address:
                not_seen_closed.append(item.address)
        if not_seen_closed:
            stopping["notSeenClosed"] = not_seen_closed
        write_marker(path, stopping)
        words = share_words()["words"]
        print("❌ " + words["stopUnconfirmedTitle"])
        print("   " + words["stopUnconfirmedMessage" if still_open else "stopNotCheckedMessage"])
        print("   " + words["stopUnconfirmedAdvice"])
        print(f"{STOPPED_MARKER} {code_word(course)} {year} {address} unconfirmed", flush=True)
        return 1
    try:
        path.unlink()
    except OSError:
        pass
    print(f"✅ Stopped sharing {course}'s unit plans for {unit_plan_site.year_label(year)}.")
    print(f"{STOPPED_MARKER} {code_word(course)} {year} {address} {outcome}", flush=True)
    return 0


def _delete_project(token: str, account: str, name: str) -> str:
    try:
        cloudflare_api("DELETE", project_path(account, name), token)
        return "deleted"
    except RuntimeError as error:
        if "error 404" in str(error):
            return "alreadyGone"
        return "failed"
    except Exception:
        return "failed"


# --------------------------------------------------------------------- main

def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="Share a course's unit plans to Cloudflare Pages, or stop sharing them.")
    parser.add_argument("--host-os", choices=["windows", "mac", "linux", "unknown"], default="unknown")
    parser.add_argument("--course", required=True)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--protect", action="store_true")
    group.add_argument("--remove-password", action="store_true")
    parser.add_argument("--include-answer-keys", action="store_true")
    parser.add_argument("--year", type=int, default=None)
    parser.add_argument("--stop", action="store_true")
    parser.add_argument("--non-interactive", action="store_true")
    parser.add_argument("--send-answer-keys-openly", action="store_true",
                        help="With --non-interactive and no password: send the answer keys the lists settle in Shared.")
    parser.add_argument("--new-password-waiting", action="store_true",
                        help="Change Password saved a new password and shared nothing (#833): say so in the year's marker.")
    parser.add_argument("--credential-file", default=None,
                        help="The file the launcher left the username and password in (a path, never the secret).")
    args = parser.parse_args(argv)
    deploy.NON_INTERACTIVE = bool(args.non_interactive)
    global CRED_FILE
    CRED_FILE = Path(args.credential_file) if args.credential_file else None
    # The app's Cancel ends a share with SIGTERM; a closed terminal sends
    # SIGHUP. Both leave through the same finally as ^C does, so the
    # credential file and its folder go (fix review LOW).
    # Windows has no SIGHUP, and the tuple itself raised there before the
    # try below could catch it, so it is asked for by name.
    for number in (signal.SIGTERM, getattr(signal, "SIGHUP", None)):
        if number is None:
            continue
        try:
            signal.signal(number, _leave_on_signal)
        except (ValueError, OSError, AttributeError):
            pass
    clear_away_stale_credential_folders()
    # Read FIRST, before anything that could wait on the network.
    global PRE_READ_CREDENTIAL
    PRE_READ_CREDENTIAL = read_credential() if CRED_FILE is not None else None

    course = args.course
    course_dir = toolchain_paths.COURSES_DIR / course
    try:
        if reference_course.cannot_tell(course_dir):
            print(f"❌ Plantoir cannot tell whether {course} is kept for reference —")
            print(f"   {reference_course.why_cannot_tell(course_dir)}. Nothing was shared.")
            print(f"{REFUSED_MARKER} {code_word(course)} referenceCourse", flush=True)
            return 1
        if reference_course.is_reference(course_dir):
            print("❌ " + reference_course.refusal_sentence(reference_course.display_code(course_dir)))
            print(f"{REFUSED_MARKER} {code_word(course)} referenceCourse", flush=True)
            return 1

        year = args.year if args.year is not None else unit_plan_site.school_year(today())
        if args.new_password_waiting:
            forget_credential()
            return note_new_password(course, course_dir, year)
        token = os.getenv("CLOUDFLARE_API_TOKEN") or ""
        if not token:
            print("❌ No Cloudflare token was handed over, so nothing was shared.")
            return 1
        account = os.getenv("CLOUDFLARE_ACCOUNT_ID") or ""
        if not account:
            account = discover_cloudflare_account(token)
        if args.stop:
            return stop(course, course_dir, year, token, account)
        status = share(course, course_dir, year, args.protect, args.remove_password,
                       args.include_answer_keys, token, account, args.send_answer_keys_openly)
        if status != 0:
            forget_a_marker_that_never_shared(course_dir, year)
        return status
    except RuntimeError as error:
        if isinstance(error, deploy.CloudflareAccountFull):
            # The ruled words for a full account (#723, ruling 142).
            print(f"❌ {deploy.ACCOUNT_FULL_SENTENCE}")
            for line in deploy.ACCOUNT_FULL_ADVICE:
                print(f"   {line}")
        # Cloudflare's own words, which never carry the username or password:
        # neither is ever sent to its API.
        print(f" Cloudflare said: {error}")
        say_refused(course, "cloudflareSaidNo")
        if not args.stop and not args.new_password_waiting:
            forget_a_marker_that_never_shared(course_dir, args.year if args.year is not None
                                              else unit_plan_site.school_year(today()))
        return 1
    finally:
        forget_credential()
        PRE_READ_CREDENTIAL = None


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        forget_credential()
        sys.exit(130)
