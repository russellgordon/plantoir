#!/usr/bin/env python3
"""The take-back being tried for #992: a SECOND program, started after a stop,
that ends what is left of the share and puts the website and the marker back.
It relies on nothing the stopped share did on its way out, so it works after
SIGKILL (Windows' Cancel) and after a power cut.

    take_back.py <COURSE> <YEAR> <seconds the list must hold still>"""
import json
import os
import signal
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

COURSE, YEAR, STILL = sys.argv[1], sys.argv[2], float(sys.argv[3])
FOLDER = Path("/teaching/courses") / COURSE / ".cloudflare_sites"
MARKER = FOLDER / f"plans-{YEAR}.json"
RECORD = FOLDER / f"plans-{YEAR}.before"
API = "http://127.0.0.1:8799/client/v4/accounts/stand-in/pages/projects"


def ask(method, path):
    try:
        with urllib.request.urlopen(urllib.request.Request(API + path, method=method), timeout=150) as answer:
            return json.loads(answer.read())["result"]
    except urllib.error.HTTPError as error:
        return error.code


def leftovers():
    found = []
    for entry in os.listdir("/proc"):
        if entry.isdigit() and int(entry) != os.getpid():
            try:
                words = Path(f"/proc/{entry}/cmdline").read_bytes().split(b"\0")
            except OSError:
                continue
            line = b" ".join(words)
            if b"/opt/scripts/share_plan.py" in line or b"wrangler" in line:
                found.append(int(entry))
    return found


ended = 0
while leftovers():
    for number in leftovers():
        try:
            os.kill(number, signal.SIGKILL)
            ended += 1
        except OSError:
            pass
    time.sleep(0.05)
if not RECORD.exists():
    print(json.dumps({"takeBack": "nothing to take back", "ended": ended}))
    sys.exit(0)
before = json.loads(RECORD.read_text())
rolled = deleted = 0
for name in before["made"]:
    ask("DELETE", "/" + name)
if before["live"]:
    name = json.loads(before["marker"])["name"]
    still_since = time.monotonic()
    while time.monotonic() - still_since < STILL:
        if ask("GET", "/" + name)["canonical_deployment"]["id"] != before["live"]:
            ask("POST", f"/{name}/deployments/{before['live']}/rollback")
            rolled += 1
            still_since = time.monotonic()
        for copy in ask("GET", f"/{name}/deployments"):
            if copy["id"] not in before["copies"]:
                ask("DELETE", f"/{name}/deployments/{copy['id']}?force=true")
                deleted += 1
                still_since = time.monotonic()
        time.sleep(0.5)
if before["marker"] is None:
    MARKER.unlink(missing_ok=True)
else:
    MARKER.write_text(before["marker"])
RECORD.unlink()
print(json.dumps({"takeBack": "done", "ended": ended, "rolledBack": rolled, "deleted": deleted}))
