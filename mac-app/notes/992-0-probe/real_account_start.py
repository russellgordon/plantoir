#!/usr/bin/env python3
"""Hands the saved Cloudflare sign-in to real_account.py on standard input,
through memory only: never printed, never in an argument or a file."""
import json
import os
import subprocess
import sys
from pathlib import Path

BOX = "wt-992-0-real"


def saved(service):
    return subprocess.run(["/usr/bin/security", "find-generic-password", "-s", service, "-a", os.environ["USER"], "-w"],
                          capture_output=True, text=True).stdout.strip()


handed = json.dumps({"token": saved("containerized-quartz-cloudflare"),
                     "account": saved("containerized-quartz-cloudflare-account")}) + "\n"
subprocess.run(["docker", "rm", "-f", BOX], capture_output=True)
subprocess.run(["docker", "run", "-dit", "--name", BOX, "-v", f"{Path(__file__).resolve().parent}:/rig:ro",
                "quartz-teacher:dev-test"], capture_output=True, check=True)
try:
    sys.exit(subprocess.run(["docker", "exec", "-i", BOX, "python3", "/rig/real_account.py"] + sys.argv[1:],
                            input=handed, text=True).returncode)
finally:
    subprocess.run(["docker", "rm", "-f", BOX], capture_output=True)
