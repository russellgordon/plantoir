"""The Windows form (#886): the folder the Windows app carries as Help. Every
page in it speaks Windows' words, and what has none is empty and refused at a
release, never the Mac's."""

from __future__ import annotations

import html
import json
import re
import shutil
import sys
import tempfile
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import unittest  # noqa: E402

from helpers import Fixture, REPO, fill_every_windows_word, run_build, run_page_search, write_webp  # noqa: E402
from helpbook.problems import Problems  # noqa: E402
from helpbook.render import HelpSource, PageRenderer, pages_in_form  # noqa: E402

FIXTURE_IDS = ["first-steps", "second-look", "send-section", "python-page", "helper-page"]


class WindowsFormTests(unittest.TestCase):
    WORDS = "windows-app/Plantoir.Core/Words.cs"

    def setUp(self) -> None:
        self.fixture = Fixture()

    def tearDown(self) -> None:
        self.fixture.close()

    def build(self) -> Path:
        code, output = self.fixture.run("--windows", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        return self.fixture.out

    def shown(self, page_id: str) -> str:
        return (self.build() / (page_id + ".html")).read_text(encoding="utf-8")

    def refused_at_a_release(self) -> str:
        release: Path = Path(self.fixture.temporary) / "release"
        code, output = self.fixture.run("--release-windows", str(release))
        self.assertNotEqual(code, 0, output)
        self.assertFalse(release.exists())
        return output

    def fill_every_windows_word(self) -> None:
        fill_every_windows_word(self.fixture)

    def test_the_folder_holds_every_page_its_list_and_the_search(self) -> None:
        folder = self.build()
        self.assertEqual(json.loads((folder / "pages.json").read_text(encoding="utf-8")), FIXTURE_IDS)
        contents = (folder / "index.html").read_text(encoding="utf-8")
        for page_id in FIXTURE_IDS:
            self.assertTrue((folder / (page_id + ".html")).exists(), page_id)
            self.assertIn('href="' + page_id + '.html"', contents)
        self.assertIn('<section id="help-results"', contents)
        self.assertIn('<script src="assets/search-index.js"></script>', contents)
        for name in ("tokens.css", "help.css", "search.js", "search-index.js"):
            self.assertTrue((folder / "assets" / name).exists(), name)

    def test_no_page_carries_a_search_form_of_its_own(self) -> None:
        for path in self.build().glob("*.html"):
            self.assertNotIn("<form", path.read_text(encoding="utf-8"), path.name)

    def test_a_page_says_pc_and_shows_the_windows_run_alone(self) -> None:
        self.fixture.page(
            "second-look",
            "On this {{machine}}.\n\n{{mac}}\nThe lid of the Mac.\n{{/mac}}\n\n{{windows}}\nThe taskbar of the {{machine}}.\n{{/windows}}\n",
        )
        self.fixture.replace("help/pages/second-look.md", "description: A fixture page.", "description: Look on your {{machine}}.")
        shown = self.shown("second-look")
        self.assertIn("On this PC.", shown)
        self.assertIn("The taskbar of the PC.", shown)
        self.assertNotIn("The lid", shown)
        self.assertIn('content="Look on your PC."', shown)
        self.assertIn('"description": "Look on your PC."', (self.fixture.out / "assets" / "search-index.js").read_text(encoding="utf-8"))
        # The other forms are as they were.
        code, output = self.fixture.run("--web", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        self.assertIn("On this Mac.", (self.fixture.out / "second-look.html").read_text(encoding="utf-8"))

    def test_one_page_says_dialog_on_a_pc_and_sheet_on_a_mac(self) -> None:
        """Ruling 222.17: one text, both forms. A Google Sheet is a product's
        name and is a Google Sheet on both."""
        tone = json.loads(self.fixture.read("help/tone.json"))
        tone["exemptions"].append({"phrase": "Google Sheet", "pages": ["second-look"], "why": "A product's name."})
        self.fixture.write("help/tone.json", json.dumps(tone, ensure_ascii=False))
        self.fixture.page(
            "second-look",
            "A {{sheet}} opens. Name a Google Sheet in it. Both {{sheets}} close.\n\n"
            "{{mac}}\nThe sheet slides down.\n{{/mac}}\n\n"
            "{{windows}}\nThe dialog has a Close button, and the {{sheet}} stays in front.\n{{/windows}}\n",
        )
        self.fixture.replace("help/pages/first-steps.md", "alt: The fixture window with", "alt: The {{sheet}}, with its two buttons, over")
        self.fixture.replace("help/pages/second-look.md", "description: A fixture page.", "description: What the {{sheet}} asks.")
        # (The Windows form shows no picture, so no alt line: the web copy's is read below.)
        shown = self.shown("second-look")
        self.assertIn("A dialog opens. Name a Google Sheet in it. Both dialogs close.", shown)
        self.assertIn("The dialog has a Close button, and the dialog stays in front.", shown)
        self.assertIn('content="What the dialog asks."', shown)
        self.assertNotIn("Google dialog", shown)
        self.assertNotIn("{{sheet", shown)
        self.assertNotRegex(shown, r"\bsheets?\b")
        # A Mac's Help, from the same text.
        code, output = self.fixture.run("--web", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        web = (self.fixture.out / "second-look.html").read_text(encoding="utf-8")
        self.assertIn("A sheet opens. Name a Google Sheet in it. Both sheets close.", web)
        self.assertIn("The sheet slides down.", web)
        self.assertIn("The sheet, with its two buttons, over", (self.fixture.out / "first-steps.html").read_text(encoding="utf-8"))
        self.assertIn("What the sheet asks.", web)

    def test_a_steps_number_counts_what_the_pc_shows(self) -> None:
        self.fixture.page(
            "second-look",
            "1. One.\n\n{{mac}}\n2. Two, on a Mac.\n{{/mac}}\n\n{{windows}}\n2. Two, on a PC.\n3. Three, on a PC.\n{{/windows}}\n",
        )
        shown = self.shown("second-look")
        self.assertIn('<ol start="2">\n<li>Two, on a PC.</li>', shown)
        self.assertNotIn("on a Mac", shown)

    def test_the_introduction_says_pc(self) -> None:
        self.fixture.write("help/pages/index.md", "---\nid: index\n---\nHelp for your {{machine}}.\n")
        self.assertIn("Help for your PC.", (self.build() / "index.html").read_text(encoding="utf-8"))

    def test_the_assistant_section_is_kept(self) -> None:
        shown = self.shown("send-section")
        self.assertIn('<a href="helper-page.html">helper page</a>', shown)

    def test_a_page_left_out_of_windows_is_not_there(self) -> None:
        outline = json.loads(self.fixture.read("help/outline.json"))
        for section in outline["sections"]:
            for entry in section["pages"]:
                if entry["id"] == "python-page":
                    entry["platforms"] = ["mac", "web"]
        self.fixture.write("help/outline.json", json.dumps(outline, ensure_ascii=False))
        folder = self.build()
        self.assertFalse((folder / "python-page.html").exists())
        self.assertNotIn("python-page", (folder / "pages.json").read_text(encoding="utf-8"))
        self.assertNotIn("python-page", (folder / "index.html").read_text(encoding="utf-8"))
        self.assertNotIn("python-page", (folder / "assets" / "search-index.js").read_text(encoding="utf-8"))

    def test_a_name_with_no_windows_words_is_empty_and_never_the_macs(self) -> None:
        self.fixture.page("second-look", "Choose {{menu:preview}}, press {{control:keep-both}} or {{key:preview}}.\n")
        shown = self.shown("second-look")
        self.assertNotIn("Section ▸ Preview", shown)
        self.assertNotIn("Keep Both Copies", shown)
        output = self.refused_at_a_release()
        self.assertIn("{{menu:preview}} has no Windows path yet: help/pages/second-look.md:8", output)
        self.assertIn("{{control:keep-both}} has no Windows label yet: ", output)
        self.assertIn("{{key:preview}} has no Windows shortcut yet: ", output)

    def label_read_from(self, label: str, file: str, source: str) -> str:
        """What a check says of a label recorded as `file`'s words."""
        controls = json.loads(self.fixture.read("help/controls.json"))
        controls["entries"]["keep-both"]["windows"] = {"label": label, "file": file}
        self.fixture.write("help/controls.json", json.dumps(controls, ensure_ascii=False))
        self.fixture.write(file, source)
        _code, output = self.fixture.run("--check")
        return output

    def test_a_label_that_drifts_from_the_app_is_refused(self) -> None:
        drifted: str = "keep-both windows label 'Keep Both' is not a string " + self.WORDS + " holds outside its comments"
        self.assertNotIn("windows label", self.label_read_from("Keep Both", self.WORDS, 'const string Keep = "Keep Both"; // was "Both"\n'))
        self.assertNotIn("windows label", self.label_read_from("Keep \"Both\"…", self.WORDS, 'const string Keep = "Keep \\"Both\\"\\u2026";\n'))
        self.assertIn(drifted, self.label_read_from("Keep Both", self.WORDS, 'const string Keep = "Keep the Two";\n'))
        # A comment, or a longer string that holds the label, is not the label.
        self.assertIn(drifted, self.label_read_from("Keep Both", self.WORDS, '/// "Keep Both" was its name.\nvar a = 1; // "Keep Both"\n/* "Keep Both" */\n'))
        self.assertIn(drifted, self.label_read_from("Keep Both", self.WORDS, 'const string Keep = "Keep Both Copies";\n'))
        view: str = "windows-app/Plantoir/Views/Look.xaml"
        self.assertNotIn("windows label", self.label_read_from("Courses & Clubs", view, '<Button Content="Courses &amp; Clubs" />\n'))
        self.assertIn("is not a string " + view, self.label_read_from("Keep Both", view, '<!-- Content="Keep Both" -->\n<Button Content="Keep" />\n'))

    def test_a_label_names_where_the_app_says_it(self) -> None:
        controls = json.loads(self.fixture.read("help/controls.json"))
        for wrong, said in (
            ({"label": "Keep Both"}, "keep-both windows label 'Keep Both' names no source"),
            ({"label": "Keep Both", "file": "windows-app/Gone.cs"}, "keep-both windows names windows-app/Gone.cs, which does not exist"),
            ({"label": "Keep Both", "file": "help/controls.json"}, "keep-both windows names help/controls.json, which is not a .cs or .xaml file of the Windows app"),
            ({"none": " "}, "keep-both windows says why Windows has no words for it, in `none`, or leaves it null"),
            ({"none": "Not there.", "label": "Keep"}, "keep-both windows says `none` and names a label too"),
        ):
            controls["entries"]["keep-both"]["windows"] = wrong
            self.fixture.write("help/controls.json", json.dumps(controls, ensure_ascii=False))
            code, output = self.fixture.run("--check")
            self.assertNotEqual(code, 0, output)
            self.assertIn(said, output)

    def test_a_control_windows_does_not_have_is_refused_where_a_page_names_it(self) -> None:
        self.fill_every_windows_word()
        controls = json.loads(self.fixture.read("help/controls.json"))
        controls["entries"]["keep-both"]["windows"] = {"none": "Windows keeps one."}
        self.fixture.write("help/controls.json", json.dumps(controls, ensure_ascii=False))
        self.fixture.page("second-look", "{{mac}}\nPress {{control:keep-both}}.\n{{/mac}}\n\n{{windows}}\nPress it.\n{{/windows}}\n")
        self.fixture.replace("help/pages/first-steps.md", "{{control:keep-both}}", "it")
        code, output = self.fixture.run("--release-windows", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        self.fixture.page("second-look", "Press {{control:keep-both}}.\n")
        self.assertNotIn("Keep Both", self.shown("second-look"))
        self.assertIn(
            "{{control:keep-both}} is not on Windows (Windows keeps one.): the page needs a passage of its own there: "
            "help/pages/second-look.md:8", self.refused_at_a_release(),
        )

    def test_a_gap_in_the_windows_form_never_stops_the_mac_or_a_developers_web_copy(self) -> None:
        self.fixture.page("second-look", "Choose {{menu:preview}}.\n")
        code, output = self.fixture.run("--check")
        self.assertEqual(code, 0, output)
        self.assertNotIn("{{menu:preview}} has no Windows path", output)
        self.assertIn("things to finish before a release", output)
        code, output = self.fixture.run("--web", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        self.assertNotIn("has no Windows", output)
        self.assertIn("The PC pages of the web copy:", output)

    def test_a_gap_stops_the_web_copy_going_live_since_it_holds_the_pc_pages(self) -> None:
        # #840, the Mac and PC switch: the website shows Windows' form of each
        # page, so a name with no Windows words would go live empty.
        self.fixture.page("second-look", "Choose {{menu:preview}}.\n")
        code, output = self.fixture.run("--release-web", str(self.fixture.out))
        self.assertNotEqual(code, 0, output)
        self.assertIn("the PC pages: {{menu:preview}} has no Windows path yet", output)
        self.assertFalse(self.fixture.out.exists())

    def test_a_release_refuses_a_stub_and_the_macs_words(self) -> None:
        self.assertIn("second-look is still a stub", self.refused_at_a_release())
        self.fill_every_windows_word()
        self.fixture.page("second-look", "Show it in the Finder of macOS.\n")
        self.assertIn(
            "help/pages/second-look.md shows a Windows reader the Mac's words: Finder, macOS", self.refused_at_a_release()
        )

    def test_a_release_refuses_each_word_only_a_mac_has(self) -> None:
        self.fill_every_windows_word()
        only_a_mac = {
            "It moves to the Trash.": "Trash",
            "Pressing Escape or Command-Period does it.": "Command",
            "Pressing Command-P prints it.": "Command",
            "To do the other one, hold Option as you press it.": "Option",
            "Control-click the row.": "Control-click",
            "Type the code and press Return.": "Return",
            "Look in the Dock.": "the Dock",
            "Choose Get Info.": "Get Info",
            "Open it with Quick Look.": "Quick Look",
            "It is kept in the Keychain.": "Keychain",
            "Drag it to the Applications folder.": "Applications folder",
            "You used Force Quit.": "Force Quit",
            "It is in the Plantoir menu.": "Plantoir menu",
            "Turn on Desktop & Documents.": "Desktop & Documents",
        }
        for sentence, word in only_a_mac.items():
            self.fixture.page("second-look", sentence + "\n")
            self.assertIn(
                "help/pages/second-look.md shows a Windows reader the Mac's words: " + word + "\n",
                self.refused_at_a_release(), sentence,
            )

    def test_words_a_pc_has_too_are_not_refused(self) -> None:
        self.fill_every_windows_word()
        self.fixture.page(
            "second-look",
            "Hold Command or Ctrl while you scroll. Open the Command Prompt or Terminal. The menu bar is at the top. "
            "Return to the page. Press Escape, Enter or the Delete key. The two options are in iCloud Drive.\n",
        )
        code, output = self.fixture.run("--release-windows", str(self.fixture.out))
        self.assertEqual(code, 0, output)

    def test_a_release_refuses_a_mac_run_with_no_windows_run(self) -> None:
        self.fill_every_windows_word()
        self.fixture.page("second-look", "1. Select it.\n\n{{mac}}\n2. Type the code.\n{{/mac}}\n")
        self.assertIn(
            "help/pages/second-look.md:10 leaves a {{mac}} run out and the page has no {{windows}} run", self.refused_at_a_release()
        )
        self.fixture.page(
            "second-look", "{{mac}}\n1. Type the code.\n{{/mac}}\n\n{{windows}}\n1. Type the code.\n{{/windows}}\n"
        )
        code, output = self.fixture.run("--release-windows", str(self.fixture.out))
        self.assertEqual(code, 0, output)

    def test_a_page_marked_as_needing_no_windows_run_is_released(self) -> None:
        self.fill_every_windows_word()
        mark = "windowsNeedsNoRun: The lid is a laptop's, and Windows has no words about it.\n"
        self.fixture.page("second-look", "Look here.\n\n{{mac}}\nMind the lid.\n{{/mac}}\n", mark)
        code, output = self.fixture.run("--release-windows", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        self.assertNotIn("Windows has no words about it", (self.fixture.out / "second-look.html").read_text(encoding="utf-8"))
        # A mark with nothing to excuse, or no reason, is refused by every build.
        self.fixture.page("second-look", "Look here.\n", mark)
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("`windowsNeedsNoRun:` is for a page with a {{mac}} run and no {{windows}} run", output)
        self.fixture.page("second-look", "{{mac}}\nMind the lid.\n{{/mac}}\n", "windowsNeedsNoRun:\n")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("`windowsNeedsNoRun:` says why Windows needs no passage of its own", output)

    def test_the_search_finds_this_pc_and_not_this_mac(self) -> None:
        self.fixture.write(
            "help/pages/second-look.md",
            "---\nid: second-look\nchecked: 2.0.0\nkeywords:\n- getting this Mac ready\ndescription: A fixture page.\n---\nLook here.\n",
        )
        outline = json.loads(self.fixture.read("help/outline.json"))
        for section in outline["sections"]:
            for entry in section["pages"]:
                if entry["id"] == "second-look":
                    entry["question"] = "Where on this Mac do I look?"
        self.fixture.write("help/outline.json", json.dumps(outline, ensure_ascii=False))
        index = (self.build() / "assets" / "search-index.js").read_text(encoding="utf-8")
        self.assertIn('"getting this PC ready"', index)
        self.assertIn('"Where on this PC do I look?"', index)
        code, output = self.fixture.run("--web", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        index = (self.fixture.out / "assets" / "search-index.js").read_text(encoding="utf-8")
        self.assertIn('"getting this Mac ready"', index)
        self.assertIn('"Where on this Mac do I look?"', index)

    def test_a_release_with_every_word_in_place_builds(self) -> None:
        self.fill_every_windows_word()
        code, output = self.fixture.run("--release-windows", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        self.assertIn("Windows' Help: 5 pages, ", output)
        self.assertNotIn("things to finish", output)
        self.assertIn("Windows send-section", (self.fixture.out / "first-steps.html").read_text(encoding="utf-8"))

    def test_the_macs_picture_is_never_shown_and_nothing_stands_in_for_it(self) -> None:
        shown = self.shown("first-steps")
        self.assertNotIn("<figure", shown)
        self.assertNotIn("first-steps-2", shown)
        self.assertFalse((self.fixture.out / "pictures").exists())

    def test_windows_own_picture_is_shown_once_it_is_ready(self) -> None:
        self.fixture.replace("help/scenes.json", '"awaiting_capture": true, "setup": "fixture", "windows": null', '"awaiting_capture": true, "setup": "fixture", "windows": true')
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("scene first-steps-1 says its Windows pictures are ready, but the two are not both in help/pictures/windows/", output)
        for theme in ("light", "dark"):
            write_webp(self.fixture.help_dir / "pictures" / "windows" / ("first-steps-1-" + theme + ".webp"), 1200, 800)
        shown = self.shown("first-steps")
        self.assertIn('src="pictures/first-steps-1-light.webp" alt="The fixture window with its sidebar on the left." width="600" height="400"', shown)
        self.assertTrue((self.fixture.out / "pictures" / "first-steps-1-dark.webp").exists())
        # The Mac's own state is its own: still awaiting capture there.
        code, output = self.fixture.run("--web", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        self.assertIn('class="placeholder"', (self.fixture.out / "first-steps.html").read_text(encoding="utf-8"))

    def test_a_windows_scene_field_is_null_or_true(self) -> None:
        self.fixture.replace("help/scenes.json", '"windows": null', '"windows": "ready"')
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("first-steps-1: windows is null, or true once", output)

    def test_the_contents_page_answers_a_search(self) -> None:
        node = shutil.which("node")
        if node is None:
            self.skipTest("node is not installed; the search was not run")
        self.fill_every_windows_word()
        report = run_page_search(node, self.build(), "zanzibarword")
        self.assertIsNone(report["threw"])
        self.assertFalse(report["hidden"])
        self.assertEqual(report["items"], [{"href": "helper-page.html", "title": report["items"][0]["title"]}])


class RealWindowsHelpTests(unittest.TestCase):
    """The real help/, built as the Windows app's build builds it."""

    NO_STRING_IN_THE_APP = [
        # The website draws these, from the contract.
        "printButton", "printPaper", "printPortrait", "printLandscape", "printQuestionsOnly", "printAnswersOnly",
        "printBoth", "codeRun", "codeStop", "codeReset", "codeOutput", "quizCheck", "quizShowAnswer",
        "myProgressTitle", "coverageHeading", "pictureEnlargerClose",
        "myProgressAllDates", "myProgressLast7Days", "myProgressLast30Days", "myProgressCustomDates",
        # Put together from parts, with the unit's word or a number in them.
        "addClassWayNextInThisUnit", "addClassWayInANewUnit", "addClassWayAsACopy",
        "sidebarRestoreQuestionRestoreSectionButton",
        # A folder's name on disk.
        "sharePlanAnswerKeysFolder",
    ]

    @classmethod
    def setUpClass(cls) -> None:
        cls.temporary = tempfile.mkdtemp(prefix="plantoir-help-windows-")
        cls.folder = Path(cls.temporary) / "Help"
        cls.code, cls.output = run_build(["--windows", str(cls.folder)])

    @classmethod
    def tearDownClass(cls) -> None:
        shutil.rmtree(cls.temporary)

    def test_every_page_of_the_outline_is_there(self) -> None:
        self.assertEqual(self.code, 0, self.output)
        outline = json.loads((REPO / "help" / "outline.json").read_text(encoding="utf-8"))
        expected = []
        for section in outline["sections"]:
            for entry in section["pages"]:
                if "windows" in entry.get("platforms", ["windows"]):
                    expected.append(entry["id"])
        self.assertEqual(json.loads((self.folder / "pages.json").read_text(encoding="utf-8")), expected)

    def test_every_link_leads_to_a_file_in_the_folder_or_to_the_web(self) -> None:
        checked: int = 0
        for path in self.folder.glob("*.html"):
            for target in re.findall(r'\b(?:href|src|srcset)="([^"]*)"', path.read_text(encoding="utf-8")):
                address: str = html.unescape(target)
                checked += 1
                if address.startswith("https://"):
                    continue
                self.assertTrue((self.folder / address.split("#")[0]).exists(), path.name + " -> " + address)
        self.assertGreater(checked, 500)

    def test_nothing_is_loaded_from_the_web(self) -> None:
        for path in self.folder.glob("*.html"):
            text = path.read_text(encoding="utf-8")
            for tag in re.findall(r"<(?:link|script|img|source|iframe)\b[^>]*>", text):
                self.assertNotIn("//", tag, path.name)

    def test_every_control_says_what_the_windows_app_shows(self) -> None:
        """The build in setUpClass refused any label the app does not hold;
        this holds that each one is recorded, and that the ones with no `file`
        are only those the app has no whole string for."""
        entries = json.loads((REPO / "help" / "controls.json").read_text(encoding="utf-8"))["entries"]
        unread = []
        for control_id in entries:
            windows = entries[control_id]["windows"]
            if windows is None:
                unread.append(control_id)
            elif "none" not in windows and "file" not in windows and control_id not in self.NO_STRING_IN_THE_APP:
                unread.append(control_id)
        self.assertEqual(unread, [])
        for control_id in self.NO_STRING_IN_THE_APP:
            self.assertEqual(list(entries[control_id]["windows"]), ["say"], control_id)

    def test_a_menu_path_is_the_pcs(self) -> None:
        text = ""
        for path in self.folder.glob("*.html"):
            text += path.read_text(encoding="utf-8")
        self.assertIn('<b class="menu">File ▸ Settings…</b>', text)
        self.assertNotIn("Plantoir ▸ ", text)
        self.assertIn("<kbd>Ctrl+Shift+D</kbd>", text)


class RealCodexFirstSessionTests(unittest.TestCase):
    """Codex on a PC cannot change a page in the session where it asks to set
    up protection (#1243, ruling 351.1, page fifty-one's 1a): Windows' Help
    says so in step 4 and under "If it does not work". The Mac's Help does not,
    because Codex asks nothing of the kind there."""

    STEP = (
        "The first time you use Codex on this PC, it asks you to set up protection for your files. "
        "Answer it, then end the session and open Codex again. It cannot change your pages until you do. "
        "If you are signed out, the assistant asks you to sign in. Plantoir answers none of these for you."
    )
    ENTRY = (
        "Codex says it cannot read or change your pages. "
        "This happens in the session where Codex asked you to set up protection for your files. "
        "End that session and choose Course \u25b8 Revise With \u25b8 Codex\u2026 again. Then ask for the change again."
    )

    def words_of_the_page(self, form: str, page_id: str) -> str:
        """The page's words as its reader sees them: no tags, single spaces.
        Rendered without building the book, so the Mac's form needs no hiutil
        and both cases run on every machine."""
        source = HelpSource(REPO, REPO / "help", Problems())
        renderer = PageRenderer(source, form, pages_in_form(source, form))
        renderer.render_all()
        text = html.unescape(re.sub(r"<[^>]+>", "", renderer.pages_html[page_id]))
        return " ".join(text.split()).replace("\u2019", "'")

    def test_windows_help_says_codex_must_be_opened_again_in_both_places(self) -> None:
        words = self.words_of_the_page("windows", "revise-with")
        self.assertEqual(words.count(self.STEP), 1, "step 4 does not say it")
        self.assertEqual(words.count(self.ENTRY), 1, "'If it does not work' does not say it")
        self.assertNotIn("Plantoir answers neither for you.", words)

    def test_the_macs_help_says_nothing_of_it(self) -> None:
        words = self.words_of_the_page("mac", "revise-with")
        self.assertIn("If you are signed out, the assistant asks you to sign in. Plantoir answers neither for you.", words)
        self.assertNotIn("set up protection", words)
        self.assertNotIn("Codex says it cannot", words)

    # Fix with Codex… and Plan a Unit with Codex… open the same Codex (ruling
    # 352.2, page fifty-two's 2a). There the way back is the button.
    ALREADY_BEING_REVISED = (
        "Plantoir says the course is already being revised. A session is already open on the course. "
        "Finish that session, then press the button again."
    )
    BUTTON_ENTRY = (
        "Codex says it cannot read or change your pages. "
        "This happens in the session where Codex asked you to set up protection for your files. "
        "End that session, then press the button again. "
        "See Revise a course with Claude Code, Codex or GitHub Copilot."
    )

    def check_windows_says_it_on(self, page_id: str) -> None:
        words = self.words_of_the_page("windows", page_id)
        self.assertEqual(words.count(self.ALREADY_BEING_REVISED + " " + self.BUTTON_ENTRY), 1, page_id + " does not say it")

    def check_the_mac_says_nothing_of_it_on(self, page_id: str) -> None:
        words = self.words_of_the_page("mac", page_id)
        self.assertIn(self.ALREADY_BEING_REVISED, words)
        self.assertNotIn("set up protection", words)
        self.assertNotIn("Codex says it cannot", words)

    def test_windows_help_says_it_on_the_fix_with_page(self) -> None:
        self.check_windows_says_it_on("fix-with")

    def test_windows_help_says_it_on_the_plan_a_unit_page(self) -> None:
        self.check_windows_says_it_on("plan-a-unit")

    def test_the_macs_help_says_nothing_of_it_on_the_fix_with_page(self) -> None:
        self.check_the_mac_says_nothing_of_it_on("fix-with")

    def test_the_macs_help_says_nothing_of_it_on_the_plan_a_unit_page(self) -> None:
        self.check_the_mac_says_nothing_of_it_on("plan-a-unit")


class RealSheetWordTests(unittest.TestCase):
    """Ruling 222.17, on the real help/: a PC's Help says dialog everywhere
    and a Mac's says sheet, from one text."""

    APP_WORDS = re.compile(r'<span class="say">.*?</span>|<b class="(?:control|menu)">.*?</b>', re.DOTALL)
    WINDOWS_RUN = re.compile(r'<div data-platform="windows">.*?<!--/windows--></div>', re.DOTALL)

    @classmethod
    def setUpClass(cls) -> None:
        cls.temporary = tempfile.mkdtemp(prefix="plantoir-help-sheet-")
        cls.windows = Path(cls.temporary) / "Help"
        cls.web = Path(cls.temporary) / "web"
        cls.windows_code, cls.windows_output = run_build(["--windows", str(cls.windows)])
        cls.web_code, cls.web_output = run_build(["--web", str(cls.web)])
        tone = json.loads((REPO / "help" / "tone.json").read_text(encoding="utf-8"))
        cls.other_sheets = {}
        for entry in tone["exemptions"]:
            if re.search(r"\bsheets?\b", entry["phrase"], re.IGNORECASE) is not None:
                for page_id in entry["pages"]:
                    cls.other_sheets.setdefault(page_id, []).append(entry["phrase"])

    @classmethod
    def tearDownClass(cls) -> None:
        shutil.rmtree(cls.temporary)

    def prose(self, path: Path, without_windows_runs: bool = False) -> str:
        """What the page itself says: its <main>, without the app's own
        sentences and labels, and without its tags."""
        text: str = path.read_text(encoding="utf-8")
        text = text[text.find("<main>"):text.find("</main>")]
        if without_windows_runs:
            text = self.WINDOWS_RUN.sub(" ", text)
        text = self.APP_WORDS.sub(" ", text)
        text = re.sub(r"<[^>]+>", " ", text)
        return " ".join(html.unescape(text).split())

    def test_no_page_of_a_pcs_help_says_sheet_for_a_dialog(self) -> None:
        self.assertEqual(self.windows_code, 0, self.windows_output)
        read: int = 0
        for path in sorted(self.windows.glob("*.html")):
            prose: str = self.prose(path)
            for phrase in sorted(self.other_sheets.get(path.stem, []), key=len, reverse=True):
                prose = prose.replace(phrase, " ")
            found = re.search(r".{0,60}\bsheets?\b.{0,30}", prose, re.IGNORECASE)
            self.assertIsNone(found, path.name + ": " + (found.group(0) if found is not None else ""))
            read += 1
        self.assertGreater(read, 80)

    def test_a_pc_reads_dialog_where_a_mac_reads_sheet(self) -> None:
        sentence: str = "A {word} opens, titled with the name of the course you are copying from."
        self.assertIn(sentence.format(word="dialog"), self.prose(self.windows / "copy-a-page.html"))
        self.assertEqual(self.web_code, 0, self.web_output)
        self.assertIn(sentence.format(word="sheet"), self.prose(self.web / "copy-a-page.html"))

    def test_a_google_sheet_is_a_google_sheet_on_a_pc(self) -> None:
        prose: str = self.prose(self.windows / "class-dates.html")
        self.assertIn("The Google Sheet must be shared.", prose)
        self.assertIn("In Google Sheets, choose Share", prose)
        self.assertNotIn("Google dialog", prose)
        self.assertNotIn("Google Dialog", prose)
        self.assertIn("When the dialog opens by itself", prose)

    def test_no_page_of_a_macs_help_says_dialog(self) -> None:
        self.assertEqual(self.web_code, 0, self.web_output)
        read: int = 0
        for path in sorted(self.web.glob("*.html")):
            prose: str = self.prose(path, without_windows_runs=True)
            found = re.search(r".{0,60}\bdialogs?\b.{0,30}", prose, re.IGNORECASE)
            self.assertIsNone(found, path.name + ": " + (found.group(0) if found is not None else ""))
            read += 1
        self.assertGreater(read, 80)
        self.assertIn("It is never a sheet.", self.prose(self.web / "synced-folder.html", without_windows_runs=True))


if __name__ == "__main__":
    unittest.main()
