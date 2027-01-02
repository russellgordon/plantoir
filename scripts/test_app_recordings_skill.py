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
  Nothing is run: a tool that draws, clicks or records would take the screen;
- the Windows tools (#1138, tools-windows/) can ask Windows for a window and
  for nothing else, clear what is behind it first, press only in that window,
  and know nothing of sound. What they refuse with is the contract's.
  Plantoir.Tests' OneWindowToolTests compiles them, on Windows.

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


WINDOWS_TOOLS = SKILLS / "plantoir-app-recordings" / "tools-windows"


def refusals(source):
    """Every sentence a C# source refuses or fails with, {} for each part that is filled in."""
    found = set()
    for start in re.finditer(r'(?:new Refused\(|return )(?=")', source):
        sentence, rest, depth, filled = "", source[start.end():], 0, False
        while rest:
            literal = re.match(r'"((?:[^"\\]|\\.)*)"', rest)
            if literal and depth == 0:
                sentence, filled, rest = sentence + literal.group(1), False, rest[literal.end():]
                continue
            letter, rest = rest[0], rest[1:]
            if depth == 0 and letter in ");":
                break
            depth += {"(": 1, ")": -1}.get(letter, 0)
            if not filled and letter not in " +\n":
                sentence, filled = sentence + "{}", True
        if sentence.endswith("."):
            found.add(sentence)
    return found


class TheWindowsTools(unittest.TestCase):
    """No tool can take a picture of anything but one window named by its
    handle, and no click lands on anything but that window."""

    def setUp(self):
        self.window = (WINDOWS_TOOLS / "window.cs").read_text(encoding="utf-8")
        self.pointer = (WINDOWS_TOOLS / "pointer.cs").read_text(encoding="utf-8")

    def test_there_are_two_and_no_other(self):
        names = []
        for path in WINDOWS_TOOLS.iterdir():
            names.append(path.name)
        self.assertEqual(["pointer.cs", "window.cs"], sorted(names))

    def test_neither_can_take_the_screen_or_ask_for_a_picker(self):
        for name, source in (("window.cs", self.window), ("pointer.cs", self.pointer)):
            for banned in ("CreateForMonitor", "TryCreateFromDisplayId", "CopyFromScreen", "BitBlt", "PrintWindow",
                           "GetDesktopWindow", "GetDC(", "GetWindowDC", "GraphicsCapturePicker", "RequestAccessAsync",
                           "Windows.Forms", "mouse_event", "SetCursorPos",
                           # Popups of ANOTHER app that lie over the window would come into the picture with it.
                           "IncludeSecondaryWindows"):
                self.assertNotIn(banned, source, name)

    def test_neither_knows_of_sound(self):
        for name, source in (("window.cs", self.window), ("pointer.cs", self.pointer)):
            for banned in ("MediaCapture", "AudioGraph", "AudioStreamDescriptor", "SystemSounds", "Beep", "waveIn",
                           "waveOut", "SoundPlayer", "MediaPlayer", "MessageBox"):
                self.assertNotIn(banned, source, name)
        self.assertIn("profile.Audio = null;", self.window)

    def test_the_one_way_to_a_picture_asks_the_rule_first(self):
        self.assertEqual(1, self.window.count("items.CreateForWindow(window, ref kind)"))
        self.assertEqual(2, self.window.count("CreateForWindow"))  # its declaration and that one use
        body = self.window.split("private static GraphicsCaptureItem ItemFor(IntPtr window)")[1]
        self.assertRegex(body, r"^\s*\{\s*OneWindow\.MustBe\(window\);")

    def test_what_is_behind_is_cleared_before_and_asked_at_every_picture(self):
        # Windows' Acrylic paints what is behind a window into the window's own picture.
        start = self.window.split("public async Task Start()")[1].split("    }\n")[0]
        self.assertIn("clear = new ClearBehind(window);", start)
        self.assertLess(start.index("clear = new ClearBehind(window);"), start.index("session.StartCapture();"))
        # For a still and a video alike, the picture is as big as the window.
        self.assertLess(start.index("edges.Right - edges.Left != Width"), start.index("session.StartCapture();"))
        self.assertEqual(1, self.window.count("StartCapture()"))
        newest = self.window.split("private Direct3D11CaptureFrame Newest()")[1].split("    }\n")[0]
        self.assertLess(newest.index("clear.MustBeClear();"), newest.index("return newest;"))
        # Both ways to a picture go through Newest.
        self.assertEqual(2, self.window.count("Newest().Surface"))
        self.assertNotIn("newest.Surface", self.window)
        asked = self.window.split("public void MustBeClear()")[1].split("    }\n")[0]
        self.assertIn("if (BeforeTheTake.IsAcrylic(window)) throw ShowsThrough();", asked)
        # A window whose app may paint the blur itself is refused, and before any window is changed.
        self.assertIn("MustNotPaintABlurItself();", asked)
        self.assertIn("IsAnothersAndNear(next)", asked)
        # File Explorer's dialogs count as being behind: only the wallpaper and the taskbars do not.
        near = self.window.split("private bool IsAnothersAndNear(")[1].split("    }\n")[0]
        self.assertIn("!OneWindow.IsWallpaperOrTaskbar(other)", near)
        self.assertNotIn("IsWindowsOwn", near)
        # What will be changed is written down before anything is: a take can be cut off at any moment.
        looked = self.window.split("public BeforeTheTake(IntPtr window, List<IntPtr> toPutAside)")[1].split("\n    }\n")[0]
        self.assertIn("WriteItDown();", looked)
        for change in ("ShowWindow", "SetWindowPos", "DwmSetWindowAttribute", "DrawPlain", "PutAside()"):
            self.assertNotIn(change, looked)
        main = self.window.split("public static int Main(")[1]
        self.assertLess(main.index("BeforeTheTake.PutBackWhatWasLeft();"), main.index("Run(arguments)"))
        made = self.window.split("public ClearBehind(IntPtr window)")[1]
        self.assertRegex(made, r"^\s*\{\s*this\.window = window;\s*MustNotPaintABlurItself\(\);")
        self.assertRegex(made, r"before = new BeforeTheTake\(window, WhatToPutAside\(\)\);\s+try\s+\{\s+DrawPlain\(\);\s+before\.PutAside\(\);\s+MustBeClear\(\);")

    def test_its_refusals_are_the_contracts(self):
        expected = []
        for sentence in guidance()["appRecordingsSkill"]["windowsToolRefusals"]["sentences"].values():
            expected.append(re.sub(r"\{\w+\}", "{}", sentence))
        self.assertEqual(sorted(expected), sorted(refusals(self.window) | refusals(self.pointer)))

    def test_a_press_is_made_in_one_place_after_asking_twice(self):
        self.assertEqual(1, self.pointer.count("SendInput(1,"))
        body = self.pointer.split("public static int Click(")[1].split("Console.WriteLine(\"clicked\")")[0]
        press = "Send(target, isLeftHanded ? RightDown : LeftDown)"
        self.assertEqual(1, self.pointer.count(press))
        self.assertEqual(1, self.pointer.count("RightDown :"))
        self.assertEqual(2, body.count("MustBeAt(window, target);"))
        self.assertLess(body.rindex("MustBeAt(window, target);"), body.index(press))
        self.assertLess(body.index("GlideTo(target);"), body.rindex("MustBeAt(window, target);"))

    def test_they_need_nothing_the_windows_sdk_brings(self):
        # Its types ask for a Windows.winmd that is on no computer without the SDK (error CS0012, seen in a VM).
        self.assertNotIn("System.Runtime.WindowsRuntime.dll", self.window)
        self.assertNotIn("Windows Kits", self.window)

    def test_the_compiler_in_windows_can_read_them(self):
        # It knows C# 5: these three are the slips a newer compiler would let by.
        for name, source in (("window.cs", self.window), ("pointer.cs", self.pointer)):
            code = re.sub(r"//[^\n]*", "", source)
            self.assertNotRegex(code, r'\$"|\?\.[A-Za-z]', name)
            self.assertNotRegex(code, r"=> |\bnameof\(|\bout var\b", name)


if __name__ == "__main__":
    unittest.main()
