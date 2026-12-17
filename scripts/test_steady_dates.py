#!/usr/bin/env python3
"""
Steady dates (#1085 F2): the date of a teacher's page on the website never
depends on when the website was built (the build's own pages, My Progress and
the coverage maps, are the exception: documentation 05).

- A page reached from a class only through another page, with no date of its
  own, takes the first day of class, as its neighbours do; one with its own
  date keeps it; one a class links to directly keeps the class's (#275, #276).
- A page still without a date at the end takes the day the teacher last
  changed it, read from the teacher's own file (from the build's copy only when
  no source is recorded). Only the build's copy is written, never the
  teacher's page.

Run in the image by verify.sh:

    docker run --rm quartz-teacher:dev-test python3 /opt/scripts/test_steady_dates.py
"""
# ---- runs in the image (#907) ----
# verify.sh runs this file's tests in the image, where python-frontmatter and
# the PyYAML it reads with are installed. Run directly on a Mac whose Python
# has neither, it says so in one line and exits 77, so a caller can tell it
# from a failure (1). Anywhere else, the image and Windows' fetched runtime
# included, a missing module stays the failure it is. A mode that needs
# neither module is let through: `--site`, test_page_sources.py's, which
# verify.sh runs on the host after its build.
import sys as _sys
if _sys.platform == "darwin" and _sys.argv[1:2] != ["--site"]:
    try:
        import frontmatter as _frontmatter  # noqa: F401
    except ModuleNotFoundError as _missing:
        print(f"{_sys.argv[0].replace(chr(92), '/').rsplit('/', 1)[-1]}: needs the module {_missing.name}, which this Python does not have; verify.sh runs it in the image, where it is installed (exit 77)")
        _sys.exit(77)
# ---- end of runs in the image ----

import contextlib
import io
import json
import os
import shutil
import subprocess
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path

import build_site


def read_text(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def write_page(path: Path, front: str, body: str = "Text.\n") -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(f"---\n{front}---\n{body}", encoding="utf-8")


def created_of(path: Path):
    for line in read_text(path).splitlines():
        if line.startswith("created:"):
            return line.split(":", 1)[1].strip().strip("'\"")
    return None


class SteadyDateTests(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.folder, True)
        self.content = self.folder / "content"
        build_site._when_undated_pages_last_changed.clear()
        self.addCleanup(build_site._when_undated_pages_last_changed.clear)
        self.changed_at = datetime(2026, 9, 14, 15, 30, tzinfo=timezone.utc).timestamp()

    def copy_in(self, relative: str, front: str, body: str = "Text.\n") -> Path:
        page = self.content / relative
        write_page(page, front, body)
        os.utime(page, (self.changed_at, self.changed_at))
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.process_frontmatter(page, 1)
        return page

    def test_a_page_reached_through_another_takes_the_first_day_of_class(self):
        self.copy_in("Classes/Unit 1, Day 1.md", "title: Unit 1, Day 1\ncreated: 2026-09-08T08:00:00.000-0400\n",
                     "See [[Lesson]].\n")
        self.copy_in("Lessons/Lesson.md", "title: Lesson\n", "See [[Deeper]].\n")
        deeper = self.copy_in("Lessons/Deeper.md", "title: Deeper\n")
        kept = self.copy_in("Lessons/Kept.md", "title: Kept\ncreated: 2026-10-01T09:00:00.000-0400\n")
        lesson_links_kept = self.content / "Lessons" / "Lesson.md"
        lesson_links_kept.write_text(read_text(lesson_links_kept) + "And [[Kept]].\n", encoding="utf-8")
        first_day = build_site._parse_created_value("2026-09-08T08:00:00.000-0400")
        build_site._sync_non_class_pages_created(self.content, first_day)
        self.assertEqual(created_of(deeper), "2026-09-08T08:00:00.000-0400")
        self.assertEqual(created_of(kept), "2026-10-01T09:00:00.000-0400")

    def test_a_page_still_undated_takes_the_day_it_was_last_changed(self):
        page = self.copy_in("Notes/Undated.md", "title: Undated\n")
        own = self.copy_in("Notes/Own.md", "title: Own\ncreated: 2026-10-01T09:00:00.000-0400\n")
        with contextlib.redirect_stdout(io.StringIO()):
            dated = build_site._date_the_pages_still_undated(self.content)
        self.assertEqual(dated, 1)
        self.assertEqual(created_of(page), build_site._format_created_timestamp_from_dt(
            datetime.fromtimestamp(self.changed_at, tz=timezone.utc)))
        self.assertEqual(created_of(own), "2026-10-01T09:00:00.000-0400")

    def test_the_date_is_the_same_on_every_build(self):
        dates = []
        for _ in range(2):
            build_site._when_undated_pages_last_changed.clear()
            page = self.copy_in("Notes/Undated.md", "title: Undated\n")
            build_site._date_the_pages_still_undated(self.content)
            dates.append(created_of(page))
        self.assertEqual(dates[0], dates[1])

    def test_a_page_read_twice_keeps_the_day_the_teacher_changed_it(self):
        # A shared page in a folder that is also per-section: the second
        # reading meets a copy the build has already rewritten.
        teacher_page = self.folder / "teacher" / "Undated.md"
        write_page(teacher_page, "title: Undated\n")
        os.utime(teacher_page, (self.changed_at, self.changed_at))
        page = self.content / "Notes" / "Undated.md"
        page.parent.mkdir(parents=True)
        shutil.copy2(teacher_page, page)
        build_site.forget_vault_sources()
        self.addCleanup(build_site.forget_vault_sources)
        build_site.remember_vault_source(page, teacher_page, False)
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.process_frontmatter(page, 1)
            build_site.process_frontmatter(page, 1)
            build_site._date_the_pages_still_undated(self.content)
        self.assertEqual(created_of(page), build_site._format_created_timestamp_from_dt(
            datetime.fromtimestamp(self.changed_at, tz=timezone.utc)))

    def test_only_pages_inside_the_build_copy_are_written(self):
        teacher_page = self.folder / "teacher" / "Undated.md"
        write_page(teacher_page, "title: Undated\n")
        build_site._when_undated_pages_last_changed[teacher_page.resolve()] = self.changed_at
        self.content.mkdir()
        build_site._date_the_pages_still_undated(self.content)
        self.assertIsNone(created_of(teacher_page))


if __name__ == "__main__":
    unittest.main(verbosity=2)
