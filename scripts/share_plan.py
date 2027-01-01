#!/usr/bin/env python3
"""
Share a course's unit plans to Cloudflare Pages, or stop sharing them (#709).

Run by `deploy.sh <CODE> --plans`, inside the website builder (and natively by
Windows' runtime), never by hand in the ordinary course of things:

    python3 /opt/scripts/share_plan.py --host-os mac --course <CODE>
        [--protect | --remove-password] [--include-answer-keys] [--year YYYY]
        [--stop] [--new-password-waiting | --new-password-not-saved]
        [--non-interactive]
    python3 /opt/scripts/share_plan.py --host-os mac --course <CODE>
        --put-back [--cancelled] [--do-not-wait] [--year YYYY]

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
import ntpath
import os
import secrets
import re
import shlex
import shutil
import signal
import socket
import ssl
import struct
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

import sys as _sys
_sys.path.insert(0, str(Path(__file__).resolve().parent))
import deploy  # noqa: E402
import https_trust  # noqa: E402
import machine_line  # noqa: E402
import reference_course  # noqa: E402
import stop_preview  # noqa: E402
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
# How far a share or a putting back has got (stopPutsBack.steps), and how a
# putting back ended (stopPutsBack.outcomes), #992.
STEP_MARKER = "PLANTOIR_PLAN_STEP:"
PUT_BACK_MARKER = "PLANTOIR_PLAN_PUT_BACK:"
# What the last look of a failed proof met (proof.aNewWebsite), for the log
# alone: without it nobody could say why the share of #1212 was not proved.
PROOF_MARKER = "PLANTOIR_PLAN_PROOF:"
# What Cloudflare's own name servers said of a new website's name, and after
# how long (proof.aNewWebsite.theNameFirst), for the log alone (#1245).
NAME_MARKER = "PLANTOIR_PLAN_NAME:"

# What fetch_address puts in its headers when the name did not resolve.
GONE_KEY = "x-plantoir-gone"

# What it puts there when the answer began and its page was cut off.
CUT_OFF_KEY = "x-plantoir-cut-off"

# What it puts there when the server refused the secure handshake.
REFUSED_HANDSHAKE_KEY = "x-plantoir-refused-handshake"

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
# out rather than given up on. The proof waits for its main address as long
# (proof.aNewWebsite, #1212).
NEW_PROJECT_SETTLED_SECONDS = 150
# The name servers the world is told to ask about pages.dev (its NS records,
# read 2027-01-01). They hold the names themselves and remember no answer
# (proof.aNewWebsite.theNameFirst, #1245).
PAGES_NAME_SERVERS = ("adi.ns.cloudflare.com", "karl.ns.cloudflare.com")
NAME_SERVER_PORT = 53
NAME_SERVER_SECONDS = 2
NAME_SERVER_TRIES = 2
# How long a share without a password looks at the copies on the list, only
# to take off it those that are closed.
TIDY_SECONDS = 4
PROOF_EVERY = 2
# How many answers in a row must agree before an address is called closed
# (#1087, each address counted by itself): while Cloudflare is slow, one of its servers can say an address is
# gone while another still answers with the plans.
AGREEING_ANSWERS = 3
NEW_PROJECT_SECONDS = 60
# Putting back after a stopped share (#992, stopPutsBack.seconds). A killed
# upload's copy appeared within 1.5 s or never (measured 2026-12-23), so ten
# quiet seconds; the main address gave the new version for up to 36 s and an
# error until 40 s, with up to 24 s of good answers between, so the minute is
# never ended early on agreeing answers.
PUT_BACK_QUIET_SECONDS = 10
PUT_BACK_EVERY = 1
PUT_BACK_ADDRESS_SECONDS = 60
PUT_BACK_ADDRESS_GIVE_UP_SECONDS = 90
# How long Cloudflare may go on not answering before Plantoir says so, and
# how long one putting back may go on acting without the website settling.
PUT_BACK_PATIENCE_SECONDS = 15
PUT_BACK_LONGEST_SECONDS = 120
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
    opener = https_trust.opener(_NoRedirect)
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
        if refused_the_handshake(error.reason):
            return None, {REFUSED_HANDSHAKE_KEY: "yes"}
        return None, {}
    except Exception:
        return None, {}


def refused_the_handshake(reason) -> bool:
    """Whether the server itself answered that it has no secure connection to
    give for this name (the TLS alert handshake_failure). A certificate this
    computer will not accept (a school's filter), a reset and a timeout are
    not that."""
    return isinstance(reason, ssl.SSLError) and "ALERT_HANDSHAKE_FAILURE" in (getattr(reason, "reason", None) or "")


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
    if count == 1:
        # One of the thing counted has a sentence of its own (ruling 211.F6).
        sentence = share_words()["refusalsOfOne"].get(key, sentence)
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


def make_project(token: str, account: str, course: str, year: int, note_name=None) -> dict:
    """A new project for this year, named with a fresh suffix; a name taken in
    this account (409) gets another suffix, at most NAME_TRIES times."""
    surname = deploy.get_or_prompt_teacher_last_name()
    last_error = None
    for _ in range(NAME_TRIES):
        name = unit_plan_site.project_name(course, year, surname, unit_plan_site.new_suffix())
        if note_name is not None:
            # On disk before it is asked for: a share killed at this instant
            # must not leave a project nothing names (#992).
            note_name(name)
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


# The kinds of record a name server's answer is made of (RFC 1035).
RECORD_ADDRESS = 1
RECORD_NAME_SERVER = 2
RECORD_OTHER_NAME = 5
RECORD_START_OF_ZONE = 6
# The mark of an answer given by a server that holds the name itself.
AUTHORITATIVE = 0x0400

# What Cloudflare's name servers say of a website's name.
NAME_PUBLISHED = "published"
NAME_NOT_PUBLISHED = "notPublished"
NAME_NOT_KNOWN = "couldNotAsk"


def name_question(number: int, host: str) -> bytes:
    """The question "what is the address of `host`?", as a name server reads
    it. It does not ask the server to ask anybody else."""
    question = struct.pack(">HHHHHH", number, 0, 1, 0, 0, 0)
    for label in host.rstrip(".").split("."):
        question += bytes([len(label)]) + label.encode("ascii")
    return question + b"\x00" + struct.pack(">HH", RECORD_ADDRESS, 1)


def read_name(message: bytes, place: int) -> tuple:
    """The name written at `place` in a message, and the place after it. A
    name may end by pointing at one written earlier."""
    labels = []
    after = None
    for _ in range(128):
        length = message[place]
        if length >= 0xC0:
            if after is None:
                after = place + 2
            place = ((length & 0x3F) << 8) | message[place + 1]
        elif length == 0:
            if after is None:
                after = place + 1
            return ".".join(labels), after
        else:
            labels.append(message[place + 1:place + 1 + length].decode("ascii"))
            place += 1 + length
    raise ValueError("a name that never ends")


def what_the_answer_says(message: bytes) -> tuple:
    """A name server's answer about a name: NAME_PUBLISHED when it gives an
    address, NAME_NOT_PUBLISHED when it says there is none, NAME_NOT_KNOWN
    otherwise, a "none" that is not Cloudflare's own word included; and the
    name servers it sends the asker on to, if it does."""
    _, flags, questions, answers, authorities, _ = struct.unpack(">HHHHHH", message[:12])
    code = flags & 0xF
    place = 12
    for _ in range(questions):
        _, place = read_name(message, place)
        place += 4
    says_none = code == 3
    sent_on_to = []
    for index in range(answers + authorities):
        _, place = read_name(message, place)
        kind, _, _, length = struct.unpack(">HHIH", message[place:place + 10])
        place += 10
        if index < answers:
            if code == 0 and kind in (RECORD_ADDRESS, RECORD_OTHER_NAME):
                return NAME_PUBLISHED, []
        elif kind == RECORD_START_OF_ZONE and code == 0:
            says_none = True
        elif kind == RECORD_NAME_SERVER and code == 0:
            sent_on_to.append(read_name(message, place)[0])
        place += length
    # Some networks answer in the name server's place, from a memory of their
    # own: their "no" is not Cloudflare's.
    if says_none and flags & AUTHORITATIVE:
        return NAME_NOT_PUBLISHED, []
    return NAME_NOT_KNOWN, sent_on_to


def ask_name_server(server: str, host: str) -> bytes | None:
    """One name server's own answer about `host`, None when it gives none. The
    question goes straight to the server, so nothing on the way remembers it."""
    for _ in range(NAME_SERVER_TRIES):
        number = secrets.randbelow(65536)
        try:
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as line:
                line.settimeout(NAME_SERVER_SECONDS)
                line.connect((server, NAME_SERVER_PORT))
                line.send(name_question(number, host))
                message = line.recv(4096)
        except OSError:
            continue
        if len(message) >= 12 and message[:2] == struct.pack(">H", number):
            return message
    return None


def what_name_servers_say(host: str, servers: tuple, may_be_sent_on: bool = True) -> str:
    """Every server that answers must give the name an address before it is
    called published: one of them can know it a moment before another."""
    found = NAME_NOT_KNOWN
    for server in servers:
        message = ask_name_server(server, host)
        if message is None:
            continue
        try:
            says, sent_on_to = what_the_answer_says(message)
        except (ValueError, IndexError, struct.error):
            continue
        if sent_on_to and may_be_sent_on:
            says = what_name_servers_say(host, tuple(sent_on_to), may_be_sent_on=False)
        if says == NAME_NOT_PUBLISHED:
            return NAME_NOT_PUBLISHED
        if says == NAME_PUBLISHED:
            found = NAME_PUBLISHED
    return found


def what_cloudflare_says_of_the_name(address: str) -> str:
    return what_name_servers_say(urllib.parse.urlsplit(address).hostname, PAGES_NAME_SERVERS)


def prove(address: str, protected: bool, credential: str | None, token: str, account: str, name: str,
          share_id: str, new_website_seconds: float = 0) -> tuple:
    """Returns the last look and the seconds waited; the look's `found` is
    PROVED when the share is proved. unitPlanning.share.proof: the address answers as this share promises,
    a path the share does not hold answers 404 from the worker, and the
    project says its current deployment runs the worker. Every check is
    retried together until all hold or PROOF_SECONDS pass, because the main
    address can go on answering the PREVIOUS deployment for a moment
    (measured up to 2.2 s): after Change Password the old deployment also
    answers 401 without a password, and only the new password's 200 tells
    the two apart.

    A website Cloudflare has only just made may not answer at all by then,
    and that is not a failed share (proof.aNewWebsite, #1212): while its
    address gives no answer of its own it is asked for up to
    `new_website_seconds`, which is 0 for one that has long been up. Any
    other answer after PROOF_SECONDS ends it.

    Such a website's address is not opened before Cloudflare's own name
    servers give its name an address (proof.aNewWebsite.theNameFirst, #1245).
    Opening it looks the name up the ordinary way, and "no address" is then
    remembered by this computer for up to half an hour: one look a moment too
    early, and every later one is answered from memory. When those servers
    cannot be asked (known after about 8 s at most), and for the last look of
    all, it is opened anyway."""
    start = now()
    longest = max(PROOF_SECONDS, new_website_seconds)
    may_open = new_website_seconds <= 0
    while True:
        if not may_open:
            name_says = what_cloudflare_says_of_the_name(address)
            waited = now() - start
            may_open = name_says != NAME_NOT_PUBLISHED or waited >= longest
            if not may_open:
                sleep(PROOF_EVERY)
                continue
            print(f"{NAME_MARKER} {name_says} {int(waited)}s", flush=True)
        look = _look_for_the_proof(address, protected, credential, token, account, name, share_id)
        waited = now() - start
        if look.found == PROVED:
            return look, waited
        if waited >= PROOF_SECONDS and (look.found != NOT_READY_YET or waited >= new_website_seconds):
            return look, waited
        sleep(PROOF_EVERY)


# What one look for the proof found.
PROVED = "proved"
NOT_READY_YET = "notReadyYet"
NOT_PROVED = "notProved"


class ProofLook:
    """One look for the proof: what it `found`, and for the log which
    question ended it (`asked`) and what it was `answered`."""

    def __init__(self, found: str, asked: str = "", answered: str = ""):
        self.found = found
        self.asked = asked
        self.answered = answered


def answer_for_the_log(status: int | None, headers: dict, share_id: str) -> str:
    """An answer in one word: its status or the kind of silence, whose share
    it came from, and whether it was cut off. Never an id or an address."""
    if status is not None:
        word = str(status)
    elif headers.get(GONE_KEY):
        word = "nameNotFound"
    elif headers.get(REFUSED_HANDSHAKE_KEY):
        word = "handshakeRefused"
    else:
        word = "noAnswer"
    share = headers.get("x-plantoir-share", "")
    if share:
        word += ",thisShare" if share == share_id else ",anotherShare"
    if headers.get(CUT_OFF_KEY):
        word += ",cutOff"
    return word


def not_the_proof(asked: str, status: int | None, headers: dict, share_id: str) -> ProofLook:
    """The look a fetch that did not give the proof ends (proof.aNewWebsite):
    NOT_READY_YET when nothing of the website answered (silence, a 5xx, or
    Cloudflare's own 404 for a website it does not serve yet), NOT_PROVED
    when something did."""
    found = NOT_PROVED
    if not headers.get("x-plantoir-share") and (status is None or status == 404 or status >= 500):
        found = NOT_READY_YET
    return ProofLook(found, asked, answer_for_the_log(status, headers, share_id))


def _look_for_the_proof(address: str, protected: bool, credential: str | None, token: str, account: str,
                        name: str, share_id: str) -> ProofLook:
    # Only an answer from THIS share's deployment counts (review M1): the
    # main address answers the previous one for a moment, and when the two
    # answer alike only the share's own header tells them apart.
    status, headers = fetch_address(address)
    if headers.get("x-plantoir-share", "") != share_id or headers.get(CUT_OFF_KEY):
        return not_the_proof("page", status, headers, share_id)
    if protected:
        challenge = headers.get("www-authenticate", "")
        if status != 401 or not challenge.lower().startswith("basic"):
            return not_the_proof("page", status, headers, share_id)
        status, headers = fetch_address(address, credential)
        if status != 200 or headers.get("x-plantoir-share", "") != share_id or headers.get(CUT_OFF_KEY):
            return not_the_proof("pageWithPassword", status, headers, share_id)
    elif status != 200:
        return not_the_proof("page", status, headers, share_id)
    status, headers = fetch_address(address + "plantoir-not-shared-" + secrets.token_hex(4), credential)
    if (status != 404 or headers.get("cache-control", "") != "no-store"
            or headers.get("x-plantoir-share", "") != share_id):
        return not_the_proof("pageNotShared", status, headers, share_id)
    try:
        project = cloudflare_api("GET", project_path(account, name), token, timeout=15)
    except Exception:
        # The website has answered as it should: that Cloudflare could not be
        # asked is no reason to put a good share back.
        return ProofLook(NOT_READY_YET, "cloudflaresRecord", "noAnswer")
    canonical = (project or {}).get("canonical_deployment") or {}
    if canonical.get("uses_functions") is not True:
        return ProofLook(NOT_PROVED, "cloudflaresRecord", "noWorker")
    return ProofLook(PROVED)


def what_cloudflare_says(token: str, account: str, name: str) -> str:
    """What Cloudflare's API answers about the project right now: "there" (its
    record), "gone" (a 404), or "unknown" (anything else, and no answer)."""
    try:
        cloudflare_api("GET", project_path(account, name), token, timeout=15)
        return "there"
    except RuntimeError as error:
        return "gone" if "error 404" in str(error) else "unknown"
    except Exception:
        return "unknown"


def network_is_up(token: str, account: str, name: str) -> bool:
    """Whether Cloudflare's API gives a definite answer about the project
    right now: its record, or that there is none. Asked only after a name did
    not resolve, because a computer that is offline can say that of every
    name."""
    return what_cloudflare_says(token, account, name) != "unknown"


class Turn:
    """One round of looks. Cloudflare's API is asked at most once in it,
    however many names do not resolve or refuse the handshake."""

    def __init__(self, token: str, account: str, name: str):
        self.token = token
        self.account = account
        self.name = name
        self.answer = None

    def cloudflare_says(self) -> str:
        if self.answer is None:
            self.answer = what_cloudflare_says(self.token, self.account, self.name)
        return self.answer

    def network_is_up(self) -> bool:
        return self.cloudflare_says() != "unknown"

    def project_is_gone(self) -> bool:
        return self.cloudflare_says() == "gone"


def what_the_address_says(address: str, turn: Turn) -> str:
    """What a visitor with no password meets, in one word: "opens" (a 200),
    "asks" (a 401), "noPage" (a 404), "gone" (522 or 530, or no such name
    while the network is up), "refused" (the server would not make a secure
    connection for the name, while Cloudflare says there is no such project),
    and "unknown" for everything else: no answer, a timeout, a school
    filter's 403, a 5xx, a lookup that failed."""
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
    if headers.get(REFUSED_HANDSHAKE_KEY) and turn.project_is_gone():
        return "refused"
    return "unknown"


# What counts as closed, and what as still open (watchedAddresses in the
# contract). Every other word means Plantoir does not know.
# A copy's own address answers 404 once Cloudflare has deleted the copy
# (measured); a main address has not been seen to, so there it is unknown.
PASSWORD_CLOSED_MAIN = ("asks", "gone")
PASSWORD_CLOSED_COPY = ("asks", "noPage", "gone")
PASSWORD_OPEN = ("opens",)
# A copy of a deleted project has no certificate any more, so nobody can open
# it. A new project's copies refuse in the same way BEFORE they open, so
# `wait_until_closed` counts it only once the project is settled.
STOP_CLOSED_COPY = ("noPage", "gone", "refused")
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

    def look(self, turn: Turn, start: float, settled_after: float = 0) -> None:
        looked_at = now()
        word = what_the_address_says(self.address, turn)
        if word == "refused" and looked_at - start < settled_after:
            word = "unknown"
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
            item.look(turn, start, silent_until)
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


def when_made(project: dict | None) -> dt.datetime | None:
    """The moment Cloudflare says a project was made, None when it does not
    say or it cannot be read."""
    made = str((project or {}).get("created_on") or "")
    if not made.endswith("Z"):
        return None
    try:
        return dt.datetime.strptime(made.removesuffix("Z")[:19], "%Y-%m-%dT%H:%M:%S").replace(tzinfo=dt.timezone.utc)
    except ValueError:
        return None


def made_no_later_than(project: dict | None, marker: dict) -> str:
    """The marker's `createdOn` for a Stop Sharing: when the project was made,
    or, when Cloudflare no longer says, what an earlier Stop Sharing wrote.
    With neither it is this moment, because a project being stopped now was
    made before now (watchedAddresses.aNewProject)."""
    moment = when_made(project)
    if moment is None and marker.get("state") == "stopping":
        moment = when_made({"created_on": marker.get("createdOn")})
    if moment is None:
        moment = utc_now()
    return moment.strftime("%Y-%m-%dT%H:%M:%SZ")


def seconds_until_settled(project: dict | None) -> float:
    """How long until a project is NEW_PROJECT_SETTLED_SECONDS old, by the
    moment Cloudflare says it was made. An age that cannot be read is never
    old enough: the whole time, counted from now."""
    moment = when_made(project)
    if moment is None:
        return NEW_PROJECT_SETTLED_SECONDS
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
        answer = machine_line.ask(
            "unitPlanLists", words["questionProtected"] if protected else words["question"],
            protected=protected)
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
    proves it; with no address there is nothing to wait for. Said before the
    launcher saves the password, which is the last thing a Change Password
    does, so the marker as it was is kept until then (#1153)."""
    path = marker_path(course_dir, year)
    marker = unit_plan_site.read_json_file(path) if path.exists() else None
    if not marker or not marker.get("address"):
        print(f"{PASSWORD_SAVED_MARKER} {code_word(course)} {year} notShared", flush=True)
        return 0
    set_the_record_aside(course_dir, year, {"phase": "asking", "marker": marker_text(path)})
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
    marker_before = marker_text(path)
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
        things = "1 thing" if len(problems) == 1 else f"{len(problems)} things"
        print(f"Plantoir found {things} to fix in {course}'s unit plans before they can be shared:")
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
    staging_root = Path(tempfile.mkdtemp(prefix=STAGING_PREFIX))
    # Everything a putting back needs, on disk before the first thing that
    # could need it (stopPutsBack.beforeFile, #992).
    before_share = {
        "phase": "asking", "share": share_id, "marker": marker_before,
        "asked": "protected" if protected else "open", "staging": str(staging_root),
    }
    unfinished = share_to_finish(read_before(course_dir, year))
    if unfinished is not None:
        before_share["unfinished"] = unfinished
    write_before(course_dir, year, before_share)
    old_cwd = os.getcwd()
    try:
        public = staging_root / "public"
        if not confirm_the_share(course, year, listing, settled, protected, include_answer_keys):
            print(share_words()["openShareLists"]["declined"])
            print(f"{REFUSED_MARKER} {code_word(course)} notConfirmed", flush=True)
            leave_nothing_due(course_dir, year, before_share)
            return 0
        say_step(course, "sending")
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
            word = "keysHeldBackUnattendedOne" if held == 1 else "keysHeldBackUnattended"
            print("🔒 " + share_words()["openShareLists"][word].replace("{n}", str(held)),
                  flush=True)
        choices = unit_plan_site.kept_choices(chosen, listing)
        staged = unit_plan_site.stage(planning_dir, public, unit_plan_site.bundled_assets_dir(),
                                      include_answer_keys, settled=settled)
        keys_in = staged.answer_keys_shared > 0

        project_is_new = True
        if marker and marker.get("name"):
            name = marker["name"]
            before_share.update(website_before(token, account, name))
        before_share["phase"] = "sending"

        def note_name(chosen: str) -> None:
            before_share.update({"name": chosen, "projectWasThere": False, "live": None})
            write_before(course_dir, year, before_share)

        if marker and marker.get("name"):
            write_before(course_dir, year, before_share)
            remade = deploy.remake_pages_project_if_gone(token, account, name)
            project_is_new = remade is not None
            project = remade or wait_for_project(token, account, name)
        else:
            project = make_project(token, account, course, year, note_name)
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
        plans = "1 unit plan" if staged.units == 1 else f"{staged.units} unit plans"
        print(f" Sending {plans} to Cloudflare Pages…", flush=True)
        if project_is_new:
            # wait_for_project saw the project's record; the upload is
            # answered by another part of Cloudflare, later still (#1072).
            deploy.wait_until_new_project_takes_uploads(token, account, name)
        deploy_to_cloudflare(public, name, token, account, share_message(share_id))
    finally:
        os.chdir(old_cwd)
        shutil.rmtree(staging_root, ignore_errors=True)
        credential_kept = credential
        credential = None
        forget_credential()

    look, waited = prove(address, protected, credential_kept, token, account, name, share_id,
                         new_website_seconds=seconds_until_settled(project))
    credential_kept = None
    if look.found != PROVED:
        print(f"{PROOF_MARKER} {code_word(course)} {look.asked} {look.answered} {int(waited)}s", flush=True)
        # Ruling 204: put back as it was, and the older copy never removed.
        raise NotProved(protected)
    older = older_deployments(token, account, name)
    record = {
        "name": name,
        "subdomain": subdomain,
        "address": address,
        "year": year,
        # A password is not called on until every copy's own address is seen
        # to be closed as well, so a Cancel from here to there leaves the
        # share unfinished (interruptionCases, #1087).
        "state": "sending" if protected else "shared",
        "asked": "protected" if protected else "open",
        "protected": False,
        "failClosed": fail_closed,
        "answerKeys": "in" if keys_in else "out",
        "answerKeysLeftOut": 0 if keys_in else staged.answer_keys_left_out,
        "lastShared": utc_now_text(),
        "units": staged.units,
        # Counted before the deletes, so a Cancel during them leaves the bar
        # saying an older copy may still answer (review M2).
        "oldCopies": 1 if older is None else len(older),
        "documentsShared": staged.documents_shared,
        "documentsHeldBack": staged.documents_held_back,
    }
    # A new password waiting for a share stops waiting now that the address
    # is proved (changePasswordCases).
    record.update(carried(marker, choices, proven=True))
    if to_look_at:
        record["notSeenClosed"] = to_look_at
    # The point of no return (#992): the copies before this one go next, so
    # from here a stopped share is finished and no longer taken back.
    closing = {
        "phase": "closing", "share": share_id, "protected": protected, "record": record,
        "wasOpen": bool((marker or {}).get("address")) and (marker or {}).get("protected") is not True,
        "createdOn": (project or {}).get("created_on"),
    }
    write_before(course_dir, year, closing)
    say_step(course, "tooLateToCancel")
    return finish_share(course, course_dir, year, closing, older, token, account)


def finish_share(course: str, course_dir: Path, year: int, closing: dict, older: list | None,
                 token: str, account: str) -> int:
    """What is left once the address has given its proof: the copies
    before this one are deleted and watched until they are closed, and the
    share is called what it is. Run by the share itself, and by --put-back
    for a share that was ended here (stopPutsBack.phases.closing)."""
    path = marker_path(course_dir, year)
    record = closing["record"]
    protected = closing["protected"]
    name = record["name"]
    address = record["address"]
    project = {"created_on": closing.get("createdOn")}
    write_marker(path, record)
    if older is None or older or record.get("notSeenClosed"):
        say_step(course, "closingOlderCopy")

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
        was_open = closing["wasOpen"]
        watched = [Watched(address, PASSWORD_CLOSED_MAIN, PASSWORD_OPEN, settles=was_open)]
        for copy in record.get("notSeenClosed") or []:
            if copy != address:
                watched.append(Watched(copy, PASSWORD_CLOSED_COPY, PASSWORD_OPEN))
        remaining = wait_until_closed(watched, MAIN_GIVE_UP_SECONDS if was_open else CLOSE_SECONDS,
                                      token, account, name, silent_until=seconds_until_settled(project))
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
        shown_protected = not remaining and all_listed
        if shown_protected:
            record["state"] = "shared"
            record["protected"] = True
        if still_open:
            record["stillOpen"] = still_open
            if all_listed:
                # The open addresses are all that is missing, so the app may
                # call the plans protected once it sees them closed
                # (unitPlanning.share.lookAgain).
                record["provedProtected"] = True
            write_marker(path, record)
            forget_before(course_dir, year)
            say_still_open(course)
            return 1
    elif record.get("notSeenClosed"):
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
    forget_before(course_dir, year)
    if protected and not shown_protected:
        say_refused(course, "notProtectedYet")
        return 1
    if old_copies:
        print("⚠️ " + share_words()["refusals"]["oldCopyStillThere"])
    print(f"✅ Shared {course}'s unit plans for {unit_plan_site.year_label(year)}: {address}")
    print(f"{SHARED_MARKER} {code_word(course)} {year} {address} "
          f"protected:{'yes' if shown_protected else 'no'} failClosed:{'yes' if record['failClosed'] else 'no'} "
          f"answerKeys:{record['answerKeys']} units:{record['units']} oldCopies:{old_copies} "
          f"documents:{record['documentsShared']} heldBack:{record['documentsHeldBack']}", flush=True)
    return 0


# ----------------------------------------------------------------- put back

# The staged copy's folder, so a putting back removes nothing named otherwise.
STAGING_PREFIX = "plantoir-plans-"
PROCESSES = Path("/proc")
# The working folder's own copy, as its launcher names it on Windows.
THIS_PROGRAM = os.path.abspath(__file__)


class NotPutBack(Exception):
    """Plantoir could not see the website as it was before the share."""


class StillInUse(NotPutBack):
    """A program of the stopped share would not end, or what still runs could
    not be read. Nothing was asked of Cloudflare, so it is not the cause."""


class NotProved(Exception):
    """The new version was sent, and its address did not give this share's
    own answers in the time `prove` gives it (ruling 204)."""

    def __init__(self, protected: bool):
        super().__init__("the address did not prove the share")
        self.protected = protected


def put_back_what_was_not_proved(course: str, course_dir: Path, year: int, token: str, account: str,
                                 protected: bool) -> None:
    """A share never proved is put back at once, and says why and what to do
    (ruling 274.4). The Planning tab says it is as it was until the next share,
    as after a power cut: the teacher did not stop it.
    The trail keeps why, whether or not it could be put back."""
    if put_back(course, course_dir, year, token, account) == 0:
        why, *what_to_do = share_words()["words"]["addressNotChecked"].split("\n\n")
        print("❌ " + why)
        for paragraph in what_to_do:
            print("   " + paragraph)
    print(f"{REFUSED_MARKER} {code_word(course)} {'notProtectedYet' if protected else 'notAnsweringYet'}", flush=True)


def share_message(share_id: str) -> str:
    """What a share's copy carries at Cloudflare, so that only its own copy
    is ever taken back: another computer's share is left alone."""
    return "Plantoir share " + share_id


def before_path(course_dir: Path, year: int) -> Path:
    return course_dir / ".cloudflare_sites" / f"plans-{int(year)}.before"


def read_before(course_dir: Path, year: int) -> dict | None:
    path = before_path(course_dir, year)
    return unit_plan_site.read_json_file(path) if path.exists() else None


def write_before(course_dir: Path, year: int, data: dict) -> None:
    write_marker(before_path(course_dir, year), data)


def forget_before(course_dir: Path, year: int) -> None:
    try:
        before_path(course_dir, year).unlink()
    except FileNotFoundError:
        pass


def kept_before_path(course_dir: Path, year: int) -> Path:
    """Where a record an earlier share left waits while a Stop Sharing or a
    Change Password has one of its own in its place (#1153)."""
    return course_dir / ".cloudflare_sites" / f"plans-{int(year)}.before-kept"


def set_the_record_aside(course_dir: Path, year: int, data: dict) -> None:
    """Writes `data` as the year's record, for a Stop Sharing or a Change
    Password. One an earlier share left is kept beside it, byte for byte."""
    kept = kept_before_path(course_dir, year)
    record = before_path(course_dir, year)
    if (read_before(course_dir, year) or {}).get("phase") != "stopping":
        if record.exists():
            restore_marker(kept, marker_text(record))
        else:
            restore_marker(kept, None)
    write_before(course_dir, year, data)


def bring_the_record_back(course_dir: Path, year: int) -> None:
    """The year's record as it was before `set_the_record_aside`."""
    try:
        os.replace(kept_before_path(course_dir, year), before_path(course_dir, year))
    except FileNotFoundError:
        forget_before(course_dir, year)


def forget_every_record(course_dir: Path, year: int) -> None:
    restore_marker(kept_before_path(course_dir, year), None)
    forget_before(course_dir, year)


def take_the_note_back(course_dir: Path, year: int) -> None:
    """A Change Password ended before its password was saved: the marker says
    again what it said before."""
    before = read_before(course_dir, year)
    if (before or {}).get("phase") == "asking":
        restore_marker(marker_path(course_dir, year), before.get("marker"))
        bring_the_record_back(course_dir, year)


def share_to_finish(before: dict | None) -> dict | None:
    """A share stopped after ITS point of no return, still to be finished
    when the next one begins. That one does the same work once it is proved;
    stopped before then, it hands this back."""
    if (before or {}).get("phase") == "closing":
        return before
    return (before or {}).get("unfinished")


def leave_nothing_due(course_dir: Path, year: int, before: dict) -> None:
    """After everything is as it was before the share: its record goes, or
    gives way to the share that was still to be finished then."""
    unfinished = share_to_finish(before)
    if unfinished is None:
        forget_before(course_dir, year)
    else:
        write_before(course_dir, year, unfinished)


def marker_text(path: Path) -> str | None:
    """The marker's exact text, None when there is none."""
    try:
        return path.read_bytes().decode("utf-8", errors="surrogateescape")
    except FileNotFoundError:
        return None


def restore_marker(path: Path, text: str | None) -> None:
    """The marker byte for byte as it was, or none when there was none."""
    if text is None:
        try:
            path.unlink()
        except FileNotFoundError:
            pass
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name("." + path.name + ".tmp")
    temporary.write_bytes(text.encode("utf-8", errors="surrogateescape"))
    try:
        os.chmod(temporary, 0o600)
    except OSError:
        pass
    os.replace(temporary, path)


def say_step(course: str, step: str) -> None:
    """One line for the app's sheet to go by (stopPutsBack.steps)."""
    print(f"{STEP_MARKER} {code_word(course)} {step}", flush=True)


def website_before(token: str, account: str, name: str) -> dict:
    """What a putting back returns the website to: whether the project is
    there, and which copy is live. A share that cannot learn this sends
    nothing, because it could not be taken back."""
    try:
        project = cloudflare_api("GET", project_path(account, name), token, timeout=15)
    except RuntimeError as error:
        if "error 404" not in str(error):
            raise
        return {"name": name, "projectWasThere": False, "live": None}
    except Exception as error:
        raise RuntimeError(f"no answer ({error})") from error
    canonical = (project or {}).get("canonical_deployment") or {}
    return {"name": name, "projectWasThere": True, "live": canonical.get("id")}


def words_of_process(number: int) -> list:
    try:
        raw = (PROCESSES / str(number) / "cmdline").read_bytes()
    except OSError:
        return []
    words = []
    for word in raw.split(b"\0"):
        words.append(word.decode("utf-8", errors="replace"))
    return words


def parent_of_process(number: int) -> int | None:
    try:
        status = (PROCESSES / str(number) / "stat").read_text(encoding="utf-8", errors="replace")
        # The name in brackets may hold spaces and brackets of its own.
        return int(status.rpartition(")")[2].split()[1])
    except (OSError, ValueError, IndexError):
        return None


def is_a_share_of(words: list, course: str, other_work_too: bool = False) -> bool:
    """Whether a process's words are share_plan.py sharing THIS course: not a
    putting back, or another course's share. A Stop Sharing or a Change
    Password counts only with `other_work_too`: after a Cancel, which is of
    whatever ran, and never for a later try (#1153)."""
    is_this_program = False
    for word in words[:3]:
        if word.endswith("share_plan.py"):
            is_this_program = True
    if not is_this_program:
        return False
    if "--put-back" in words:
        return False
    if not other_work_too and ("--stop" in words or "--new-password-waiting" in words):
        return False
    for index in range(len(words) - 1):
        if words[index] == "--course" and words[index + 1] == course:
            return True
    return False


def words_of_windows_command(command_line: str) -> list:
    """A Windows command line's words, quotes taken off and every backslash
    kept. Empty when a quote is never closed."""
    reader = shlex.shlex(command_line, posix=True, punctuation_chars=False)
    reader.whitespace_split = True
    reader.commenters = ""
    reader.escape = ""
    reader.quotes = '"'
    try:
        return list(reader)
    except ValueError:
        return []


def runs_this_very_program(words: list) -> bool:
    """Whether a Windows command runs this working folder's own copy of
    share_plan.py. Windows' list is the whole computer's, and another working
    folder may hold the same course; the launcher names the program by its
    full path in the folder's .toolchain. Any other spelling is a no."""
    own = ntpath.normcase(ntpath.normpath(THIS_PROGRAM))
    for word in words[:3]:
        if word.endswith("share_plan.py"):
            return ntpath.normcase(ntpath.normpath(word)) == own
    return False


def what_is_left_on_windows(course: str, staging: str | None, other_work_too: bool = False) -> dict:
    """The same processes from Windows' own list (stop_preview's reader,
    empty on any other platform), each with when it started. The app ends the
    whole tree before it starts a putting back, so this finds what outlived
    that, or outlived the app itself. The list has no working folders:
    wrangler is known by the staged folder in its command line, whose name is
    random for each share. StillInUse when the list could not be read."""
    if staging and not ntpath.basename(staging).startswith(STAGING_PREFIX):
        staging = None
    try:
        listed = stop_preview.read_windows_processes()
    except stop_preview.ProcessListUnreadable as error:
        raise StillInUse("what is still running could not be read") from error
    processes = {}
    for process in listed:
        if process["pid"] != os.getpid():
            processes[process["pid"]] = process
    left = set()
    for number, process in processes.items():
        command_line = process["commandLine"]
        words = words_of_windows_command(command_line)
        if runs_this_very_program(words) and is_a_share_of(words, course, other_work_too):
            left.add(number)
        elif staging and stop_preview.command_names_directory(command_line, staging):
            left.add(number)
    found_more = True
    while found_more:
        found_more = False
        for number, process in processes.items():
            parent = process["ppid"]
            if number in left or parent not in left:
                continue
            # Windows keeps the number of a parent that has gone, and gives
            # numbers out again: a process older than its "parent" is not
            # its child, and is never ended. Nor is one when Windows does not
            # say when either began (0).
            started = process["started"]
            parent_started = processes[parent]["started"]
            if started <= 0 or parent_started <= 0 or started < parent_started:
                continue
            left.add(number)
            found_more = True
    return {number: processes[number]["started"] for number in sorted(left)}


def what_is_left_of_the_share(course: str, staging: str | None, other_work_too: bool = False) -> dict:
    """The processes of a stopped share still running in this builder: the
    program itself, all it started, and anything still working in its staged
    folder (wrangler, once its parent has gone). Windows has no /proc: its
    own process list is read instead, and only there is each one's value when
    it started, None here."""
    try:
        names = os.listdir(PROCESSES)
    except OSError:
        return what_is_left_on_windows(course, staging, other_work_too)
    parents = {}
    left = set()
    for entry in names:
        if not entry.isdigit() or int(entry) == os.getpid():
            continue
        number = int(entry)
        parents[number] = parent_of_process(number)
        if is_a_share_of(words_of_process(number), course, other_work_too):
            left.add(number)
            continue
        if staging:
            try:
                works_in = os.readlink(PROCESSES / entry / "cwd")
            except OSError:
                continue
            if works_in == staging or works_in.startswith(staging + "/"):
                left.add(number)
    found_more = True
    while found_more:
        found_more = False
        for number, parent in parents.items():
            if parent in left and number not in left:
                left.add(number)
                found_more = True
    return dict.fromkeys(sorted(left))


def end_what_is_left(course: str, staging: str | None, other_work_too: bool = False) -> None:
    start = now()
    while True:
        left = what_is_left_of_the_share(course, staging, other_work_too)
        if not left:
            return
        if now() - start >= PUT_BACK_PATIENCE_SECONDS:
            raise StillInUse("the stopped share is still running")
        for number, started in left.items():
            if started is None:
                stop_preview.stop_one(number, getattr(signal, "SIGKILL", signal.SIGTERM))
            else:
                stop_preview.stop_the_one_listed(number, started)
        sleep(0.1)


def remove_staged_folder(staging: str | None) -> None:
    """A share killed outright leaves its staged copy of the plans behind."""
    if staging and Path(staging).name.startswith(STAGING_PREFIX):
        shutil.rmtree(staging, ignore_errors=True)


def copies_of_this_share(deployments: list, share_id: str) -> list:
    ids = []
    for deployment in deployments:
        details = (deployment.get("deployment_trigger") or {}).get("metadata") or {}
        if deployment.get("id") and details.get("commit_message") == share_message(share_id):
            ids.append(deployment["id"])
    return ids


def take_back_once(token: str, account: str, before: dict) -> tuple[bool, bool]:
    """One look at the website, and whatever it calls for. Returns whether
    anything had to be done, and whether the new version was the live one.
    Raises when Cloudflare does not answer or refuses, and NotPutBack when
    what is there is neither the version before nor this share's."""
    name = before["name"]
    live_before = before.get("live")
    try:
        project = cloudflare_api("GET", project_path(account, name), token, timeout=15)
    except RuntimeError as error:
        if "error 404" not in str(error):
            raise
        if live_before is None:
            return False, False
        raise NotPutBack("the website is not in this account")
    deployments = cloudflare_api("GET", project_path(account, name) + "/deployments", token, timeout=15) or []
    canonical = ((project or {}).get("canonical_deployment") or {}).get("id")
    ours = copies_of_this_share(deployments, before["share"])
    was_live = canonical is not None and canonical in ours
    if live_before is None:
        # Nothing was live before, and Cloudflare never deletes the live
        # copy, so the project goes: only while every copy in it is this
        # share's own.
        if len(ours) != len(deployments) or (canonical is not None and not was_live):
            raise NotPutBack("another copy is there")
        if before.get("projectWasThere") and not ours:
            return False, False
        cloudflare_api("DELETE", project_path(account, name), token, timeout=60)
        return True, was_live
    if was_live:
        cloudflare_api("POST", project_path(account, name) + f"/deployments/{live_before}/rollback", token,
                       timeout=60)
        return True, True
    if canonical != live_before:
        raise NotPutBack("another copy is live")
    for copy in ours:
        cloudflare_api("DELETE", project_path(account, name) + f"/deployments/{copy}?force=true", token, timeout=60)
    return bool(ours), False


def take_back(course: str, token: str, account: str, before: dict, quiet_seconds: float) -> float | None:
    """Takes this share's copy back until Cloudflare's own record has shown
    the website as it was for `quiet_seconds`. Returns the moment it was put
    back when the new version had been live, None when it never was."""
    start = now()
    quiet_since = start
    answered = start
    put_back_at = None
    while True:
        try:
            acted, was_live = take_back_once(token, account, before)
        except NotPutBack:
            raise
        except Exception as error:
            # No answer is not "nothing there": the quiet starts again.
            quiet_since = None
            if now() - answered >= PUT_BACK_PATIENCE_SECONDS:
                raise NotPutBack(str(error)) from error
        else:
            answered = now()
            if was_live:
                if put_back_at is None:
                    say_step(course, "newVersionWasLive")
                put_back_at = answered
            if acted or quiet_since is None:
                quiet_since = answered
            if not acted and answered - quiet_since >= quiet_seconds:
                return put_back_at
        if now() - start >= PUT_BACK_LONGEST_SECONDS:
            raise NotPutBack("the website did not settle")
        sleep(PUT_BACK_EVERY)


def gives_the_version_before(before: dict, marker: dict, address: str, token: str, account: str) -> bool:
    """Whether the address answers as it did before the share, and not from
    this share's copy. An answer Plantoir cannot read is a no."""
    status, headers = fetch_address(address)
    if headers.get("x-plantoir-share", "") == before["share"]:
        return False
    if before.get("live") is None:
        # The project is gone, or holds nothing.
        if headers.get(GONE_KEY):
            return network_is_up(token, account, before["name"])
        return status == 404 or status in GONE_STATUSES
    if marker.get("protected") is True:
        return status == 401
    return status in (200, 401)


def wait_out_the_minute(before: dict, marker: dict, address: str, put_back_at: float,
                        token: str, account: str) -> None:
    """The main address is watched for the whole minute after the putting
    back, whatever it says meanwhile, and has to end it on agreeing answers
    from the version before."""
    agreeing = 0
    while True:
        if gives_the_version_before(before, marker, address, token, account):
            agreeing += 1
        else:
            agreeing = 0
        waited = now() - put_back_at
        if waited >= PUT_BACK_ADDRESS_SECONDS and agreeing >= AGREEING_ANSWERS:
            return
        if waited >= PUT_BACK_ADDRESS_GIVE_UP_SECONDS:
            raise NotPutBack("the address does not give the version before")
        sleep(PROOF_EVERY)


def say_not_put_back(course: str, year: int, before: dict, still_in_use: bool = False) -> None:
    words = share_words()["words"]
    may_open = "password" if before.get("asked") == "protected" else "anyone"
    print("❌ " + words["notPutBackTitle"])
    print("   " + words["notPutBackPassword" if may_open == "password" else "notPutBackOpen"])
    cause = " cause:stillInUse" if still_in_use else ""
    if not still_in_use:
        print("   " + words["notPutBackAdvice"])
    print(f"{PUT_BACK_MARKER} {code_word(course)} {year} notPutBack mayOpen:{may_open}{cause}", flush=True)


def say_put_back(course: str, year: int, outcome: str) -> None:
    print(f"{PUT_BACK_MARKER} {code_word(course)} {year} {outcome}", flush=True)


def put_back(course: str, course_dir: Path, year: int, token: str, account: str,
             cancelled: bool = False, wait: bool = True) -> int:
    """unitPlanning.share.stopPutsBack: after a share was stopped, by Cancel,
    by Quit or by a power cut, ends what is left of it and leaves the
    address, the password protection and the marker exactly as before it
    began. Relies on nothing the stopped share did on its way out. Says
    `putBack` only for what it has seen; otherwise the record stays, for the
    next try. The one function a later try calls, whoever makes it."""
    before = read_before(course_dir, year)
    try:
        end_what_is_left(course, (before or {}).get("staging"), cancelled)
    except StillInUse:
        if before is None or before.get("phase") not in ("asking", "sending"):
            before = {"asked": "open"}
        say_not_put_back(course, year, before, still_in_use=True)
        return 1
    # Read again: the share may have gone on until it was ended just now.
    before = read_before(course_dir, year)
    phase = (before or {}).get("phase")
    if phase == "asking":
        # Nothing had been asked of Cloudflare.
        remove_staged_folder(before.get("staging"))
        restore_marker(marker_path(course_dir, year), before.get("marker"))
        if kept_before_path(course_dir, year).exists():
            bring_the_record_back(course_dir, year)
        else:
            leave_nothing_due(course_dir, year, before)
        say_put_back(course, year, "nothingToPutBack")
        return 0
    if phase == "stopping":
        # The delete was on its way: nothing deleted can be put back, so the
        # Stop Sharing is finished instead (otherPlanWork, #1153).
        say_step(course, "tooLateToCancel")
        return stop(course, course_dir, year, token, account, before.get("marker"))
    if phase == "closing":
        # Said again, so the sheet shows a share being finished.
        say_step(course, "tooLateToCancel")
        older = older_deployments(token, account, before["record"]["name"])
        return finish_share(course, course_dir, year, before, older, token, account)
    if phase == "putBack":
        return look_once_more(course, course_dir, year, token, account, before)
    if phase != "sending":
        say_put_back(course, year, "nothingToPutBack")
        return 0
    if cancelled and before.get("cancelled") is not True:
        before["cancelled"] = True
        write_before(course_dir, year, before)
    say_step(course, "puttingBack")
    remove_staged_folder(before.get("staging"))
    try:
        marker = json.loads(before.get("marker") or "{}")
    except ValueError:
        marker = {}
    try:
        put_back_at = take_back(course, token, account, before, PUT_BACK_QUIET_SECONDS)
        if put_back_at is not None and wait:
            subdomain = marker.get("subdomain")
            if not subdomain:
                during = unit_plan_site.read_json_file(marker_path(course_dir, year)) or {}
                subdomain = during.get("subdomain")
            if subdomain:
                wait_out_the_minute(before, marker, f"https://{subdomain}/", put_back_at, token, account)
    except NotPutBack:
        say_not_put_back(course, year, before)
        return 1
    restore_marker(marker_path(course_dir, year), before.get("marker"))
    if share_to_finish(before) is not None:
        leave_nothing_due(course_dir, year, before)
    else:
        before["phase"] = "putBack"
        before["lookOnceMore"] = True
        write_before(course_dir, year, before)
    say_put_back(course, year, "putBack")
    return 0


def look_once_more(course: str, course_dir: Path, year: int, token: str, account: str, before: dict) -> int:
    """At the next opening after a putting back: one look for a copy that
    appeared later than any measured. Nothing found, or no answer, changes
    nothing a teacher was told."""
    if before.get("lookOnceMore") is True:
        try:
            deployments = cloudflare_api("GET", project_path(account, before["name"]) + "/deployments", token,
                                         timeout=15)
        except RuntimeError as error:
            deployments = [] if "error 404" in str(error) else None
        except Exception:
            deployments = None
        if deployments is None:
            say_put_back(course, year, "nothingToPutBack")
            return 0
        if copies_of_this_share(deployments, before["share"]):
            before["phase"] = "sending"
            before.pop("lookOnceMore")
            write_before(course_dir, year, before)
            return put_back(course, course_dir, year, token, account)
        before.pop("lookOnceMore")
        if before.get("cancelled") is True:
            forget_before(course_dir, year)
        else:
            # Kept for its one line in the Planning tab until the next share.
            write_before(course_dir, year, before)
    say_put_back(course, year, "nothingToPutBack")
    return 0


def put_back_after_a_failure(course: str, course_dir: Path, year: int, token: str, account: str) -> None:
    """A share that failed before its point of no return is taken back by the
    share itself. The teacher has just been told that it failed, so nothing
    more is said of it later."""
    before = read_before(course_dir, year)
    if before is None:
        return
    if before.get("phase") == "asking":
        leave_nothing_due(course_dir, year, before)
    elif before.get("phase") == "sending":
        put_back(course, course_dir, year, token, account, cancelled=True)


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


def stop(course: str, course_dir: Path, year: int, token: str, account: str,
         marker_before: str | None = None) -> int:
    """unitPlanning.share.stopSharing: stopped is said only once every address
    (the main one, and each copy's own) was fetched and is closed (review M5,
    #1087). A delete Cloudflare answers with 404 proves nothing on its own:
    the token may now reach another account, and the site in the first one is
    still up. No file is written until Cloudflare is about to be told to
    delete, so a Cancel before then leaves everything as it was, and from
    then on the stop is finished (stopPutsBack.otherPlanWork, #1153).
    `marker_before` is the marker's text from before a stop being finished."""
    path = marker_path(course_dir, year)
    marker = unit_plan_site.read_json_file(path) if path.exists() else None
    if marker_before is None and (read_before(course_dir, year) or {}).get("phase") == "stopping":
        # Left by a stop that a power cut ended: this one is not that one.
        forget_every_record(course_dir, year)
    if not marker or not marker.get("name"):
        if marker_before is not None:
            forget_every_record(course_dir, year)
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
        # A stop being finished keeps its marker and its record: Cloudflare
        # did not say whether the delete had reached it.
        say_stop_failed(course, year, address)
        return 1
    copies = []
    for copy in merged(copies_to_look_at(marker), listed):
        if copy != address:
            copies.append(copy)
    text_before = marker_before if marker_before is not None else marker_text(path)
    set_the_record_aside(course_dir, year, {"phase": "stopping", "marker": text_before})
    say_step(course, "tooLateToCancel")
    stopping = dict(marker)
    stopping["state"] = "stopping"
    stopping["address"] = address
    # Cloudflare has no record to ask once the project is gone, so Try Again
    # and the app's own look read its age here.
    stopping["createdOn"] = made_no_later_than(project, marker)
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
        restored = json.loads(text_before)
        if copies:
            restored["notSeenClosed"] = copies
        write_marker(path, restored)
        bring_the_record_back(course_dir, year)
        say_stop_failed(course, year, address)
        return 1
    # The project is gone, so there is no share left to put back (#992).
    restore_marker(kept_before_path(course_dir, year), None)
    # A stop that cannot tell keeps the marker, the row and the saved
    # password (fix review M2).
    watched = [Watched(address, STOP_CLOSED_MAIN, STOP_OPEN, settles=True)]
    for copy in copies:
        watched.append(Watched(copy, STOP_CLOSED_COPY, STOP_OPEN))
    remaining = wait_until_closed(watched, MAIN_GIVE_UP_SECONDS, token, account, name,
                                  silent_until=seconds_until_settled({"created_on": stopping["createdOn"]}))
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
        forget_before(course_dir, year)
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
    forget_before(course_dir, year)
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
    parser.add_argument("--put-back", action="store_true",
                        help="After a stopped share: end what is left of it and put everything back as it was (#992).")
    parser.add_argument("--cancelled", action="store_true",
                        help="With --put-back: the teacher stopped the share, so the Planning tab says nothing of it.")
    parser.add_argument("--do-not-wait", action="store_true",
                        help="With --put-back: do not wait out the minute the address may take (Quit).")
    parser.add_argument("--non-interactive", action="store_true")
    parser.add_argument("--send-answer-keys-openly", action="store_true",
                        help="With --non-interactive and no password: send the answer keys the lists settle in Shared.")
    parser.add_argument("--new-password-waiting", action="store_true",
                        help="Change Password saved a new password and shared nothing (#833): say so in the year's marker.")
    parser.add_argument("--new-password-not-saved", action="store_true",
                        help="The launcher could not save the new password: take the note in the marker back (#1153).")
    parser.add_argument("--credential-file", default=None,
                        help="The file the launcher left the username and password in (a path, never the secret).")
    args = parser.parse_args(argv)
    deploy.NON_INTERACTIVE = bool(args.non_interactive)
    global CRED_FILE
    CRED_FILE = Path(args.credential_file) if args.credential_file else None
    # The app's Cancel types ^C and then runs --put-back (#992). A SIGTERM or
    # a closed terminal's SIGHUP that does reach this program (one sent to
    # deploy.sh alone does not: measured 2026-12-23) leaves
    # through the same finally as ^C does, so the credential file and its folder go (fix review LOW).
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
            for line in reference_course.cannot_tell_lines(course_dir, course, "Nothing was shared."):
                print(line)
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
        if args.new_password_not_saved:
            take_the_note_back(course_dir, year)
            return 0
        token = os.getenv("CLOUDFLARE_API_TOKEN") or ""
        if not token:
            print("❌ No Cloudflare token was handed over, so nothing was shared.")
            return 1
        account = os.getenv("CLOUDFLARE_ACCOUNT_ID") or ""
        if not account:
            account = discover_cloudflare_account(token)
        if args.stop:
            return stop(course, course_dir, year, token, account)
        if args.put_back:
            return put_back(course, course_dir, year, token, account, args.cancelled, not args.do_not_wait)
        stopped_in = (read_before(course_dir, year) or {}).get("phase")
        if stopped_in == "sending":
            # A share stopped earlier is put back before anything is shared.
            if put_back(course, course_dir, year, token, account) != 0:
                return 1
        try:
            status = share(course, course_dir, year, args.protect, args.remove_password,
                           args.include_answer_keys, token, account, args.send_answer_keys_openly)
        except NotProved as unproved:
            put_back_what_was_not_proved(course, course_dir, year, token, account, unproved.protected)
            forget_a_marker_that_never_shared(course_dir, year)
            return 1
        if status != 0:
            put_back_after_a_failure(course, course_dir, year, token, account)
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
        if not args.stop and not args.new_password_waiting and not args.put_back:
            put_back_after_a_failure(course, course_dir, year, token, account)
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
