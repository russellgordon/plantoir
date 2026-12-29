#!/usr/bin/env python3
"""
Every tune Plantoir shows somebody (#852) is one a class website draws and
plays: on the pages of the ready-made courses, in the assistants' skills and
in Help. A tune taught wrong would be copied, and then not played.

Reading each tune needs Python alone. Drawing each one, and asking the player
which sounds it needs, needs the music engine and Node; with
PLANTOIR_VENDOR_DIR naming the folder that holds `music-engine` it runs on a
Mac too.

    python3 -B scripts/test_music_is_taught.py
"""
import re
import shutil
import unittest
from pathlib import Path

import music
import test_music

REPOSITORY = Path(__file__).resolve().parent.parent
SKILLS = REPOSITORY / "support" / "agent_guidance" / "skills"
HELP_PAGES = REPOSITORY / "help" / "pages"
COURSES = REPOSITORY / "support" / "example_content"
MUSIC_COURSE = COURSES / "AMU1O"

# A tune as it is written, also inside the longer fence that shows it to a
# reader: that reader copies it.
A_TUNE = re.compile(r"^```abc\n(.*?)\n```$", re.MULTILINE | re.DOTALL)

# Each sound is a download on the teacher's first build of the course, and
# weight in every site made from it (0.62 to 2.25 MB each).
SOUNDS_THE_MUSIC_COURSE_USES = {"acoustic_grand_piano", "flute", "trumpet", "cello", "woodblock"}


def tunes_in(folder: Path) -> list:
    """[(where, the tune)] for every tune written on the pages of `folder`."""
    found = []
    for path in sorted(folder.rglob("*.md")):
        text = path.read_text(encoding="utf-8")
        for number, match in enumerate(A_TUNE.finditer(text), start=1):
            found.append((f"{path.relative_to(REPOSITORY).as_posix()}, tune {number}", match.group(1)))
    return found


class MusicIsTaughtTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        test_music.use_the_repository_contract()
        cls.course = tunes_in(MUSIC_COURSE)
        cls.taught = tunes_in(COURSES) + tunes_in(SKILLS) + tunes_in(HELP_PAGES)

    def test_the_music_course_has_tunes_on_many_pages(self):
        pages = set()
        for where, _ in self.course:
            pages.add(where.rsplit(", tune ", 1)[0])
        self.assertGreaterEqual(len(self.course), 35)
        self.assertGreaterEqual(len(pages), 20)

    def test_every_tune_says_what_a_screen_reader_reads(self):
        for where, body in self.taught:
            with self.subTest(where):
                self.assertTrue(music.read_settings(body)["alt"])

    def test_every_sound_named_is_one_there_is(self):
        for where, body in self.taught:
            with self.subTest(where):
                settings = music.read_settings(body)
                self.assertEqual(settings["notes"], [])
                self.assertEqual(music.tune_as_played(body, settings)["problems"], [])

    def test_no_tune_holds_the_marks_of_a_hidden_note(self):
        for where, body in self.taught:
            with self.subTest(where):
                self.assertNotIn("%%", body)

    def test_no_tune_is_inside_a_choice_of_a_question(self):
        for path in sorted(COURSES.rglob("*.md")):
            text = path.read_text(encoding="utf-8")
            if "```abc" in text:
                with self.subTest(path.relative_to(REPOSITORY).as_posix()):
                    self.assertEqual(music.tunes_in_quiz_choices(text), set())

    def test_every_tune_is_drawn_and_plays(self):
        if not (music.engine_dir() / "node_modules" / "abcjs" / "package.json").is_file():
            self.skipTest(f"no music engine at {music.engine_dir()}; PLANTOIR_VENDOR_DIR names the folder that holds it")
        if shutil.which("node") is None:
            self.skipTest("no node on PATH")
        command = music.helper_command()
        command[1] = str(REPOSITORY / "support" / "music" / "plantoir-music.mjs")
        jobs = []
        for number, (_, body) in enumerate(self.taught):
            played = music.tune_as_played(body, music.read_settings(body))
            jobs.append({"id": str(number), "abc": played["abc"]})
        said = []
        answers = music.draw_all(jobs, command, printer=said.append)
        self.assertEqual(said, [])
        course_sounds = set()
        in_the_course = {where for where, _ in self.course}
        for number, (where, body) in enumerate(self.taught):
            with self.subTest(where):
                answer = answers[str(number)]
                self.assertTrue(answer["ok"], answer)
                self.assertEqual(answer["warnings"], [])
                self.assertGreater(answer["notes"], 0)
                if music.read_settings(body)["play"]:
                    self.assertTrue(music.can_play(answer["programs"]), "drawn with no Play button")
                    if where in in_the_course:
                        for program in answer["programs"]:
                            course_sounds.add(music.sound_names()[program])
        self.assertEqual(course_sounds, SOUNDS_THE_MUSIC_COURSE_USES)


if __name__ == "__main__":
    unittest.main()
