#!/usr/bin/env python3
"""
Two builds of one course writing the course's shared files at the same
moment (GitHub #835, fixes F2 and F3).

One copy of Plantoir already builds two sections of a course at once, and
#835 lets two programs do it too, so the two files every build of a course
may write must survive two writers:

  * F2, `course_config.json`. The build's preflight writes it back when it
    finds a new shared folder or file. Until #835 every write went through one
    fixed temporary name, `course_config.json.tmp`, so one writer renamed the
    other's half-written file into place: in a stand-in of two writers 224
    and 301 reads met a file that was not JSON, and one trial ENDED that way
    (2026-11-13). Each write now has a temporary of its own.

  * F3, the date pass. Two sections dating one shared page each write their
    own `createdSection<N>`. The last look at the page and the rename were
    two steps, so both could see the page unchanged and the second rename
    threw the first's date away while both said "written": 100 of 300 trials
    in a stand-in. They are now one step under a lock for the course, kept in
    the course's built-website folder, so the second sees the first's write
    and declines (its next build dates the page again).

The real functions from build_site.py, two processes at a time. Pure stdlib,
no Docker, no network. The lock needs fcntl, so F3's trials skip where there
is none (Windows, which builds natively and owes its own, #835's windows
issue). Listed in verify.sh's step 0. Run with:

    python3 scripts/test_shared_writes_two_at_once.py

`--measure-dates` runs only F3's trial, lock or no lock, and prints one line,
`DATES-LOST <n> of <m>`.
"""

import json
import multiprocessing
import os
import shutil
import stat
import sys
import tempfile
import unittest
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import build_site  # noqa: E402

try:
    import fcntl  # noqa: F401
    HAS_FCNTL = True
except ImportError:
    HAS_FCNTL = False

CONFIG_TRIALS = 5
CONFIG_WRITES = 200
DATING_TRIALS = 300
# Seconds any one wait of the dating trials may last before it is an error.
LONGEST_WAIT = 60
PAGE = "---\ntitle: Shared\n---\nbody\n"


def a_course(root: Path) -> Path:
    course = root / "EXC2O"
    course.mkdir()
    (course / "course_config.json").write_text(json.dumps({"course_code": "EXC2O"}), encoding="utf-8")
    os.chmod(course / "course_config.json", 0o644)
    (course / ".merged_output").mkdir()
    return course


# --- F2 ----------------------------------------------------------------------

def write_the_config(path: str, tag: str, writes: int, start, lost_writes):
    import contextlib
    import io
    start.wait()
    lost = 0
    for number in range(writes):
        data = {"course_code": "EXC2O", "writer": tag, "write": number, "pad": ["x" * 40] * 400}
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            written = build_site._atomic_write_json_with_backup(Path(path), data)
        # The writer prints a failure and carries on, so a write it lost is
        # seen only here, by what it returns or what it said (#874: on
        # Windows, before the replace was asked again, 1,136 of 2,000 were
        # lost this way with a reader beside).
        if written is False or "Failed to write" in said.getvalue():
            lost += 1
    lost_writes.put(lost)


class TheConfigSurvivesTwoWriters(unittest.TestCase):

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-two-writers-"))
        self.course = a_course(self.root)
        self.config = self.course / "course_config.json"

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_every_read_is_json_and_nothing_is_left_behind(self):
        context = multiprocessing.get_context("spawn")
        reads: int = 0
        not_json: int = 0
        backups_not_json: int = 0
        lost: int = 0
        for trial in range(CONFIG_TRIALS):
            start = context.Event()
            lost_writes = context.Queue()
            writers = [context.Process(target=write_the_config,
                                       args=(str(self.config), tag, CONFIG_WRITES, start, lost_writes))
                       for tag in ("s1", "s2")]
            for writer in writers:
                writer.start()
            start.set()
            while any(writer.is_alive() for writer in writers):
                for path in (self.config, self.course / "course_config.backup.json"):
                    try:
                        text = path.read_text(encoding="utf-8")
                    except FileNotFoundError:
                        continue
                    except PermissionError:
                        # Windows only (#874): a file being replaced cannot be
                        # opened for that moment (a sharing violation, Errno
                        # 13), and a reader there must ask again; this loop
                        # does. Anywhere else it is a real failure.
                        if os.name == "nt":
                            continue
                        raise
                    reads += 1
                    try:
                        json.loads(text)
                    except ValueError:
                        if path == self.config:
                            not_json += 1
                        else:
                            backups_not_json += 1
            # Both writers have ended (the loop above waits for that), so a
            # writer that crashed fails here by its exit code, before its
            # count is asked for; a count is one small int, so it is already
            # in the queue by the time a writer that put it has exited.
            for writer in writers:
                writer.join()
                self.assertEqual(writer.exitcode, 0)
            for writer in writers:
                lost += lost_writes.get(timeout=10)
            json.loads(self.config.read_text(encoding="utf-8"))
        self.assertGreater(reads, 0)
        self.assertEqual(lost, 0, f"{lost} of {2 * CONFIG_TRIALS * CONFIG_WRITES} writes were lost")
        self.assertEqual((not_json, backups_not_json), (0, 0),
                         f"of {reads} reads {not_json} met a config and {backups_not_json} a backup that was not JSON")
        left: list = []
        for entry in self.course.iterdir():
            if entry.name.endswith(".tmp"):
                left.append(entry.name)
        self.assertEqual(left, [], "no temporary file is left beside the config")
        if os.name == "nt":
            # Windows has no 0644: a writable file reads 0o666 there (#835
            # review M2). What the code promises there is a whole file a
            # reader can open, which the reads above have checked.
            self.assertTrue(os.access(self.config, os.R_OK | os.W_OK))
        else:
            self.assertEqual(stat.S_IMODE(self.config.stat().st_mode), 0o644, "the config keeps its permissions")

    def test_a_temporary_left_by_a_killed_writer_is_removed_by_the_next(self):
        import time
        stale = self.course / ".course_config.abc123.tmp"
        stale_backup = self.course / ".course_config.backup.def456.tmp"
        fresh = self.course / ".course_config.ghi789.tmp"
        someone_elses = self.course / ".notes.old.tmp"
        teachers = self.course / "course_config notes.tmp"
        for path in (stale, stale_backup, fresh, someone_elses, teachers):
            path.write_text("left", encoding="utf-8")
        an_hour_ago = time.time() - 3600
        for path in (stale, stale_backup, someone_elses, teachers):
            os.utime(path, (an_hour_ago, an_hour_ago))
        import contextlib
        import io
        with contextlib.redirect_stdout(io.StringIO()):
            build_site._atomic_write_json_with_backup(self.config, {"course_code": "EXC2O"})
        self.assertFalse(stale.exists())
        self.assertFalse(stale_backup.exists())
        self.assertTrue(fresh.exists(), "a write in progress elsewhere is never touched")
        self.assertTrue(someone_elses.exists(), "a name this writer does not make is never touched")
        self.assertTrue(teachers.exists())

    def test_the_temporary_is_hidden_and_named_for_nobody_else(self):
        made = build_site._a_private_temporary_beside(self.config, ".course_config.")
        again = build_site._a_private_temporary_beside(self.config, ".course_config.")
        try:
            self.assertNotEqual(made, again)
            for name in (made.name, again.name):
                self.assertTrue(name.startswith(".") and name.endswith(".tmp"), name)
                self.assertNotEqual(name, "course_config.json.tmp")
        finally:
            made.unlink()
            again.unlink()


# --- F3 ----------------------------------------------------------------------

def date_the_page(page: str, key: str, trials: int, barrier, both_have_read, answers):
    for trial in range(trials):
        barrier.wait(LONGEST_WAIT)      # the page has been reset
        path = Path(page)
        # As the date pass reads it: the page's own line endings, untouched.
        with open(path, "r", encoding="utf-8", newline="") as handle:
            text = handle.read()
        lines = text.splitlines(keepends=True)
        rewritten = "".join(lines[:1] + [f"{key}: 2026-11-13\n"] + lines[1:])
        both_have_read.wait(LONGEST_WAIT)      # both date the page they both read
        answers.put((trial, key, build_site._replace_the_page_safely(path, text, rewritten)))
        barrier.wait(LONGEST_WAIT)      # both have answered


def dates_said_and_lost(page: Path, trials: int) -> tuple:
    """Two processes date one page at once, `trials` times: how many dates
    were said to be written, and how many of those were not on the page.

    The page is written and read as bytes. Written as text it has Windows line
    endings there, which are not the text the daters hand over, so every date
    would be declined and nothing measured. Every wait has an end, so a dater
    that fails ends the run with an error instead of leaving it waiting."""
    context = multiprocessing.get_context("spawn")
    barrier = context.Barrier(3)
    both_have_read = context.Barrier(2)
    answers = context.Queue()
    daters = [context.Process(target=date_the_page, daemon=True,
                              args=(str(page), key, trials, barrier, both_have_read, answers))
              for key in ("createdSection1", "createdSection2")]
    for dater in daters:
        dater.start()
    said: int = 0
    lost: int = 0
    try:
        for trial in range(trials):
            page.write_bytes(PAGE.encode("utf-8"))
            barrier.wait(LONGEST_WAIT)
            barrier.wait(LONGEST_WAIT)
            on_the_page = page.read_bytes()
            for _ in range(2):
                number, key, written = answers.get(timeout=LONGEST_WAIT)
                if number != trial:
                    raise RuntimeError(f"an answer to trial {number} came in trial {trial}")
                if written:
                    said += 1
                    if f"{key}:".encode("utf-8") not in on_the_page:
                        lost += 1
        for dater in daters:
            dater.join(timeout=LONGEST_WAIT)
    finally:
        for dater in daters:
            if dater.is_alive():
                dater.terminate()
    return said, lost


def measure_the_dates() -> None:
    """Prints one line, `DATES-LOST <n> of <m>`: of the m dates said to be
    written in DATING_TRIALS trials, the n that were not on the page. It is
    how a platform without the lock is measured (#868 on Windows)."""
    root = Path(tempfile.mkdtemp(prefix="plantoir-two-daters-"))
    try:
        page = a_course(root) / "Shared Page.md"
        said, lost = dates_said_and_lost(page, DATING_TRIALS)
    finally:
        shutil.rmtree(root, ignore_errors=True)
    print(f"DATES-LOST {lost} of {said}", flush=True)


@unittest.skipUnless(HAS_FCNTL, "the course's dating lock needs fcntl (Windows owes its own)")
class TwoSectionsDatingOnePageLoseNothing(unittest.TestCase):

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-two-daters-"))
        self.course = a_course(self.root)
        (self.course / "Unit 1").mkdir()
        self.page = self.course / "Unit 1" / "Shared Page.md"
        self.page.write_bytes(PAGE.encode("utf-8"))

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_a_date_said_to_be_written_is_on_the_page(self):
        said, lost = dates_said_and_lost(self.page, DATING_TRIALS)
        self.assertGreater(said, DATING_TRIALS // 2, "too few dates were written for this to show anything")
        self.assertEqual(lost, 0, f"in {DATING_TRIALS} trials {lost} of {said} dates said to be written were not there")
        self.assertFalse(any(entry.name.endswith(".plantoir-dating") for entry in self.page.parent.iterdir()))

    def test_the_lock_is_kept_with_the_built_website_never_among_the_teachers_files(self):
        self.assertEqual(build_site._the_course_dating_lock(self.page), self.course / ".merged_output" / ".dating.lock")
        build_site._replace_the_page_safely(self.page, PAGE, PAGE + "more\n")
        names: list = []
        for entry in self.course.rglob("*"):
            names.append(str(entry.relative_to(self.course)))
        self.assertIn(".merged_output/.dating.lock", names)
        self.assertNotIn(".dating.lock", names)

    def test_without_a_built_website_the_lock_is_in_the_temporary_folder(self):
        shutil.rmtree(self.course / ".merged_output")
        where = build_site._the_course_dating_lock(self.page)
        self.assertEqual(where.parent, Path(tempfile.gettempdir()))
        self.assertTrue(where.name.startswith("plantoir-dating-"))
        self.assertEqual(where, build_site._the_course_dating_lock(self.course / "Shared.md"),
                         "one lock for the whole course")

    def test_a_page_outside_any_course_is_dated_unlocked_as_before(self):
        loose = self.root / "loose.md"
        loose.write_bytes(PAGE.encode("utf-8"))
        self.assertIsNone(build_site._the_course_dating_lock(loose))
        self.assertTrue(build_site._replace_the_page_safely(loose, PAGE, PAGE + "more\n"))


if __name__ == "__main__":
    if sys.argv[1:] == ["--measure-dates"]:
        measure_the_dates()
    else:
        unittest.main()
