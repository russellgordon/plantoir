"""The word check: machinery, tone, publish and deploy, typed counts, quoted
runs, long sentences and contract sentences typed by hand."""

from __future__ import annotations

import json
import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import unittest  # noqa: E402

from helpers import Fixture  # noqa: E402
from helpbook.words import publish_deploy_problems, typed_count_problems  # noqa: E402


class RuleTests(unittest.TestCase):
    # The cases of the reviews: correct sentences, and misuses the patterns flag
    # for the reviewer (notes, never failures, since the third review).
    CORRECT = [
        "Publish the pages, then deploy the section.",
        "Publish the class for a date.",
        "Publish or hide pages for a section.",
        "Deploy to GitHub Pages.",
        "Put your site online with Cloudflare Pages.",
        "When the site is ready, publish one class.",
        "Published pages appear on the site.",
        "Deploy sends every published page in the section.",
        "Choose videos from a publisher whose site allows embedding.",
        "A page you publish today shows on the site once you deploy.",
        "Pages you have published stay hidden from the site until you deploy.",
        "Deploy now, and the new pages appear.",
    ]
    MISUSE = [
        "Publish the site to Netlify.",
        "Publishing it online takes a while.",
        "Publish the class to section 2.",
        "Publish it to a folder on this Mac.",
        "Deploy the page for Thursday.",
        "Publish to the web when the site is ready.",
        "Publish it to your school's server.",
        "The site was published yesterday.",
        "Deploy Unit 3 so students see it.",
        "Publish it to GitHub Pages.",
    ]

    def test_correct_sentences_about_publish_and_deploy_pass(self) -> None:
        for sentence in self.CORRECT:
            with self.subTest(sentence=sentence):
                self.assertEqual(publish_deploy_problems(sentence), [])

    def test_each_misuse_of_publish_and_deploy_is_flagged_for_the_reviewer(self) -> None:
        for sentence in self.MISUSE:
            with self.subTest(sentence=sentence):
                self.assertGreater(len(publish_deploy_problems(sentence)), 0)

    def test_a_year_is_not_a_typed_count(self) -> None:
        self.assertEqual(typed_count_problems("The 2026-27 courses start in September."), [])
        self.assertEqual(len(typed_count_problems("There are 39 ready-made courses.")), 1)


class WordCheckTests(unittest.TestCase):
    def setUp(self) -> None:
        self.fixture = Fixture()

    def tearDown(self) -> None:
        self.fixture.close()

    def refused(self, body: str, expected: str) -> None:
        self.fixture.page("second-look", body)
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn(expected, output)

    def passes(self, body: str) -> str:
        self.fixture.page("second-look", body)
        code, output = self.fixture.run("--check")
        self.assertEqual(code, 0, output)
        return output

    def test_seamlessly_in_a_body_is_refused(self) -> None:
        self.refused("The site updates seamlessly.\n", "help/pages/second-look.md:8: tone: 'seamlessly'")

    def test_docker_in_alt_text_is_refused(self) -> None:
        self.fixture.replace("help/outline.json", '"scenes": 0, "sceneIds": []}', '"scenes": 1, "sceneIds": ["second-look-1"]}')
        self.fixture.replace("help/outline.json", '"sceneCount": 2', '"sceneCount": 3')
        self.fixture.replace(
            "help/scenes.json",
            '"scenes": {',
            '"scenes": {\n  "second-look-1": {"page": "second-look", "shows": "A window", "labels": [], '
            '"awaiting_capture": true, "setup": "fixture"},',
        )
        self.passes("{{picture:second-look-1}}\nalt: The window, with its sidebar.\n")
        self.refused("{{picture:second-look-1}}\nalt: The Docker window, with its sidebar.\n", "names the machinery ('Docker')")

    def test_python_in_a_code_span_passes_and_in_a_body_does_not(self) -> None:
        self.passes("Mark the block `python` in the page.\n")
        self.refused("Write it in Python.\n", "names the machinery ('Python')")

    def test_an_exemption_is_scoped_to_its_pages(self) -> None:
        # python-page carries "Python" in its body and description: exempt there only.
        code, output = self.fixture.run("--check")
        self.assertEqual(code, 0, output)

    def test_a_machinery_word_from_the_site_list_is_refused(self) -> None:
        self.refused("The model reads it.\n", "the site's MACHINERY list")

    def test_a_typed_count_is_refused(self) -> None:
        self.refused("There are 39 ready-made courses.\n", "types a count ('39' near 'courses.')")

    def test_a_count_token_is_not_a_typed_count(self) -> None:
        self.passes("There are {{count:ready_made_ontario}} ready-made courses.\n")

    def test_a_possible_misuse_of_publish_is_a_note_for_the_reviewer_and_never_a_failure(self) -> None:
        output = self.passes("Publish the site to Netlify.\n\nDeploy the page for Thursday.\n")
        self.assertIn("For the page's reviewer: publish and deploy (2).", output)
        self.assertIn("review: help/pages/second-look.md:8: may misuse publish or deploy: 'Publish the site'", output)
        self.assertIn("review: help/pages/second-look.md:10: may misuse publish or deploy: 'Deploy the page'", output)
        self.assertIn(" 2 publish/deploy notes, 0 failures", output)

    def test_a_page_with_no_doubtful_use_has_no_notes(self) -> None:
        output = self.passes("Publish the pages, then deploy the section.\n")
        self.assertNotIn("For the page's reviewer", output)
        self.assertIn(" 0 publish/deploy notes, ", output)

    def test_publish_inside_a_menu_token_is_not_read(self) -> None:
        self.fixture.replace(
            "help/menu-paths.json", '"new-course": {', '"publish": {"mac": "Section ▸ Deploy…", "windows": null},\n  "new-course": {'
        )
        self.passes("Choose {{menu:publish}} and then the site.\n")

    def test_a_long_quoted_run_is_refused_unless_exempted(self) -> None:
        self.passes("The button says “Keep it”.\n")
        self.refused("The notice says “the section was sent away”.\n", "quotes a run of more than three words")
        self.fixture.replace(
            "help/tone.json",
            '"quotes": []',
            '"quotes": [{"phrase": "“the section was sent away”", "pages": ["second-look"], "why": "fixture"}]',
        )
        self.passes("The notice says “the section was sent away”.\n")

    def test_a_long_sentence_is_a_warning(self) -> None:
        sentence = " ".join(["word"] * 30) + ".\n"
        output = self.passes(sentence)
        self.assertIn("warning: help/pages/second-look.md:8: a sentence of 30 words", output)

    def test_a_contract_sentence_typed_by_hand_is_refused(self) -> None:
        self.refused("Look in the folder. The section was copied into the folder you chose.\n", "retypes a whole sentence the app shows")
        self.refused("Ask me to show or hide a class for a section.\n", "retypes a whole sentence the app shows")

    def test_a_whole_sentence_retyped_with_small_changes_is_still_refused(self) -> None:
        # A line break in the middle, a changed full stop, a straight quote for a curly one.
        self.refused("Words.\n\nThe section was copied into the\nfolder you chose\n", "help/pages/second-look.md:10: retypes a whole sentence")
        self.refused("The teacher's copy stays on this Mac.\n", "help/pages/second-look.md:8: retypes a whole sentence")
        self.refused("First words. THE SECTION WAS COPIED INTO THE FOLDER YOU CHOSE? Last words.\n", "retypes a whole sentence")

    def test_a_fragment_of_a_contract_sentence_is_ordinary_english(self) -> None:
        self.passes("The section was copied into a new place.\n")
        self.passes("Pick the folder you chose last time.\n")

    def test_a_longer_sentence_holding_a_contract_sentence_is_ordinary_prose(self) -> None:
        self.passes("If it worked, the section was copied into the folder you chose, so look there.\n")
        self.passes("Deploying Section 2 to the folder now and then is fine.\n")

    def test_a_contract_sentence_with_a_placeholder_matches_any_words_there(self) -> None:
        self.refused("Deploying Section 2 to the folder now.\n", "retypes a whole sentence")

    def test_the_same_sentence_through_a_say_token_passes(self) -> None:
        self.passes("It says {{say:shared-rules#fixtureNotice.wording.finished}}\n")

    def test_an_outline_title_holding_a_contract_sentence_builds_as_a_written_page(self) -> None:
        # A title NAMES something (often a menu item's words); it is not a sentence retyped.
        self.fixture.replace("help/outline.json", '"title": "Have a second look"', '"title": "Ask me to show or hide a class for a section"')
        self.fixture.replace("help/outline.json", "What else is in the fixture window?", "Can I show or hide a class for a section?")
        self.passes("Words.\n\n## Show or hide a class for a section\n\nMore words.\n")
        # The same words in running prose are still refused.
        self.refused("Words.\n\nAsk me to show or hide a class for a section.\n", "retypes a whole sentence the app shows")

    def test_the_interface_words_are_checked(self) -> None:
        self.fixture.replace("help/interface-words.json", '"Search Help"', '"Search Help seamlessly"')
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("help/interface-words.json: tone: 'seamlessly'", output)

    def test_the_title_and_question_of_a_stub_are_read(self) -> None:
        self.fixture.replace("help/outline.json", "What else is in the fixture window?", "What is seamlessly in the window?")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("help/outline.json (second-look):1: tone: 'seamlessly'", output)


class MachineWordTests(unittest.TestCase):
    """#898: the reader's computer is {{machine}}, never a typed "Mac"."""

    def setUp(self) -> None:
        self.fixture = Fixture()

    def tearDown(self) -> None:
        self.fixture.close()

    REFUSAL = 'says "Mac": write {{machine}}'

    def test_a_bare_mac_in_a_paragraph_is_refused(self) -> None:
        self.fixture.page("second-look", "The files stay on this Mac.\n")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("help/pages/second-look.md", output)
        self.assertIn(self.REFUSAL, output)

    def test_a_bare_mac_in_a_heading_a_description_and_an_alt_line_is_refused(self) -> None:
        self.fixture.page("second-look", "## On this Mac\n\nWords.\n")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn(self.REFUSAL, output)
        self.fixture.page("second-look", "Words.\n")
        self.fixture.replace("help/pages/second-look.md", "description: ", "description: On a Mac. ")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn(self.REFUSAL, output)

    def test_the_token_a_mac_run_and_product_names_pass(self) -> None:
        self.fixture.page(
            "second-look",
            "The files stay on this {{machine}}. macOS asks first, on a MacBook too.\n\n"
            "{{mac}}\nOn a Mac, the lid must be open.\n{{/mac}}\n",
        )
        code, output = self.fixture.run("--check")
        self.assertEqual(code, 0, output)
        self.assertNotIn(self.REFUSAL, output)

    def test_the_token_is_filled_with_mac_in_both_copies_and_in_a_description(self) -> None:
        self.fixture.page("second-look", "The files stay on this {{machine}}.\n")
        self.fixture.replace("help/pages/second-look.md", "description: ", "description: Kept on this {{machine}}. ")
        out = self.fixture.path("out-web")
        code, output = self.fixture.run("--web", str(out))
        self.assertEqual(code, 0, output)
        page = (out / "second-look.html").read_text(encoding="utf-8")
        self.assertIn("The files stay on this Mac.", page)
        self.assertIn("Kept on this Mac.", page)
        self.assertNotIn("{{machine}}", page)

    def test_a_windows_passage_is_filled_with_pc(self) -> None:
        from helpbook.tokens import fill_machine, machine_word

        self.assertEqual(machine_word("windows"), "PC")
        self.assertEqual(machine_word("mac"), "Mac")
        self.assertEqual(fill_machine("on this {{machine}}", "windows"), "on this PC")


class SheetWordTests(unittest.TestCase):
    """Ruling 222.17: what opens over the window is {{sheet}}, a sheet in a
    Mac's Help and a dialog in a PC's, never a typed word."""

    def setUp(self) -> None:
        self.fixture = Fixture()

    def tearDown(self) -> None:
        self.fixture.close()

    SHEET_REFUSAL = 'says "sheet": write {{sheet}}'
    DIALOG_REFUSAL = 'says "dialog": write {{sheet}}'

    def refused(self, body: str, refusal: str) -> None:
        self.fixture.page("second-look", body)
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn("help/pages/second-look.md", output)
        self.assertIn(refusal, output)

    def passes(self, body: str) -> None:
        self.fixture.page("second-look", body)
        code, output = self.fixture.run("--check")
        self.assertEqual(code, 0, output)

    def test_a_bare_sheet_in_a_paragraph_and_a_heading_is_refused(self) -> None:
        self.refused("A sheet opens.\n", self.SHEET_REFUSAL)
        self.refused("## The sheets\n\nWords.\n", self.SHEET_REFUSAL)

    def test_a_bare_sheet_in_a_description_and_an_alt_line_is_refused(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.fixture.replace("help/pages/second-look.md", "description: ", "description: The sheet in full. ")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn(self.SHEET_REFUSAL, output)
        self.refused("{{picture:second-look-1}}\nalt: The sheet, with its two buttons.\n", self.SHEET_REFUSAL)

    def test_a_bare_dialog_outside_a_windows_run_is_refused(self) -> None:
        self.refused("A dialog opens.\n", self.DIALOG_REFUSAL)
        self.refused("{{mac}}\nA dialog opens.\n{{/mac}}\n", self.DIALOG_REFUSAL)

    def test_a_bare_sheet_in_a_windows_run_is_refused(self) -> None:
        self.refused("{{windows}}\nA sheet opens.\n{{/windows}}\n", 'says "sheet" in a {{windows}} run')

    def test_the_token_and_each_run_in_its_own_word_pass(self) -> None:
        self.passes(
            "A {{sheet}} opens, and then two more {{sheets}}.\n\n"
            "{{mac}}\nThe sheet slides down from the title bar.\n{{/mac}}\n\n"
            "{{windows}}\nThe dialog has a Close button.\n{{/windows}}\n"
        )

    def test_an_exempted_phrase_passes_on_its_page_alone(self) -> None:
        tone = json.loads(self.fixture.read("help/tone.json"))
        tone["exemptions"].append({"phrase": "Google Sheet", "pages": ["second-look"], "why": "A product's name."})
        self.fixture.write("help/tone.json", json.dumps(tone, ensure_ascii=False))
        self.passes("Name a Google Sheet.\n")
        self.fixture.page("first-steps", "Name a Google Sheet.\n")
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn(self.SHEET_REFUSAL, output)

    def test_the_token_is_sheet_in_the_web_copy_in_a_description_and_an_alt_line(self) -> None:
        self.fixture.page(
            "second-look",
            "A {{sheet}} opens. Both {{sheets}} close.\n",
        )
        self.fixture.replace("help/pages/second-look.md", "description: ", "description: What the {{sheet}} asks. ")
        self.fixture.replace("help/pages/first-steps.md", "alt: The fixture window with", "alt: The {{sheet}}, with its two buttons, over")
        out = self.fixture.path("out-web")
        code, output = self.fixture.run("--web", str(out))
        self.assertEqual(code, 0, output)
        page = (out / "second-look.html").read_text(encoding="utf-8")
        self.assertIn("A sheet opens. Both sheets close.", page)
        self.assertIn("What the sheet asks.", page)
        self.assertNotIn("{{sheet", page)
        self.assertNotIn("dialog", page)
        first = (out / "first-steps.html").read_text(encoding="utf-8")
        self.assertIn("The sheet, with its two buttons, over", first)
        self.assertNotIn("{{sheet", first)

    def test_each_platform_has_its_word(self) -> None:
        from helpbook.tokens import fill_machine, sheet_word

        self.assertEqual(sheet_word("sheet", "mac"), "sheet")
        self.assertEqual(sheet_word("sheet", "web"), "sheet")
        self.assertEqual(sheet_word("sheet", "windows"), "dialog")
        self.assertEqual(sheet_word("sheets", "mac"), "sheets")
        self.assertEqual(sheet_word("sheets", "windows"), "dialogs")
        self.assertEqual(fill_machine("the {{sheet}} on this {{machine}}", "windows"), "the dialog on this PC")
        self.assertEqual(fill_machine("two {{sheets}}", "mac"), "two sheets")


if __name__ == "__main__":
    unittest.main()
