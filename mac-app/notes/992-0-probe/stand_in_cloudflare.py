#!/usr/bin/env python3
"""A stand-in for Cloudflare that answers over HTTP, so that the REAL wrangler
and the REAL share_plan.py can be stopped against it (#992, piece 3j-0).
It runs inside a throwaway website builder with no network at all.

It behaves as Cloudflare was measured to behave (2026-11-12 and 2026-12-13):
every upload is a deployment with an address of its own; the newest is served
at the main address; the served one cannot be deleted; a roll-back serves an
earlier one again.

ITS ONE ASSUMPTION: once the final request of an upload has fully arrived, the
deployment is made even when the sender has gone (the worse of the two cases).

    GET  /_control?hold=<moment>   hold the next request of that moment
    GET  /_control?release=1       let it go
    GET  /_state                   what is up, and which moment was reached
"""
import json
import re
import threading
import time
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

LOCK = threading.RLock()
GO = threading.Event()
GO.set()
S = {"hold": None, "reached": None, "projects": {}, "calls": [], "counter": 0}


def pause(moment):
    with LOCK:
        S["calls"].append([round(time.time(), 2), moment])
        if S["hold"] != moment:
            return
        S["hold"] = None
        S["reached"] = moment
    GO.wait(120)


def view(name):
    p = S["projects"][name]
    canonical = None
    for d in p["deployments"]:
        if d["id"] == p["canonical"]:
            canonical = deployment_view(p, d)
    return {"name": name, "id": name, "subdomain": p["subdomain"], "production_branch": "main",
            "deployment_configs": p["configs"], "canonical_deployment": canonical,
            "latest_deployment": canonical}


def deployment_view(p, d):
    return {"id": d["id"], "url": f"https://{d['id']}.{p['subdomain']}", "uses_functions": True,
            "environment": "production", "project_name": p["name"], "aliases": None,
            "latest_stage": {"name": "deploy", "status": "success"}, "created_on": d["made"],
            "stages": [], "deployment_trigger": {"metadata": {"branch": "main"}}}


def website(url, credential):
    for p in S["projects"].values():
        for d in p["deployments"]:
            served = p["canonical"]
            if p.get("lagging"):
                served = p["lagging"]
            bases = [f"https://{d['id']}.{p['subdomain']}/"]
            if d["id"] == served:
                bases.append(f"https://{p['subdomain']}/")
            for base in bases:
                if url == base or url.startswith(base):
                    headers = {"x-plantoir-share": d["share"], "cache-control": "no-store"}
                    if d["protected"] and credential is None:
                        headers["www-authenticate"] = 'Basic realm="x"'
                        return 401, headers, d
                    return (200 if url == base else 404), headers, d
    return 530, {}, None


class Answer(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *arguments):
        pass

    def say(self, status, value):
        body = json.dumps(value).encode()
        try:
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
        except OSError:
            pass

    def ok(self, result):
        self.say(200, {"success": True, "errors": [], "messages": [], "result": result})

    def no(self, status, text, code=8000007):
        self.say(status, {"success": False, "errors": [{"code": code, "message": text}], "messages": [], "result": None})

    def handle_any(self):
        length = int(self.headers.get("Content-Length") or 0)
        if self.headers.get("Transfer-Encoding", "").lower() == "chunked":
            body = b""
            while True:
                size = int(self.rfile.readline().split(b";")[0], 16)
                body += self.rfile.read(size)
                self.rfile.readline()
                if size == 0:
                    break
        else:
            body = self.rfile.read(length)
        url = urllib.parse.urlsplit(self.path)
        query = urllib.parse.parse_qs(url.query)
        path = url.path
        if path == "/_control":
            with LOCK:
                if "hold" in query:
                    GO.clear()
                    S["hold"], S["reached"] = query["hold"][0], None
                if "release" in query:
                    S["hold"] = None
                    for p in S["projects"].values():
                        p["lagging"] = None
                    GO.set()
            return self.ok({})
        if path == "/_state":
            with LOCK:
                out = {"reached": S["reached"], "calls": S["calls"], "projects": {}}
                for name, p in S["projects"].items():
                    rows = []
                    for d in p["deployments"]:
                        own, _, _ = website(f"https://{d['id']}.{p['subdomain']}/", None)
                        rows.append({"id": d["id"], "protected": d["protected"], "withoutPassword": own,
                                     "served": d["id"] == p["canonical"]})
                    main, _, _ = website(f"https://{p['subdomain']}/", None)
                    out["projects"][name] = {"mainWithoutPassword": main, "deployments": rows}
            return self.ok(out)
        if path == "/_website":
            target = query["url"][0]
            credential = self.headers.get("Authorization")
            with LOCK:
                share_seen = [p for p in S["projects"].values() if p.get("lagging")]
            if share_seen:
                with LOCK:
                    S["reached"] = "duringTheProof"
            with LOCK:
                status, headers, _ = website(target, credential)
            return self.say(200, {"status": status, "headers": headers})
        return self.cloudflare(path, body)

    def cloudflare(self, path, body):
        method = self.command
        if path.endswith("/pages/assets/check-missing"):
            pause("assetsAsked")
            return self.ok(json.loads(body)["hashes"])
        if path.endswith("/pages/assets/upload"):
            pause("duringTheUpload")
            return self.ok({})
        if path.endswith("/pages/assets/upsert-hashes"):
            return self.ok({})
        parts = path.split("/client/v4/", 1)[-1].strip("/").split("/")
        # accounts/{a}/pages/projects[/name[/deployments[/id[/rollback]]]]
        if parts[:1] != ["accounts"] or len(parts) < 4:
            return self.ok({})
        if len(parts) == 4:
            if method != "POST":
                return self.ok([])
            wanted = json.loads(body)
            name = wanted["name"]
            with LOCK:
                S["projects"][name] = {"name": name, "subdomain": name + ".pages.dev", "deployments": [],
                                       "configs": wanted.get("deployment_configs") or {}, "canonical": None}
            pause("projectMade")
            return self.ok(view(name))
        name = parts[4]
        p = S["projects"].get(name)
        if p is None:
            return self.no(404, "Project not found.")
        if len(parts) == 5:
            if method == "PATCH":
                pause("beforeTheUpload")
                with LOCK:
                    for key, values in json.loads(body)["deployment_configs"].items():
                        p["configs"].setdefault(key, {}).update(values)
            if method == "DELETE":
                with LOCK:
                    S["projects"].pop(name, None)
                return self.ok({})
            return self.ok(view(name))
        if parts[5] == "upload-token":
            return self.ok({"jwt": "e30.eyJleHAiOjk5OTk5OTk5OTl9.x"})
        if len(parts) == 6 and method == "GET":
            return self.ok([deployment_view(p, d) for d in p["deployments"]])
        if len(parts) == 6 and method == "POST":
            lag = S["hold"] == "duringTheProof"
            pause("lastRequestArrived")
            with LOCK:
                if name not in S["projects"]:
                    return self.no(404, "Project not found.")
                S["counter"] += 1
                share = re.search(rb'SHARE\s*=\s*"([0-9a-f]+)"', body)
                made = {"id": f"dep{S['counter']}", "made": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                        "protected": re.search(rb"PROTECTED\s*=\s*true", body) is not None,
                        "share": share.group(1).decode() if share else ""}
                if lag:
                    p["lagging"] = p["canonical"] or "nothing yet"
                p["deployments"].append(made)
                p["canonical"] = made["id"]
                S["calls"].append([round(time.time(), 2), "live:" + made["id"]])
                answer = deployment_view(p, made)
            pause("liveNotYetTold")
            return self.ok(answer)
        found = None
        for d in p["deployments"]:
            if d["id"] == parts[6]:
                found = d
        if found is None:
            return self.no(404, "Deployment not found.")
        if len(parts) == 8 and parts[7] == "rollback":
            with LOCK:
                p["canonical"] = found["id"]
                S["calls"].append([round(time.time(), 2), "rollback:" + found["id"]])
            return self.ok(deployment_view(p, found))
        if method == "DELETE":
            pause("duringTheDeletes")
            with LOCK:
                if found["id"] == p["canonical"]:
                    return self.no(400, "You cannot delete the active production deployment.", 8000034)
                p["deployments"].remove(found)
                S["calls"].append([round(time.time(), 2), "deleted:" + found["id"]])
            return self.ok({})
        return self.ok(deployment_view(p, found))

    do_GET = do_POST = do_PATCH = do_DELETE = do_PUT = handle_any


if __name__ == "__main__":
    ThreadingHTTPServer(("127.0.0.1", 8799), Answer).serve_forever()
