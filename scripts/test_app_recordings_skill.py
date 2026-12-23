#!/usr/bin/env python3
"""
The plantoir-app-recordings skill (#1080): a still or a short video of an app
running, for a course page.

- the skill in contracts/shared-rules.json -> printablePages.agentGuidance
  .appRecordingsSkill ships, is named as its folder and has a description
  short enough for an assistant to load;
- every tool listed there ships, nothing else is in tools/, and the skill
  names each one;
- both root files and every skill in mentionedBy point at it;
- it says every mustSay phrase;
- a video is of ONE window, by its window number: rec.swift asks for that
  window alone, and no tool or sentence describes filming the screen or a
  region of it (a hard rule of the owner's, 2026-12-17);
- frames writes the last frame whole, for the look at the corners;
- no tool opts out of Swift's data-race check or waits on a semaphore;
- on a Mac with swiftc, each tool compiles in Swift 6 mode with no warning.
  Nothing is run: a tool that draws, clicks or records would take the screen.

Stdlib only. The compile case skips, saying so, away from a Mac.
"""
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[1]
GUIDANCE = REPOSITORY / "support" / "agent_guidance"
SKILLS = GUIDANCE / "skills"
CAN_COMPILE = sys.platform == "darwin" and shutil.which("swiftc") is not None


def guidance():
    with open(REPOSITORY / "contracts" / "shared-rules.json", encoding="utf-8") as handle:
        return json.load(handle)["printablePages"]["agentGuidance"]


def fold(text):
    return re.sub(r"\s+", " ", text)


class TheAppRecordingsSkill(unittest.TestCase):

    def setUp(self):
        self.rules = guidance()["appRecordingsSkill"]
        self.name = self.rules["skill"]
        self.folder = SKILLS / self.name
        self.text = (self.folder / "SKILL.md").read_text(encoding="utf-8")

    def test_it_is_named_as_its_folder_with_a_short_enough_description(self):
        self.assertIn("\nname: " + self.name + "\n", self.text)
        description = re.search(r"^description: (.*)$", self.text, re.MULTILINE).group(1)
        self.assertLessEqual(len(description), 1024)

    def test_every_tool_ships_and_is_named(self):
        on_disk = set()
        for path in (self.folder / "tools").iterdir():
            on_disk.add("tools/" + path.name)
        self.assertEqual(set(self.rules["tools"]), on_disk)
        for tool in self.rules["tools"]:
            self.assertIn("`" + tool + "`", self.text)

    def test_every_route_to_it_names_it(self):
        for name in guidance()["rootFiles"]:
            root = (GUIDANCE / name).read_text(encoding="utf-8")
            self.assertIn("skills/" + self.name + "/SKILL.md", root, name)
        for name in self.rules["mentionedBy"]:
            other = (SKILLS / name / "SKILL.md").read_text(encoding="utf-8")
            self.assertIn("`" + self.name + "`", other, name)

    def test_it_says_what_it_must(self):
        folded = fold(self.text)
        phrases = guidance()["mustSay"][self.name]
        self.assertTrue(phrases)
        for phrase in phrases:
            self.assertIn(fold(phrase), folded)

    def test_no_tool_opts_out_of_the_data_race_check(self):
        for tool in self.rules["tools"]:
            source = (self.folder / tool).read_text(encoding="utf-8")
            for banned in ("nonisolated(unsafe)", "@unchecked", "DispatchSemaphore", "DispatchQueue"):
                self.assertNotIn(banned, source, tool)

    def test_a_video_is_of_one_window_never_the_screen_or_a_region(self):
        recorder = (self.folder / "tools" / "rec.swift").read_text(encoding="utf-8")
        self.assertIn("SCContentFilter(desktopIndependentWindow:", recorder)
        # Without a word to the window server first, that filter stops a command line program.
        self.assertIn("_ = CGMainDisplayID()", recorder)
        for tool in self.rules["tools"]:
            source = (self.folder / tool).read_text(encoding="utf-8")
            for banned in ("SCContentFilter(display", "sourceRect", "SCDisplay", "content.displays",
                           "CGDisplayStream", "CGDisplayCreateImage", "CGWindowListCreateImage",
                           "AVCaptureScreenInput", "captureImage(in", "screencapture"):
                self.assertNotIn(banned, source, tool)
            self.assertNotRegex(source.lower(), r"rectangle|region", tool)
        folded = fold(self.text)
        self.assertIn("rec out.mov <seconds> <window number>", folded)
        self.assertNotIn("rectangle", folded.lower())
        # The only capture command in the skill names a window; the only region is the one it forbids.
        for command in re.findall(r"^\s*screencapture .*$", self.text, re.MULTILINE):
            self.assertRegex(command, r" -l <window number> ")
        self.assertEqual(len(re.findall("region", folded.lower())), len(re.findall("never the screen or a region", folded.lower()))
                         + folded.count("never a region of the screen"))

    def test_the_backdrop_never_ends_up_over_the_app(self):
        folded = fold(self.text)
        self.assertIn("The backdrop comes up in front of everything, the app included", folded)

    def test_frames_writes_the_last_frame_whole(self):
        self.assertIn("-last.png", (self.folder / "tools" / "frames.swift").read_text(encoding="utf-8"))
        self.assertIn("frames-last.png", self.text)

    @unittest.skipUnless(CAN_COMPILE, "needs a Mac with swiftc; skipped")
    def test_every_tool_compiles_in_swift_6_with_no_warning(self):
        with tempfile.TemporaryDirectory() as temporary:
            for tool in self.rules["tools"]:
                program = Path(temporary) / Path(tool).stem
                result = subprocess.run(
                    ["swiftc", "-swift-version", "6", "-O", str(self.folder / tool), "-o", str(program)],
                    capture_output=True, text=True, timeout=300)
                output = result.stdout + result.stderr
                self.assertEqual(result.returncode, 0, tool + ":\n" + output)
                self.assertNotIn("warning:", output, tool)
                self.assertTrue(program.exists(), tool)


if __name__ == "__main__":
    unittest.main()
