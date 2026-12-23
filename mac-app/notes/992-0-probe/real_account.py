#!/usr/bin/env python3
"""The one real-account observation of #992 3j-0 (ruling 175), on the test
site ics3u-s1-2026-testing and nothing else. Runs inside a throwaway builder:

    real_account_start.py            on the Mac: hands over the sign-in on
                                     standard input, as deploy.sh does

Only a deployment this program made (its own message, and not there at the
start) is ever rolled back from or deleted. Anything else that appears stops
it. The token and the account are never printed: every line goes through say().
"""
import json
import os
import signal
import subprocess
import sys
import tempfile
import threading
import time
import hashlib
import urllib.error
import urllib.request
from pathlib import Path

PROJECT = "ics3u-s1-2026-testing"
MAIN = f"https://{PROJECT}.pages.dev/"
MODE = sys.argv[1]            # look | run
LOOK_FOR = 180.0              # seconds the list is watched after each kill
secret = json.loads(sys.stdin.readline())
TOKEN, ACCOUNT = secret["token"], secret.get("account") or ""
secret = None
BEGAN = time.monotonic()


def say(**row):
    text = json.dumps(row)
    for hidden in (TOKEN, ACCOUNT):
        if hidden:
            text = text.replace(hidden, "<hidden>")
    print(text, flush=True)


def ask(method, path):
    request = urllib.request.Request("https://api.cloudflare.com/client/v4" + path, method=method)
    request.add_header("Authorization", "Bearer " + TOKEN)
    try:
        with urllib.request.urlopen(request, timeout=30) as answer:
            return json.loads(answer.read())
    except urllib.error.HTTPError as error:
        try:
            told = json.loads(error.read()).get("errors")
        except ValueError:
            told = None
        return {"success": False, "status": error.code, "errors": told, "result": None}


if not ACCOUNT:
    accounts = ask("GET", "/accounts")["result"]
    if len(accounts) != 1:
        raise SystemExit("more than one account: stopped")
    ACCOUNT = accounts[0]["id"]
SITE = f"/accounts/{ACCOUNT}/pages/projects/{PROJECT}"


def every(path):
    rows, page = [], 1
    while True:
        answer = ask("GET", f"{path}?page={page}")
        if not answer.get("success"):
            raise RuntimeError(f"Cloudflare did not list: {answer.get('errors')}")
        got = answer["result"]
        rows += got
        if not got or page >= ((answer.get("result_info") or {}).get("total_pages") or 1):
            return rows
        page += 1


def live():
    answer = ask("GET", SITE)
    if not answer.get("success"):
        raise RuntimeError(f"Cloudflare did not answer about the site: {answer.get('errors')}")
    return answer["result"]["canonical_deployment"]["id"]


def newest():
    answer = ask("GET", SITE + "/deployments")
    if not answer.get("success"):
        raise RuntimeError("Cloudflare did not list the copies")
    return answer["result"]


def message(row):
    return ((row.get("deployment_trigger") or {}).get("metadata") or {}).get("commit_message") or ""


def by_curl(url):
    done = subprocess.run(["curl", "-s", "-m", "15", "-w", "\n%{http_code}", url], capture_output=True)
    body, _, status = done.stdout.rpartition(b"\n")
    return status.decode(), body


def by_urllib(url):
    """As share_plan.py's fetch_address asks."""
    request = urllib.request.Request(url)
    request.add_header("User-Agent", "Plantoir")
    request.add_header("Cache-Control", "no-cache")
    try:
        with urllib.request.urlopen(request, timeout=15) as answer:
            return str(answer.status), answer.read()
    except urllib.error.HTTPError as error:
        return str(error.code), b""
    except Exception as error:
        return type(error).__name__, b""


def shown(answer, original):
    status, body = answer
    if b"plantoir-992-probe" in body:
        return "the new version"
    if status == "200" and hashlib.sha256(body).hexdigest() == original:
        return "as before"
    return "answer " + status


def picture():
    status, body = by_curl(MAIN)
    own_status, own_body = by_curl(f"https://{live()[:8]}.{PROJECT}.pages.dev/")
    return {"live": live(), "copies": sorted(row["id"] for row in every(SITE + "/deployments")),
            "projects": sorted(row["name"] for row in every(f"/accounts/{ACCOUNT}/pages/projects")),
            "main": [status, hashlib.sha256(body).hexdigest()],
            "liveCopysOwnAddress": [own_status, hashlib.sha256(own_body).hexdigest()]}


def brief(p):
    plans = [name for name in p["projects"] if "-plans-" in name]
    return {"live": p["live"], "copies": len(p["copies"]), "projects": len(p["projects"]), "planProjects": len(plans),
            "main": [p["main"][0], p["main"][1][:12]], "liveCopysOwnAddress": [p["liveCopysOwnAddress"][0], p["liveCopysOwnAddress"][1][:12]]}


before = picture()
say(what="before", **brief(before))
if MODE == "look":
    sys.exit(0)
if before["main"][0] != "200":
    raise SystemExit("the test site does not answer as expected: stopped")


class Stranger(Exception):
    pass


def ours(rows, mark):
    """The copies not there at the start; one that is not ours stops everything."""
    found = []
    for row in rows:
        if row["id"] in before["copies"]:
            continue
        if not message(row).startswith("plantoir-992-probe"):
            raise Stranger(f"a copy this program did not make: {row['id']}")
        found.append(row)
    return found


def one(number, kill_after):
    """kill_after: seconds after wrangler says it is sending its last request;
    None lets it finish."""
    mark = f"plantoir-992-probe-{number}-{os.urandom(4).hex()}"
    folder = Path(tempfile.mkdtemp())
    (folder / "public").mkdir()
    (folder / "public" / "index.html").write_text(f"<!doctype html><title>Test</title><p>{mark}</p>")
    # A worker, because every share of unit plans carries one.
    (folder / "public" / "_worker.js").write_text(
        "export default { async fetch(request, env) { return env.ASSETS.fetch(request); } };")
    environment = dict(os.environ, CLOUDFLARE_API_TOKEN=TOKEN, CLOUDFLARE_ACCOUNT_ID=ACCOUNT, CI="1",
                       WRANGLER_SEND_METRICS="false", WRANGLER_LOG="debug")
    wrangler = subprocess.Popen(
        ["wrangler", "pages", "deploy", str(folder / "public"), f"--project-name={PROJECT}", "--branch=main",
         "--commit-dirty=true", f"--commit-message={mark}"],
        env=environment, cwd=folder, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, start_new_session=True)
    sent = None
    for line in wrangler.stdout:          # read here, kept nowhere
        if b"START CF API REQUEST: POST" in line and b"/deployments" in line:
            sent = time.monotonic()
            break
    if sent is None:
        raise RuntimeError("wrangler never sent its last request")
    row = {"what": "run", "run": number, "killedAfter": kill_after}
    told = None
    if kill_after is None:
        for line in wrangler.stdout:
            if told is None and b"END CF API RESPONSE" in line:
                told = time.monotonic()
        wrangler.wait()
        zero = sent
        row["wranglerAnsweredAfter"] = round(told - sent, 2) if told else None
        row["wranglerEndedAfter"] = round(time.monotonic() - sent, 2)
    else:
        time.sleep(max(0.0, sent + kill_after - time.monotonic()))
        os.killpg(wrangler.pid, signal.SIGKILL)
        zero = time.monotonic()
        wrangler.wait()
    # From here every time is seconds after the kill (or, unkilled, after the send).
    seen = {"curl": [], "urllib": []}
    stop = threading.Event()

    def watch(name, how):
        while not stop.is_set():
            asked = time.monotonic()
            what = shown(how(MAIN), before["main"][1])
            if not seen[name] or seen[name][-1][1] != what:
                seen[name].append([round(asked - zero, 1), what])
            stop.wait(0.5)

    watchers = [threading.Thread(target=watch, args=("curl", by_curl)), threading.Thread(target=watch, args=("urllib", by_urllib))]
    for watcher in watchers:
        watcher.start()
    at = lambda: round(time.monotonic() - zero, 1)
    row["looked"] = 0
    try:
        appeared = None
        while time.monotonic() - zero < LOOK_FOR:
            found = ours(newest(), mark)
            if found and appeared is None:
                appeared = found[0]
                row["appearedAfter"] = at()
                stage = appeared.get("latest_stage") or {}
                row["stageWhenSeen"] = f"{stage.get('name')} {stage.get('status')}"
            if len(found) > 1:
                row["moreThanOne"] = len(found)
            if appeared is not None and "liveAfter" not in row and live() == appeared["id"]:
                row["liveAfter"] = at()
            if "liveAfter" in row and "rolledBackAfter" not in row and (
                    kill_after is not None or any(w == "the new version" for _, w in seen["curl"])):
                asked = time.monotonic()
                answer = ask("POST", f"{SITE}/deployments/{before['live']}/rollback")
                if not answer.get("success"):
                    raise RuntimeError(f"roll back refused: {answer.get('errors')}")
                row["rollBackTook"] = round(time.monotonic() - asked, 1)
                row["liveIsTheOldOne"] = live() == before["live"]
                row["rolledBackAfter"] = at()
                gone = ask("DELETE", f"{SITE}/deployments/{appeared['id']}?force=true")
                row["deleteAnswered"] = "yes" if gone.get("success") else str(gone.get("errors"))
                deleted = time.monotonic()
                own = f"https://{appeared['id'][:8]}.{PROJECT}.pages.dev/"
                own_seen = []

                def watch_own():
                    while not stop.is_set():
                        asked_at = time.monotonic()
                        status, body = by_curl(own)
                        text = "opens" if b"plantoir-992-probe" in body else status
                        if not own_seen or own_seen[-1][1] != text:
                            own_seen.append([round(asked_at - deleted, 1), text])
                        stop.wait(0.5)

                watchers.append(threading.Thread(target=watch_own))
                watchers[-1].start()
                row["ownAddressAfterDelete"] = own_seen
                if kill_after is None:
                    break
            row["looked"] = at()
            time.sleep(1)
        if kill_after is None:
            time.sleep(15)
    finally:
        stop.set()
        for watcher in watchers:
            watcher.join()
        row["mainAddressByCurl"], row["mainAddressByUrllib"] = seen["curl"], seen["urllib"]
        say(**row)


def put_back():
    """Leaves the site as found, touching only what this program made."""
    for row in ours(newest(), ""):
        if live() == row["id"]:
            ask("POST", f"{SITE}/deployments/{before['live']}/rollback")
        ask("DELETE", f"{SITE}/deployments/{row['id']}?force=true")
        say(what="put back at the end", copy=row["id"])


try:
    for number, wait in enumerate([None if word == "finish" else float(word) for word in sys.argv[2].split(",")], 1):
        if live() != before["live"] or ours(newest(), ""):
            raise RuntimeError("the site was not as found before a run")
        one(number, wait)
except Stranger as stranger:
    say(what="STOPPED", why=str(stranger))
    raise SystemExit(2)
finally:
    try:
        put_back()
        # The main address may lag a few seconds; every reading is taken as it is.
        time.sleep(10)
        after = picture()
        say(what="after", **brief(after), sameAsBefore={key: before[key] == after[key] for key in before})
    except Stranger as stranger:
        say(what="STOPPED", why=str(stranger))
