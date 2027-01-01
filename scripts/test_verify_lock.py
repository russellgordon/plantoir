#!/usr/bin/env python3
"""
`verify.sh` lets ONE run at a time hold this Mac (GitHub #280).

Two runs at once corrupt each other — the same image tag, the same fixed log
files, the same scratch folders in $HOME — and that is how #280 was found. A
second run therefore says who holds the lock and exits 1, rather than
queueing silently; the lock is let go on every exit, Ctrl-C, a kill and a
hang-up included, and only by the run that took it. Since #906 the same
traps pass a signal on to the check the run is in the middle of, through
run_check, and to nothing else. Since #932 every browser check in verify.sh
must be run that way, and no check may start a browser of its own. Since #934
a run ended part way also removes the containers it started, and no other.

**How this runs the real thing.** The functions are cut out of the
repository's `verify.sh` between its VERIFY LOCK markers — not retyped — and
run under `/bin/bash` with `set -euo pipefail`, pointed at a lock in a
scratch folder through `PLANTOIR_VERIFY_LOCK`, so the real lock (and a real
run holding it) is never touched.

**Windows.** Skipped where there is no bash that can run a program;
`verify.sh` is a mac gate and Windows has nothing to mirror.

Pure stdlib. Run with:

    python3 scripts/test_verify_lock.py
"""

import os
import re
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

from test_deploy_sh_questions import HAS_BASH, REPOSITORY_ROOT

BASH = "/bin/bash" if Path("/bin/bash").exists() else "bash"


def the_lock_functions() -> str:
    text = (REPOSITORY_ROOT / "verify.sh").read_text(encoding="utf-8")
    start = text.find("# >>> VERIFY LOCK >>>")
    end = text.find("# <<< VERIFY LOCK <<<")
    if start < 0 or end < 0:
        raise AssertionError("verify.sh has no VERIFY LOCK markers")
    return text[start:end]


def a_run(lock: Path, then: str) -> list:
    """The argv for a bash that takes the lock and then does `then`."""
    program = "set -euo pipefail\n" + the_lock_functions() + "\ntake_verify_lock\n" + then + "\n"
    return [BASH, "-c", program]


def environment(lock: Path) -> dict:
    return {"PATH": "/usr/bin:/bin", "PLANTOIR_VERIFY_LOCK": str(lock), "HOME": str(lock.parent)}


def signals_at_their_defaults() -> None:
    """Run in the child before bash starts. Bash cannot trap a signal that was
    ignored when it started, and a plain `&` or nohup leaves INT or HUP so."""
    for ending in (signal.SIGINT, signal.SIGHUP, signal.SIGTERM):
        signal.signal(ending, signal.SIG_DFL)


def wait_for(path: Path, seconds: float = 10.0) -> None:
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if path.exists() and path.read_text(encoding="utf-8").strip():
            return
        time.sleep(0.05)
    raise AssertionError(f"{path} never appeared")


def alive(pid: int) -> bool:
    """Whether the process is running; a zombie waiting to be reaped is not."""
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    state = subprocess.run(["ps", "-o", "stat=", "-p", str(pid)], capture_output=True, text=True)
    return state.stdout.strip() != "" and not state.stdout.strip().startswith("Z")


def wait_gone(path: Path, seconds: float = 10.0) -> bool:
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if not path.exists():
            return True
        time.sleep(0.05)
    return False


@unittest.skipUnless(HAS_BASH, "no bash here that can run a program")
class OneRunAtATime(unittest.TestCase):

    def setUp(self):
        self.scratch = tempfile.TemporaryDirectory()
        self.lock = Path(self.scratch.name) / "verify.lock"
        self.holders = []

    def tearDown(self):
        for holder in self.holders:
            if holder.poll() is None:
                holder.kill()
                holder.wait()
        # The holders' `sleep`s outlive them; end exactly those, by pid.
        sleepers = Path(self.scratch.name) / "sleepers"
        if sleepers.exists():
            for line in sleepers.read_text(encoding="utf-8").split():
                try:
                    os.kill(int(line), signal.SIGTERM)
                except (ProcessLookupError, ValueError):
                    pass
        self.scratch.cleanup()

    def hold(self) -> subprocess.Popen:
        holder = subprocess.Popen(a_run(self.lock, 'sleep 30 & echo $! >> "$HOME/sleepers"; wait $!'), env=environment(self.lock),
                                  preexec_fn=signals_at_their_defaults,
                                  stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.holders.append(holder)
        wait_for(self.lock / "holder")
        return holder

    def second(self) -> subprocess.CompletedProcess:
        return subprocess.run(a_run(self.lock, "echo SECOND RAN"), env=environment(self.lock),
                              capture_output=True, timeout=30)

    def test_a_free_lock_is_taken_and_let_go(self):
        result = subprocess.run(a_run(self.lock, "cat \"$VERIFY_LOCK/holder\""), env=environment(self.lock),
                                capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn(os.path.realpath(os.getcwd()).encode(), result.stdout)
        self.assertFalse(self.lock.exists(), "the lock outlived the run that took it")

    def test_a_second_run_names_the_holder_and_exits_1(self):
        holder = self.hold()
        result = self.second()
        said = result.stdout.decode("utf-8")
        self.assertEqual(result.returncode, 1, said)
        self.assertNotIn("SECOND RAN", said)
        self.assertIn(f"pid {holder.pid}", said)
        self.assertIn(str(self.lock), said, "the refusal must name the lock, for a run that was SIGKILLed")
        self.assertTrue(self.lock.exists(), "the second run removed a lock that was not its own")

    def test_a_lock_with_no_holder_written_yet_is_held(self):
        self.lock.mkdir()
        result = self.second()
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertNotIn(b"SECOND RAN", result.stdout)
        self.assertTrue(self.lock.exists())

    def test_a_lock_whose_holder_is_gone_is_taken_over(self):
        finished = subprocess.run(["/bin/sh", "-c", "echo $$"], capture_output=True)
        dead = finished.stdout.decode().strip()
        self.lock.mkdir()
        (self.lock / "holder").write_text(f"{dead} /somewhere (started then)\n", encoding="utf-8")
        result = self.second()
        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertIn(b"SECOND RAN", result.stdout)
        self.assertIn(f"pid {dead}".encode(), result.stdout)
        self.assertFalse(self.lock.exists())

    def test_two_runs_finding_the_same_dead_holder_never_both_hold(self):
        """Both read the dead pid, both try to take over. Before the takeover
        had a lock of its own, the second one's rmdir removed the new lock
        the first had just made, and both held it. Twenty tries, each with
        two runs started together; at most one may get through each time."""
        finished = subprocess.run(["/bin/sh", "-c", "echo $$"], capture_output=True)
        dead = finished.stdout.decode().strip()
        for attempt in range(20):
            with self.subTest(attempt=attempt):
                self.lock.mkdir()
                (self.lock / "holder").write_text(f"{dead} /somewhere (started then)\n", encoding="utf-8")
                starters = []
                for _ in range(2):
                    starters.append(subprocess.Popen(
                        a_run(self.lock, "echo HELD; sleep 0.5"), env=environment(self.lock),
                        stdout=subprocess.PIPE, stderr=subprocess.STDOUT))
                held = 0
                for starter in starters:
                    out, _ = starter.communicate(timeout=30)
                    if b"HELD" in out:
                        held += 1
                self.assertEqual(held, 1, "two runs held the lock at once, or neither did")
                self.assertTrue(wait_gone(self.lock))
                self.assertFalse(Path(str(self.lock) + ".takeover").exists())

    def test_a_takeover_that_lost_the_race_leaves_the_winners_lock_alone(self):
        """The race made to happen every time: this run reads the dead holder,
        pauses, and meanwhile another run takes the lock over and holds it
        (its holder written, or not yet written). Waking, this run must not
        remove the winner's lock, and must not run."""
        finished = subprocess.run(["/bin/sh", "-c", "echo $$"], capture_output=True)
        dead = finished.stdout.decode().strip()
        for winner_wrote_its_name in (True, False):
            with self.subTest(winner_wrote_its_name=winner_wrote_its_name):
                self.lock.mkdir()
                (self.lock / "holder").write_text(f"{dead} /somewhere (started then)\n", encoding="utf-8")
                pausing = dict(environment(self.lock))
                pausing["PLANTOIR_VERIFY_LOCK_TEST_PAUSE"] = "1"
                loser = subprocess.Popen(a_run(self.lock, "echo LOSER RAN"), env=pausing,
                                         stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
                time.sleep(0.4)
                # The winner's takeover, done by hand: the old lock goes, a new one comes.
                (self.lock / "holder").unlink()
                self.lock.rmdir()
                self.lock.mkdir()
                if winner_wrote_its_name:
                    (self.lock / "holder").write_text(f"{os.getpid()} /winner (started now)\n", encoding="utf-8")
                out, _ = loser.communicate(timeout=30)
                self.assertNotIn(b"LOSER RAN", out, out)
                self.assertEqual(loser.returncode, 1, out)
                self.assertTrue(self.lock.is_dir(), "the loser removed the winner's lock")
                if winner_wrote_its_name:
                    self.assertIn("/winner", (self.lock / "holder").read_text(encoding="utf-8"))
                    (self.lock / "holder").unlink()
                self.lock.rmdir()

    def test_every_catchable_ending_lets_go(self):
        for ending in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
            with self.subTest(signal=ending.name):
                holder = self.hold()
                holder.send_signal(ending)
                holder.wait(timeout=30)
                self.assertTrue(wait_gone(self.lock), f"{ending.name} left the lock behind")

    def test_a_signal_ends_the_check_running_and_nothing_else(self):
        """#906: a signal to verify.sh alone used to wait for the check in the
        foreground to end by itself, because bash runs a trap only after its
        foreground child ends. Now run_check runs it in the background and
        the trap passes the signal on to that pid and to no other: the run
        ends at once, the check with it, and a process the run started some
        other way keeps running. An INT reaches the check as TERM, since a
        background command with no job control ignores INT."""
        home = Path(self.scratch.name)
        then = ('sleep 30 >/dev/null 2>&1 & echo $! >> "$HOME/sleepers"; echo $! > "$HOME/bystander"\n'
                "run_check /bin/sh -c 'echo $$ >> \"$HOME/sleepers\"; echo $$ > \"$HOME/check\"; exec sleep 30'\n"
                'echo AFTER THE CHECK\n')
        for ending, status in ((signal.SIGTERM, 143), (signal.SIGHUP, 129), (signal.SIGINT, 130)):
            with self.subTest(signal=ending.name):
                for name in ("check", "bystander"):
                    (home / name).unlink(missing_ok=True)
                said = home / ("said-" + ending.name)
                with open(said, "wb") as output:
                    holder = subprocess.Popen(a_run(self.lock, then), env=environment(self.lock),
                                              preexec_fn=signals_at_their_defaults,
                                              stdout=output, stderr=subprocess.DEVNULL)
                self.holders.append(holder)
                wait_for(home / "check")
                wait_for(home / "bystander")
                check = int((home / "check").read_text(encoding="utf-8"))
                bystander = int((home / "bystander").read_text(encoding="utf-8"))
                started = time.monotonic()
                holder.send_signal(ending)
                holder.wait(timeout=10)
                self.assertLess(time.monotonic() - started, 10)
                self.assertEqual(holder.returncode, status)
                self.assertNotIn(b"AFTER THE CHECK", said.read_bytes())
                self.assertFalse(alive(check), f"{ending.name} left the check it was running behind")
                self.assertTrue(alive(bystander), f"{ending.name} ended a process run_check did not start")
                self.assertTrue(wait_gone(self.lock), f"{ending.name} left the lock behind")
                os.kill(bystander, signal.SIGTERM)

    def test_run_check_answers_the_checks_own_status(self):
        then = ("run_check /bin/sh -c 'exit 3' || echo \"STATUS $?\"\n"
                "run_check /bin/sh -c 'exit 0' && echo PASSED\n"
                'echo "LEFT [$RUNNING_CHECK_PID]"\n')
        result = subprocess.run(a_run(self.lock, then), env=environment(self.lock), capture_output=True, timeout=30)
        said = result.stdout.decode("utf-8")
        self.assertEqual(result.returncode, 0, said + result.stderr.decode("utf-8"))
        self.assertIn("STATUS 3", said)
        self.assertIn("PASSED", said)
        self.assertIn("LEFT []", said, "the pid of a check that has ended is kept")

    def test_a_run_never_lets_go_of_a_lock_that_is_not_its_own(self):
        """Its own lock was taken over (say it was thought stale) — its exit
        must not remove the new holder's."""
        program = ("take_verify_lock\n"
                   "printf '%s\\n' \"99999999 someone else\" > \"$VERIFY_LOCK/holder\"\n")
        result = subprocess.run(
            [BASH, "-c", "set -euo pipefail\n" + the_lock_functions() + "\n" + program],
            env=environment(self.lock), capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertTrue(self.lock.exists(), "a run removed another run's lock on its way out")


STAND_IN_DOCKER = """#!/bin/sh
# One file per container in $HOME/containers; every call is written down.
echo "$*" >> "$HOME/docker-calls"
case "$1" in
  run) touch "$HOME/containers/$4" ;;  # run -dit --name NAME IMAGE
  rm)
    if [ -e "$HOME/hang-up-at-the-first-remove" ]; then
      /bin/rm "$HOME/hang-up-at-the-first-remove"
      kill -HUP "$PPID"
    fi
    /bin/rm -f "$HOME/containers/$3" ;;
esac
"""


@unittest.skipUnless(HAS_BASH, "no bash here that can run a program")
class ARunEndedPartWayRemovesItsContainers(unittest.TestCase):
    """#934: measured, a TERM or a HUP to verify.sh during the rendered check
    left that check's container and the folder's own one running. `docker` here
    is a stand-in: no real container is started or removed."""

    def setUp(self):
        self.scratch = tempfile.TemporaryDirectory()
        self.home = Path(self.scratch.name)
        self.lock = self.home / "verify.lock"
        self.containers = self.home / "containers"
        self.containers.mkdir()
        # Another project's, and this folder's from before, which the run has not got to.
        (self.containers / "another-project").touch()
        (self.containers / "teaching-quartz-not-claimed").touch()
        tools = self.home / "bin"
        tools.mkdir()
        docker = tools / "docker"
        docker.write_text(STAND_IN_DOCKER, encoding="utf-8")
        docker.chmod(0o755)
        self.environment = environment(self.lock)
        self.environment["PATH"] = f"{tools}:/usr/bin:/bin"

    def tearDown(self):
        self.scratch.cleanup()

    def running(self) -> list:
        return sorted(path.name for path in self.containers.iterdir())

    def removes(self) -> list:
        calls = (self.home / "docker-calls").read_text(encoding="utf-8").splitlines()
        return [call for call in calls if call.startswith("rm ")]

    def end_part_way(self, ending: signal.Signals) -> int:
        """A run with two containers of its own, signalled during a check."""
        then = ("claim_container ours-main\n"
                "docker run -dit --name ours-main image\n"
                "claim_container ours-rendered\n"
                "docker run -dit --name ours-rendered image\n"
                ': > "$HOME/docker-calls"\n'
                "run_check /bin/sh -c 'echo ready > \"$HOME/ready\"; exec sleep 30'\n")
        run = subprocess.Popen(a_run(self.lock, then), env=self.environment,
                               preexec_fn=signals_at_their_defaults,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            wait_for(self.home / "ready")
            run.send_signal(ending)
            return run.wait(timeout=10)
        finally:
            if run.poll() is None:
                run.kill()
                run.wait()
            (self.home / "ready").unlink(missing_ok=True)

    def test_a_signal_removes_the_runs_own_containers_and_no_other(self):
        for ending, status in ((signal.SIGTERM, 143), (signal.SIGHUP, 129), (signal.SIGINT, 130)):
            with self.subTest(signal=ending.name):
                self.assertEqual(self.end_part_way(ending), status)
                self.assertEqual(self.running(), ["another-project", "teaching-quartz-not-claimed"])
                self.assertEqual(self.removes(), ["rm -f ours-main", "rm -f ours-rendered"])
                self.assertFalse(self.lock.exists(), "the lock was left behind")

    def end_by_itself(self, last_lines: str) -> subprocess.CompletedProcess:
        """A run with two containers of its own, then `last_lines`."""
        then = ("claim_container ours-main\n"
                "docker run -dit --name ours-main image\n"
                "claim_container ours-rendered\n"
                "docker run -dit --name ours-rendered image\n" + last_lines)
        return subprocess.run(a_run(self.lock, then), env=self.environment, capture_output=True,
                              timeout=30, preexec_fn=signals_at_their_defaults)

    def test_a_signal_does_not_stop_the_removing_half_way(self):
        """The HUP of a closing terminal, behind a TERM or behind a run that
        is ending by itself, as the first of two containers is removed."""
        hang_up = self.home / "hang-up-at-the-first-remove"
        for ending, status in (("kill -TERM $$", 143), ("exit 1", 1)):
            with self.subTest(ending=ending):
                # Made after the claims, whose own removes must not meet it.
                result = self.end_by_itself(f"touch '{hang_up}'\n{ending}\n")
                self.assertFalse(hang_up.exists(), "the second signal was never sent")
                self.assertEqual(result.returncode, status, result.stderr)
                self.assertEqual(self.running(), ["another-project", "teaching-quartz-not-claimed"])

    def test_a_second_signal_before_the_removing_starts_does_not_skip_it(self):
        """Bash runs an EXIT trap once: a HUP answered between the TERM's exit
        and the first remove used to end the run with nothing removed."""
        result = self.end_by_itself(
            "trap 'kill -HUP $$; remove_own_containers; release_verify_lock' EXIT\n"
            "kill -TERM $$\n")
        self.assertEqual(self.running(), ["another-project", "teaching-quartz-not-claimed"])
        self.assertEqual(result.returncode, 143, result.stderr)
        self.assertFalse(self.lock.exists(), "the lock was left behind")

    def test_a_run_that_got_to_its_end_keeps_the_one_it_says_it_keeps(self):
        then = ("claim_container ours-main\n"
                "docker run -dit --name ours-main image\n"
                "claim_container ours-rendered\n"
                "docker run -dit --name ours-rendered image\n"
                "drop_container ours-rendered\n"
                "keep_container ours-main\n")
        result = subprocess.run(a_run(self.lock, then), env=self.environment, capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(self.running(), ["another-project", "ours-main", "teaching-quartz-not-claimed"])


class EveryContainerIsClaimed(unittest.TestCase):
    """#934: the record holds only what verify.sh claims, and only an EXIT
    trap that reads it removes anything."""

    def setUp(self):
        self.script = (REPOSITORY_ROOT / "verify.sh").read_text(encoding="utf-8")

    def test_every_container_it_names_is_claimed_before_it_is_started(self):
        names = re.findall(r"^\s*(\w*CONTAINER(?:_NAME)?|\w*_MAKER)=", self.script, re.MULTILINE)
        started = re.findall(r'docker (?:run|create) [^\n]*--name "\$(\w+)"', self.script)
        self.assertGreaterEqual(len(set(names)), 6, "verify.sh's container names were not found")
        for name in sorted(set(names + started)):
            with self.subTest(name=name):
                claimed = self.script.find(f'claim_container "${name}"\n')
                self.assertGreater(claimed, 0, f'claim_container "${name}" before starting it')
                first = re.search(rf'docker (?:run|create) [^\n]*--name "\${name}"', self.script)
                if first:
                    self.assertLess(claimed, first.start())

    def test_every_exit_trap_removes_them(self):
        traps = re.findall(r"^\s*trap .* EXIT$", self.script, re.MULTILINE)
        self.assertEqual(len(traps), 3, traps)
        for line in traps:
            self.assertIn("remove_own_containers", line)


class TheLockIsTakenBeforeAnythingShared(unittest.TestCase):

    def test_it_is_taken_before_the_first_log_is_written(self):
        text = (REPOSITORY_ROOT / "verify.sh").read_text(encoding="utf-8")
        taken = text.find("\ntake_verify_lock\n")
        self.assertGreater(taken, 0, "verify.sh never takes the lock")
        self.assertLess(taken, text.find(">/tmp/verify_"), "a shared log is written before the lock is taken")
        self.assertLess(text.find("if [[ ! -t 0 ]]"), taken, "the terminal check should come first")


def commands_of(script: str) -> list:
    """(line number, command) for every line of a shell script that runs
    something: continued lines are joined, comments and messages left out."""
    commands = []
    started = 0
    joined = ""
    for number, line in enumerate(script.splitlines(), start=1):
        if joined == "":
            started = number
        if line.endswith("\\"):
            joined += line[:-1] + " "
            continue
        command = (joined + line).strip()
        joined = ""
        if not re.match(r"(#|echo\b|printf\b|pass\b|fail\b|skip\b)", command):
            commands.append((started, command))
    return commands


def checks_run_plainly(script: str) -> list:
    """The commands that run a browser check without run_check in front."""
    plain = []
    for number, command in commands_of(script):
        for found in re.finditer(r"\bnode\s[^;|&]*?browser-checks/\S+\.mjs", command):
            if re.search(r"browser-checks/lib/own_processes\.mjs\s+leftovers\b", command[found.start():]):
                continue
            # What stands between the last command separator and `node`; one
            # inside single quotes (perl's program) separates nothing.
            unquoted = re.sub(r"'[^']*'", "''", command[:found.start()])
            before = re.split(r"&&|\|\||[;|&(]", unquoted)[-1]
            if not re.match(r"\s*((if|elif|then|else|do|while|until)\s+)*(!\s+)?run_check\s", before):
                plain.append(f"{number}: {command}")
    return plain


def files_that_spawn(folder: Path) -> list:
    """The .mjs files under `folder` that call spawn( themselves."""
    spawning = []
    for file in sorted(folder.rglob("*.mjs")):
        if "node_modules" in file.parts:
            continue
        for line in file.read_text(encoding="utf-8").splitlines():
            if not line.lstrip().startswith("//") and re.search(r"\bspawn\(", line):
                spawning.append(file.relative_to(folder).as_posix())
                break
    return spawning


class EveryBrowserCheckCanBeStopped(unittest.TestCase):
    """#932: #906 holds only for a check run_check started, and only for a
    browser spawnBrowser started. A plain line would run in the foreground,
    where a signal to verify.sh waits for the check to end by itself."""

    def setUp(self):
        self.script = (REPOSITORY_ROOT / "verify.sh").read_text(encoding="utf-8")

    def test_every_browser_check_runs_through_run_check(self):
        self.assertEqual(checks_run_plainly(self.script), [], "start these lines with run_check")

    def test_a_plain_line_is_seen(self):
        """The must-fail: each run_check line in turn, written plainly."""
        lines = self.script.splitlines()
        tried = 0
        for index, line in enumerate(lines):
            if line.lstrip().startswith("#") or not re.search(r"\brun_check node browser-checks/", line):
                continue
            tried += 1
            broken = lines[:index] + [line.replace("run_check node", "node", 1)] + lines[index + 1:]
            with self.subTest(line=index + 1):
                self.assertEqual(len(checks_run_plainly("\n".join(broken))), 1, line)
        self.assertGreater(tried, 10, "verify.sh's browser checks were not found, so nothing was tried")

    def test_only_own_processes_starts_a_browser(self):
        self.assertEqual(files_that_spawn(REPOSITORY_ROOT / "browser-checks"),
                         ["lib/own_processes.mjs", "lib/test_own_processes.mjs"],
                         "start a browser with spawnBrowser (browser-checks/lib/own_processes.mjs)")


if __name__ == "__main__":
    unittest.main(verbosity=2)
