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

Three more files were still read, changed and written with no guard (the
review of #868, 2026-12-24):

  * the excluded-folder note, put into a folder's own index.md: the page was
    emptied and then filled, so a second build that read in between wrote the
    note over nothing, and the teacher's page was gone;
  * `course_config.json` again: whole since F2, but the second build's rename
    could still throw away the folder the first had just added;
  * `courses/.gitignore`, rewritten by every deploy, whatever it held.

The real functions from build_site.py and deploy.py, two processes at a time. Pure stdlib,
no Docker, no network. The lock is flock, and LockFileEx on Windows (#868).
Listed in verify.sh's step 0. Run with:

    python3 scripts/test_shared_writes_two_at_once.py

`--measure-dates` runs only F3's trial and prints one line, `DATES-LOST <n> of
<m>`: 0 with the lock.
"""

import ast
import contextlib
import io
import json
import multiprocessing
import os
import shutil
import stat
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import build_site  # noqa: E402
import deploy  # noqa: E402

CONFIG_TRIALS = 5
CONFIG_WRITES = 200
DATING_TRIALS = 300
NOTE_TRIALS = 1000
NOTE_AND_DATE_TRIALS = 50
NEW_FOLDER_TRIALS = 100
GITIGNORE_TRIALS = 2000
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
    written in DATING_TRIALS trials, the n that were not on the page (#868)."""
    root = Path(tempfile.mkdtemp(prefix="plantoir-two-daters-"))
    try:
        page = a_course(root) / "Shared Page.md"
        said, lost = dates_said_and_lost(page, DATING_TRIALS)
    finally:
        shutil.rmtree(root, ignore_errors=True)
    print(f"DATES-LOST {lost} of {said}", flush=True)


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
            names.append(entry.relative_to(self.course).as_posix())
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


# --- The excluded-folder note, the settings and .gitignore (#868) -------------

def two_at_once(target, arguments_of_each, trials: int, before_each, after_each) -> None:
    """Runs `target(*arguments, trials, barrier, both_have_read)` in two
    processes, trial by trial: `before_each(trial)` with both waiting, then
    both at once, then `after_each(trial)` with both done. Every wait has an
    end, and a process that fails ends the run with an error."""
    context = multiprocessing.get_context("spawn")
    barrier = context.Barrier(3)
    both_have_read = context.Barrier(2)
    workers = []
    for arguments in arguments_of_each:
        workers.append(context.Process(target=target, daemon=True,
                                       args=(*arguments, trials, barrier, both_have_read)))
    for worker in workers:
        worker.start()
    try:
        for trial in range(trials):
            before_each(trial)
            barrier.wait(LONGEST_WAIT)
            barrier.wait(LONGEST_WAIT)
            after_each(trial)
        for worker in workers:
            worker.join(timeout=LONGEST_WAIT)
    finally:
        for worker in workers:
            if worker.is_alive():
                worker.terminate()


# Long enough that emptying the page and filling it again is not one instant.
TEACHERS_PAGE = "---\ntitle: Old Unit\n---\n" + "A line the teacher wrote.\n" * 2000


def note_the_page(page: str, trials: int, barrier, both_have_read):
    start, end, body = build_site._get_excluded_note_config()
    for _ in range(trials):
        barrier.wait(LONGEST_WAIT)
        with contextlib.redirect_stdout(io.StringIO()):
            build_site._apply_sentinel_note(Path(page), start, end, body)
        barrier.wait(LONGEST_WAIT)


def note_or_date_the_page(page: str, does: str, dates_written: str,
                          trials: int, barrier, both_have_read):
    """One of the two puts the note in and the other a date, each from the
    page as it was before either wrote; the date is written first, in the
    instant between the note's reading of the page and its writing."""
    start, end, body = build_site._get_excluded_note_config()
    reading = build_site._read_index_page
    first_reading = [True]

    def read_with_the_other(file_path):
        answer = reading(file_path)
        if first_reading[0]:
            first_reading[0] = False
            both_have_read.wait(LONGEST_WAIT)
            if does == "note":
                both_have_read.wait(LONGEST_WAIT)      # the date is written
        return answer

    build_site._read_index_page = read_with_the_other
    for trial in range(trials):
        first_reading[0] = True
        barrier.wait(LONGEST_WAIT)
        if does == "note":
            with contextlib.redirect_stdout(io.StringIO()):
                build_site._apply_sentinel_note(Path(page), start, end, body)
        else:
            _, text = build_site._read_index_page(Path(page))
            dated = text.replace("---\n", "---\ncreatedSection2: 2026-11-13\n", 1)
            if build_site._replace_the_page_safely(Path(page), text, dated):
                (Path(dates_written) / str(trial)).touch()
            both_have_read.wait(LONGEST_WAIT)
        barrier.wait(LONGEST_WAIT)


class AFolderNoteLosesNothingOfThePage(unittest.TestCase):

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-two-notes-"))
        self.course = a_course(self.root)
        (self.course / "Old Unit").mkdir()
        self.page = self.course / "Old Unit" / "index.md"

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def start_the_page_again(self, trial: int) -> None:
        self.page.write_bytes(TEACHERS_PAGE.encode("utf-8"))

    def test_two_builds_adding_the_note_leave_the_teachers_page_whole(self):
        start, end, body = build_site._get_excluded_note_config()
        expected = build_site._text_with_sentinel_note(TEACHERS_PAGE, start, end, body).encode("utf-8")
        shorter: list = []
        not_as_expected: list = []

        def look(trial: int) -> None:
            left = self.page.read_bytes()
            if len(left) < len(TEACHERS_PAGE):
                shorter.append(trial)
            if left != expected:
                not_as_expected.append(trial)

        two_at_once(note_the_page, [(str(self.page),), (str(self.page),)], NOTE_TRIALS,
                    self.start_the_page_again, look)
        self.assertEqual((len(shorter), len(not_as_expected)), (0, 0),
                         f"of {NOTE_TRIALS} pages {len(shorter)} lost the teacher's words and "
                         f"{len(not_as_expected)} were not the page with one note")
        self.assertEqual(os.listdir(self.page.parent), ["index.md"], "nothing is left beside the page")

    def test_the_note_and_a_date_written_at_once_are_both_kept(self):
        dates_written = self.root / "dates"
        dates_written.mkdir()
        lost_dates: list = []
        lost_notes: list = []

        def look(trial: int) -> None:
            left = self.page.read_bytes()
            if (dates_written / str(trial)).exists() and b"createdSection2:" not in left:
                lost_dates.append(trial)
            if b"plantoir:excluded-folder-note:start" not in left:
                lost_notes.append(trial)

        two_at_once(note_or_date_the_page,
                    [(str(self.page), "note", str(dates_written)), (str(self.page), "date", str(dates_written))],
                    NOTE_AND_DATE_TRIALS, self.start_the_page_again, look)
        said = len(list(dates_written.iterdir()))
        self.assertEqual(said, NOTE_AND_DATE_TRIALS, "a date was not written, so its trial showed nothing")
        self.assertEqual((len(lost_dates), len(lost_notes)), (0, 0),
                         f"in {NOTE_AND_DATE_TRIALS} trials {len(lost_dates)} of {said} dates said to be written "
                         f"and {len(lost_notes)} notes were not on the page")

    def test_a_locked_page_is_left_as_it_is_and_said_so(self):
        start, end, body = build_site._get_excluded_note_config()
        self.start_the_page_again(0)
        os.chmod(self.page, 0o444)
        said = io.StringIO()
        try:
            with contextlib.redirect_stdout(said):
                build_site._apply_sentinel_note(self.page, start, end, body)
            self.assertEqual(self.page.read_bytes(), TEACHERS_PAGE.encode("utf-8"))
        finally:
            os.chmod(self.page, 0o644)
        self.assertIn("Could not write exclusion note to", said.getvalue())
        self.assertNotIn("Added exclusion note", said.getvalue())

    def test_a_page_with_a_second_name_keeps_it(self):
        start, end, body = build_site._get_excluded_note_config()
        self.start_the_page_again(0)
        second_name = self.root / "The same page.md"
        os.link(self.page, second_name)
        with contextlib.redirect_stdout(io.StringIO()):
            build_site._apply_sentinel_note(self.page, start, end, body)
        self.assertTrue(os.path.samefile(self.page, second_name))


def preflight_a_section(course: str, section: str, trials: int, barrier, both_have_read):
    for trial in range(trials):
        barrier.wait(LONGEST_WAIT)
        config = Path(course) / "course_config.json"
        settings = build_site.BuildSettings.read_from(config)
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.preflight_the_build_settings(Path(course), Path(course) / section, config, settings)
        barrier.wait(LONGEST_WAIT)


class TwoSectionsAddingToTheSettingsLoseNothing(unittest.TestCase):

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-two-preflights-"))
        self.course = a_course(self.root)
        (self.course / "section1" / "New In One").mkdir(parents=True)
        (self.course / "section2" / "New In Two").mkdir(parents=True)
        self.config = self.course / "course_config.json"

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_a_folder_new_in_each_section_is_in_the_settings_afterwards(self):
        lost: list = []

        def start_again(trial: int) -> None:
            self.config.write_text(json.dumps({"course_code": "EXC2O"}), encoding="utf-8")

        def look(trial: int) -> None:
            left = json.loads(self.config.read_text(encoding="utf-8"))
            if sorted(left.get("per_section_folders", [])) != ["New In One", "New In Two"]:
                lost.append(trial)

        two_at_once(preflight_a_section,
                    [(str(self.course), "section1"), (str(self.course), "section2")],
                    NEW_FOLDER_TRIALS, start_again, look)
        self.assertEqual(len(lost), 0,
                         f"in {len(lost)} of {NEW_FOLDER_TRIALS} trials a section's new folder was not in the settings")


def keep_the_gitignore(courses: str, trials: int, barrier, both_have_read):
    deploy.COURSES_ROOT = Path(courses)
    for _ in range(trials):
        barrier.wait(LONGEST_WAIT)
        deploy._ensure_courses_gitignore()
        barrier.wait(LONGEST_WAIT)


class TwoDeploysKeepTheTeachersGitignore(unittest.TestCase):

    TEACHERS_LINES = b"# mine\r\n*.key\n" + b"notes to self/\n" * 200 + b"last line, with no end"
    OURS = [b"/.internal/", b"/_backups/"]

    def setUp(self):
        self.courses = Path(tempfile.mkdtemp(prefix="plantoir-two-gitignores-"))
        self.gitignore = self.courses / ".gitignore"
        self.courses_root = deploy.COURSES_ROOT
        deploy.COURSES_ROOT = self.courses

    def tearDown(self):
        deploy.COURSES_ROOT = self.courses_root
        shutil.rmtree(self.courses, ignore_errors=True)

    def test_every_line_the_teacher_wrote_is_still_there(self):
        lost: list = []
        changed: list = []
        without_ours: list = []

        def start_again(trial: int) -> None:
            self.gitignore.write_bytes(self.TEACHERS_LINES)

        def look(trial: int) -> None:
            left = self.gitignore.read_bytes()
            if b"*.key" not in left or left.count(b"notes to self/") != 200 or b"last line" not in left:
                lost.append(trial)
            if not left.startswith(self.TEACHERS_LINES):
                changed.append(trial)
            for line in self.OURS:
                if line not in left.splitlines():
                    without_ours.append(trial)

        two_at_once(keep_the_gitignore, [(str(self.courses),), (str(self.courses),)],
                    GITIGNORE_TRIALS, start_again, look)
        self.assertEqual((len(lost), len(changed), len(without_ours)), (0, 0, 0),
                         f"of {GITIGNORE_TRIALS} files {len(lost)} lost a line of the teacher's, "
                         f"{len(changed)} did not begin with them as they were, and "
                         f"{len(without_ours)} lines of Plantoir's were missing")

    def test_a_file_with_every_line_is_not_written_and_a_new_one_is_as_it_was(self):
        deploy._ensure_courses_gitignore()
        self.assertEqual(self.gitignore.read_text(encoding="utf-8"),
                         "# Dockerized Quartz for Teachers (auto-ignore)\n/.internal/\n/_backups/\n")
        os.utime(self.gitignore, (1_000_000_000, 1_000_000_000))
        deploy._ensure_courses_gitignore()
        self.assertEqual(self.gitignore.stat().st_mtime, 1_000_000_000)

    def test_a_file_that_is_not_utf8_keeps_its_lines(self):
        not_utf8 = "caf\u00e9/\n".encode("latin-1")
        self.gitignore.write_bytes(not_utf8)
        deploy._ensure_courses_gitignore()
        self.assertTrue(self.gitignore.read_bytes().startswith(not_utf8))
        self.assertIn(b"/.internal/", self.gitignore.read_bytes().splitlines())


class TheCoursesLock(unittest.TestCase):

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-course-lock-"))
        self.course = a_course(self.root)
        self.page = self.course / "Shared Page.md"
        self.page.write_bytes(PAGE.encode("utf-8"))
        self.longest = build_site._LONGEST_WAIT_FOR_THE_COURSES_LOCK
        build_site._a_wait_for_the_courses_lock_was_given_up[0] = False

    def tearDown(self):
        build_site._a_wait_for_the_courses_lock_was_given_up[0] = False
        build_site._LONGEST_WAIT_FOR_THE_COURSES_LOCK = self.longest
        shutil.rmtree(self.root, ignore_errors=True)

    def test_a_lock_never_given_back_holds_a_build_only_so_long(self):
        with build_site._HoldingTheCourseDatingLock(self.page) as holder:
            self.assertIsNotNone(holder.handle)
            build_site._LONGEST_WAIT_FOR_THE_COURSES_LOCK = 0.2
            began = time.monotonic()
            self.assertTrue(build_site._replace_the_page_safely(self.page, PAGE, PAGE + "more\n"),
                            "the build goes on, as when the lock's file cannot be opened")
            self.assertGreaterEqual(time.monotonic() - began, 0.15, "it did wait")
        # The wait given up is not left holding the lock once it is free
        # (asked as the next build would ask, which has given up no wait).
        build_site._a_wait_for_the_courses_lock_was_given_up[0] = False
        build_site._LONGEST_WAIT_FOR_THE_COURSES_LOCK = LONGEST_WAIT
        with build_site._HoldingTheCourseDatingLock(self.page) as next_holder:
            self.assertIsNotNone(next_holder.handle)

    def test_a_build_waits_that_long_once_and_not_for_each_page(self):
        pages: list = []
        for number in range(10):
            page = self.course / f"Page {number}.md"
            page.write_bytes(PAGE.encode("utf-8"))
            pages.append(page)
        with build_site._HoldingTheCourseDatingLock(self.page) as holder:
            self.assertIsNotNone(holder.handle)
            build_site._LONGEST_WAIT_FOR_THE_COURSES_LOCK = 1
            began = time.monotonic()
            for page in pages:
                self.assertTrue(build_site._replace_the_page_safely(page, PAGE, PAGE + "more\n"))
            waited = time.monotonic() - began
        self.assertGreaterEqual(waited, 0.9, "it did wait, once")
        self.assertLess(waited, 5, f"{len(pages)} pages waited {waited:.1f} s where one wait is 1 s")

    def test_a_build_that_gave_up_still_takes_a_lock_that_is_free(self):
        build_site._a_wait_for_the_courses_lock_was_given_up[0] = True
        with build_site._HoldingTheCourseDatingLock(self.page) as holder:
            self.assertIsNotNone(holder.handle)
            with build_site._HoldingTheCourseDatingLock(self.page) as second:
                self.assertIsNone(second.handle, "held elsewhere, it goes on at once without it")

    def test_nothing_that_holds_the_lock_calls_something_that_takes_it(self):
        """The lock is on an open file, so a second one in the same build
        would wait for the first. Read from the source: from every `with` of
        the lock, every function of build_site.py that can be reached."""
        source = Path(build_site.__file__).read_text(encoding="utf-8")
        functions: dict = {}
        for node in ast.parse(source).body:
            if isinstance(node, ast.FunctionDef):
                functions[node.name] = node

        def names_in(nodes) -> set:
            found: set = set()
            for node in nodes:
                for inner in ast.walk(node):
                    if isinstance(inner, ast.Name):
                        found.add(inner.id)
            return found

        holders: dict = {}
        for name, function in functions.items():
            for inner in ast.walk(function):
                if isinstance(inner, ast.With) and "_HoldingTheCourseDatingLock" in names_in(
                        [item.context_expr for item in inner.items]):
                    holders[name] = inner.body
        self.assertEqual(sorted(holders), ["_preflight", "_replace_the_page_safely"],
                         "the comment at _HoldingTheCourseDatingLock names who takes it")
        for holder, body in holders.items():
            reached: set = set()
            to_read = names_in(body)
            while to_read:
                name = to_read.pop()
                if name in reached:
                    continue
                reached.add(name)
                if name in functions:
                    to_read |= names_in([functions[name]])
            self.assertNotIn("_HoldingTheCourseDatingLock", reached, f"{holder} would wait for itself")


if __name__ == "__main__":
    if sys.argv[1:] == ["--measure-dates"]:
        measure_the_dates()
    else:
        unittest.main()
