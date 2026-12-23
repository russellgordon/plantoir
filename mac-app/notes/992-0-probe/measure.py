#!/usr/bin/env python3
"""Stops a share of unit plans at each moment and says what is left (#992, 3j-0).

What is real: deploy.sh (with only the Keychain and the starting of a website
builder replaced, by the stubs of scripts/test_deploy_sh_plans.py), the app's
pseudo-terminal and Process (app_stop.swift), `docker exec -it`, share_plan.py,
wrangler. What is not: Cloudflare (stand_in_cloudflare.py). The builder is a
throwaway container with NO network, so nothing can reach a real account.

    measure.py <tree> <app_stop> <work folder> [--stop term|ctrlc|quit|killall] [--take-back] [moments...]

<tree> holds deploy.sh, scripts, contracts, support. The work folder must be
one Colima mounts. `killall` is Windows' Cancel: SIGKILL to the launcher and to
everything the share runs.
"""
import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
TREE, APP_STOP, WORK = Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve(), Path(sys.argv[3]).resolve()
REST = sys.argv[4:]
STOP = REST[REST.index("--stop") + 1] if "--stop" in REST else "term"
TAKE_BACK = "--take-back" in REST
MOMENTS = [word for word in REST if not word.startswith("--") and word != STOP]
ALL = ["atTheLists", "projectMade", "beforeTheUpload", "duringTheUpload", "lastRequestArrived",
       "liveNotYetTold", "duringTheProof", "duringTheDeletes"]
BOX = "wt-992-0-probe"

sys.dont_write_bytecode = True
sys.path.insert(0, str(TREE / "scripts"))
import test_deploy_sh_plans as launcher_tests  # noqa: E402

launcher_tests.DOCKER_STUB = f'\nCONTAINER_NAME="{BOX}"\n'


def box(*words, check=False):
    return subprocess.run(["docker", "exec", BOX] + list(words), capture_output=True, text=True, check=check).stdout


def told(path):
    out = box("curl", "-s", "http://127.0.0.1:8799" + path)
    return json.loads(out)["result"] if out else {}


def wait_for(what, seconds, why):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        answer = what()
        if answer:
            return answer
        time.sleep(0.2)
    raise SystemExit(f"never happened: {why}")


def running():
    """The share's programs still alive in the builder."""
    script = ("import os\nfound=[]\n"
              "for n in os.listdir('/proc'):\n"
              "  if n.isdigit() and int(n)!=os.getpid():\n"
              "    try: line=open('/proc/'+n+'/cmdline','rb').read().replace(b'\\0',b' ').decode()\n"
              "    except OSError: continue\n"
              "    if '/opt/scripts/share_plan.py --host-os' in line and line.startswith('python3'): found.append('share_plan')\n"
              "    if 'wrangler' in line and 'pages deploy' in line: found.append('wrangler')\n"
              "print(' '.join(sorted(set(found))))")
    return box("python3", "-c", script).strip()


READY = "wt-992-0-probe:ready"


def make_the_image():
    """The builder's image with the tree's own scripts in it, once per run."""
    subprocess.run(["docker", "rm", "-f", BOX], capture_output=True)
    subprocess.run(["docker", "run", "-dit", "--name", BOX, "--network", "none", "-v", f"{TREE}:/tree:ro",
                    "quartz-teacher:dev-test"], capture_output=True, check=True)
    box("sh", "-c", "cp /tree/scripts/*.py /opt/scripts/ && cp -r /tree/contracts/. /opt/contracts/ && "
        "cp -r /tree/support/agent_guidance/. /opt/support/agent_guidance/ && "
        "mv /opt/scripts/share_plan.py /opt/scripts/share_plan_real.py", check=True)
    subprocess.run(["docker", "commit", BOX, READY], capture_output=True, check=True)


def start_box(folder):
    subprocess.run(["docker", "rm", "-f", BOX], capture_output=True)
    subprocess.run(["docker", "run", "-dit", "--name", BOX, "--network", "none",
                    "-v", f"{folder / 'courses'}:/teaching/courses", "-v", f"{HERE}:/rig:ro", READY],
                   capture_output=True, check=True)
    box("cp", "/rig/share_plan_driver.py", "/opt/scripts/share_plan.py", check=True)
    subprocess.run(["docker", "exec", "-d", BOX, "python3", "/rig/stand_in_cloudflare.py"], check=True)
    wait_for(lambda: told("/_state"), 20, "the stand-in answers")


def state(marker_file):
    out = {}
    projects = told("/_state").get("projects", {})
    out["website"] = "none"
    for project in projects.values():
        ids = []
        for row in project["deployments"]:
            ids.append(f"{row['id']}{'*' if row['served'] else ''}:{'password' if row['protected'] else 'OPEN'}")
        out["website"] = f"main address {project['mainWithoutPassword']} without a password; copies [{', '.join(ids)}]"
    if marker_file.exists():
        marker = json.loads(marker_file.read_text())
        out["marker"] = f"state {marker.get('state')}, protected {marker.get('protected')}, address {'yes' if marker.get('address') else 'no'}"
    else:
        out["marker"] = "none"
    return out


def one(before, moment):
    folder = WORK / f"{before}-{moment}-{STOP}{'-back' if TAKE_BACK else ''}"
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir(parents=True)
    launcher_tests.a_folder(str(folder))
    course = folder / "courses" / "SNC2D"
    shutil.copytree(TREE / "support/agent_guidance/skills/plantoir-unit-planning/template",
                    course / ".internal" / "planning", dirs_exist_ok=True)
    (folder / "stub" / "plan_item").write_text("colleague709:Invented-Kettle-42")
    start_box(folder)
    box("python3", "-c", "import sys; sys.path.insert(0,'/opt/scripts'); import deploy; deploy.save_teacher_last_name('gordon')", check=True)
    environment = launcher_tests.the_network_refused(folder, dict(os.environ, USER=launcher_tests.NOBODY, STUB=str(folder / "stub")))
    base = [str(folder / "deploy.sh"), "SNC2D", "--plans", "--image", "unused:tag"]
    if before == "protected":
        first = subprocess.run(["bash"] + base + ["--protect", "--non-interactive"], cwd=folder, env=environment,
                               capture_output=True, text=True, timeout=180)
        if first.returncode != 0:
            raise SystemExit("the share before did not work:\n" + first.stdout + first.stderr)
    marker_file = course / ".cloudflare_sites" / f"plans-{launcher_tests.the_school_year()}.json"
    marker_before = marker_file.read_text() if marker_file.exists() else None
    state_before = state(marker_file)
    if moment != "atTheLists":
        told("/_control?hold=" + moment)
    log = folder / "console.txt"
    app = subprocess.Popen([str(APP_STOP), str(log)] + base + (["--remove-password"] if before == "protected" else []),
                           cwd=folder, env=environment, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
    pid = int(app.stdout.readline().split()[1])

    def tell(line):
        app.stdin.write(line + "\n")
        app.stdin.flush()

    wait_for(lambda: "[y/" in log.read_text() or "(y/" in log.read_text(), 60, "the lists' question")
    if moment != "atTheLists":
        tell("send y")
        wait_for(lambda: told("/_state")["reached"] == moment, 60, "the share reaches " + moment)
    began = time.monotonic()
    if STOP == "killall":
        subprocess.run(["kill", "-9", str(pid)])
        for name in ("share_plan.py", "wrangler"):
            box("python3", "-c", "import os\nfor n in os.listdir('/proc'):\n  if n.isdigit() and int(n)!=os.getpid():\n"
                "    try: line=open('/proc/'+n+'/cmdline','rb').read()\n    except OSError: continue\n"
                f"    if b'{name}' in line: os.kill(int(n),9)")
    else:
        tell(STOP)
    result = {"before": before, "moment": moment, "stop": STOP}
    if STOP == "quit":
        app.wait()
        result["launcherEndedAfter"] = None
    else:
        app.stdout.readline()
        result["launcherEndedAfter"] = round(time.monotonic() - began, 1)
    time.sleep(3)   # an observation at a stated moment, not a wait for something
    result["threeSecondsLater"] = {"stillRunning": running() or "nothing", **state(marker_file)}
    result["dockerClientLeft"] = bool(subprocess.run(["pgrep", "-f", f"docker exec.*{BOX}.*share_plan.py"], capture_output=True).stdout)
    if TAKE_BACK:
        # The held request is let go while the take-back is at work: a request
        # that lands late is part of what is being tried.
        back = subprocess.Popen(["docker", "exec", BOX, "python3", "/rig/take_back.py", "SNC2D",
                                 str(launcher_tests.the_school_year()), "6"], stdout=subprocess.PIPE, text=True)
        time.sleep(2)
        told("/_control?release=1")
        result["takeBack"] = json.loads(back.communicate(timeout=120)[0] or "{}")
    else:
        told("/_control?release=1")
        end = time.monotonic() + 45
        while running() and time.monotonic() < end:
            time.sleep(0.5)
    time.sleep(1)
    result["inTheEnd"] = {"stillRunning": running() or "nothing", **state(marker_file)}
    marker_after = marker_file.read_text() if marker_file.exists() else None
    result["asBefore"] = {"website": result["inTheEnd"]["website"] == state_before["website"], "marker": marker_after == marker_before}
    result["saidShared"] = "PLANTOIR_PLAN_SHARED:" in log.read_text()
    result["keychainPasswordRemoved"] = (folder / "stub" / "plan_item_deleted").exists()
    result["secretFilesLeft"] = len(box("sh", "-c", "ls -d /tmp/plan_cred.* /tmp/deploy_pat.* 2>/dev/null").split())
    app.kill()
    print(json.dumps(result), flush=True)


make_the_image()
for wanted in MOMENTS or ALL:
    for before in ("none", "protected"):
        if before == "none" and wanted == "duringTheDeletes" or before == "protected" and wanted == "projectMade":
            continue
        one(before, wanted)
subprocess.run(["docker", "rm", "-f", BOX], capture_output=True)
subprocess.run(["docker", "rmi", READY], capture_output=True)
