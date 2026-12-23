#!/usr/bin/env python3
"""Stands at /opt/scripts/share_plan.py in the throwaway builder. Runs the real
share_plan.py (moved to share_plan_real.py, not edited) against the stand-in,
with the real wrangler. It changes where questions are sent, and nothing else,
except that it keeps the small record a take-back needs (take_back.py), which
is the design being tried, not what ships today."""
import json
import os
import sys
import urllib.parse
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import share_plan_real as real  # noqa: E402

STAND_IN = "http://127.0.0.1:8799"
real.deploy.CF_API = STAND_IN + "/client/v4"
os.environ["CLOUDFLARE_API_BASE_URL"] = STAND_IN + "/client/v4"


def fetch(url, credential=None):
    request = urllib.request.Request(STAND_IN + "/_website?url=" + urllib.parse.quote(url, safe=""))
    if credential:
        request.add_header("Authorization", "Basic " + credential)
    with urllib.request.urlopen(request, timeout=30) as answer:
        said = json.loads(answer.read())
    return said["status"], said["headers"]


real.fetch_address = fetch

# ---- the record a take-back needs: written before anything is asked of the
# host, removed the moment the new share's address is proved (the point of no
# return). Kept beside the year's marker.
COURSE = sys.argv[sys.argv.index("--course") + 1]
YEAR = sys.argv[sys.argv.index("--year") + 1]
FOLDER = Path("/teaching/courses") / COURSE / ".cloudflare_sites"
MARKER = FOLDER / f"plans-{YEAR}.json"
RECORD = FOLDER / f"plans-{YEAR}.before"
ask = real.cloudflare_api
prove = real.prove
record = {"marker": MARKER.read_text() if MARKER.exists() else None, "live": None, "copies": [], "made": []}


def keep():
    FOLDER.mkdir(parents=True, exist_ok=True)
    partial = RECORD.with_suffix(".partial")
    partial.write_text(json.dumps(record))
    os.replace(partial, RECORD)


def asked(method, path, token, payload=None, timeout=None):
    if method == "POST" and path.endswith("/pages/projects"):
        record["made"].append(payload["name"])
        keep()
    return ask(method, path, token, payload, timeout)


def proved(*arguments, **named):
    answer = prove(*arguments, **named)
    if answer:
        RECORD.unlink(missing_ok=True)
    return answer


if record["marker"] and json.loads(record["marker"]).get("name"):
    name = json.loads(record["marker"])["name"]
    base = f"/accounts/{os.environ['CLOUDFLARE_ACCOUNT_ID']}/pages/projects/{name}"
    token = os.environ["CLOUDFLARE_API_TOKEN"]
    record["live"] = ask("GET", base, token)["canonical_deployment"]["id"]
    for copy in ask("GET", base + "/deployments", token):
        record["copies"].append(copy["id"])
keep()
real.cloudflare_api = asked
real.deploy.cloudflare_api = asked
real.prove = proved

try:
    status = real.main()
except KeyboardInterrupt:
    real.forget_credential()
    status = 130
sys.exit(status)
