"""Tokens and their truth checks: menus against the golden, controls against
the Swift source, sentences against the contract, facts, keys and counts."""

from __future__ import annotations

import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import unittest  # noqa: E402

from helpers import REPO, Fixture  # noqa: E402
from helpbook.tokens import FILLS_OWED, parse_menu_golden  # noqa: E402


class RealGoldenTests(unittest.TestCase):
    def test_the_real_golden_parses_into_every_menu_and_item(self) -> None:
        text = (REPO / "mac-app" / "Tests" / "Goldens" / "menu-bar.txt").read_text(encoding="utf-8")
        paths = parse_menu_golden(text)
        menus = 0
        items = 0
        for line in text.split("\n"):
            if line.startswith("== "):
                menus += 1
            elif line.startswith("  ") and line.strip().split("  ")[0] != "----":
                items += 1
        self.assertGreater(menus, 3)
        self.assertGreater(items, 50)
        self.assertEqual(len(paths), menus + items)
        self.assertIn(("Section",), paths)
        self.assertEqual(paths[("Section", "Deploy…")], "⇧⌘D")
        self.assertEqual(paths[("Section", "Preview at Last Viewed")], "⌥⌘Y")
        self.assertIn(("Course", "Revise With", "Claude…"), paths)
        self.assertIn(("File", "Open Recent", "Clear Menu"), paths)
        self.assertIsNone(paths[("Help", "Plantoir Help")])
        for path in paths:
            self.assertNotIn("----", path)
            for part in path:
                self.assertNotIn("[", part)
                self.assertNotIn("(alternate)", part)


class TokenTests(unittest.TestCase):
    def setUp(self) -> None:
        self.fixture = Fixture()

    def tearDown(self) -> None:
        self.fixture.close()

    def check(self):
        return self.fixture.run("--check")

    def refused(self, expected: str) -> None:
        code, output = self.check()
        self.assertNotEqual(code, 0, output)
        self.assertIn(expected, output)

    def test_an_unknown_menu_id_is_refused(self) -> None:
        self.fixture.page("second-look", "Choose {{menu:nope}}.\n")
        self.refused("{{menu:nope}}: no such id")

    def test_a_menu_path_not_in_the_golden_is_refused(self) -> None:
        self.fixture.replace("help/menu-paths.json", "Section ▸ Preview", "Section ▸ Preview Everything")
        self.refused("'Section ▸ Preview Everything' is not a path in")

    def test_a_system_menu_passes_and_a_made_up_one_does_not(self) -> None:
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.fixture.replace("help/menu-paths.json", '"Plantoir ▸ Settings…", "system": true', '"Section ▸ Nope…", "system": true')
        self.refused("is marked system but 'Section ▸ Nope…' is not in help/system-menus.json")

    def test_a_control_label_that_is_not_in_its_file_is_refused(self) -> None:
        self.fixture.replace("help/controls.json", '"Send the Section"', '"Send It"')
        self.refused("label 'Send It' is not a string literal")

    def test_a_wording_constant_that_reads_otherwise_is_refused(self) -> None:
        self.fixture.replace("help/controls.json", '"Keep Both Copies"', '"Keep Both"')
        self.refused("no `static let keepButton` in FixtureWording")

    def test_a_control_from_the_contract_must_match(self) -> None:
        self.fixture.replace("help/controls.json", '"Open in Browser"', '"Open in a Browser"')
        self.refused("reads 'Open in Browser', not 'Open in a Browser'")

    def test_a_say_key_that_does_not_exist_is_refused(self) -> None:
        self.fixture.page("second-look", "It says {{say:shared-rules#fixtureNotice.wording.nothere}}.\n")
        self.refused("{{say:shared-rules#fixtureNotice.wording.nothere}} does not resolve")

    def test_a_say_key_must_name_a_sentence(self) -> None:
        self.fixture.page("second-look", "It says {{say:shared-rules#fixtureNotice.count}}.\n")
        self.refused("names a int, not a sentence")

    def test_a_say_key_into_a_list(self) -> None:
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[1] ~ python}}.\n")
        code, output = self.check()
        self.assertEqual(code, 0, output)
        page_html: str = self.page_html("second-look")
        self.assertIn("python", page_html)
        self.assertNotIn("~ python", page_html)

    def page_html(self, page_id: str) -> str:
        code, output = self.fixture.run("--web", str(self.fixture.out))
        self.assertEqual(code, 0, output)
        for path in self.fixture.out.rglob(page_id + ".html"):
            return path.read_text(encoding="utf-8")
        raise AssertionError("no " + page_id + ".html in the web copy")

    # Pins (#952): a token that names a sentence by its position in a list.

    def test_a_say_key_into_a_list_needs_a_pin(self) -> None:
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[1]}}.\n")
        self.refused(
            "help/pages/second-look.md:8: {{say:shared-rules#userFacingLabelWords.forbidden[1]}} names a sentence "
            "by its position in a list"
        )

    def test_a_pin_that_no_longer_opens_its_sentence_fails_the_check(self) -> None:
        """The failure #952 is about: a case inserted before the one the page
        means moves every later sentence along, and the token still resolves."""
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[1] ~ python}}.\n")
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.fixture.replace("contracts/shared-rules.json", '"forbidden": ["docker",', '"forbidden": ["shell", "docker",')
        self.refused(
            "help/pages/second-look.md:8: {{say:shared-rules#userFacingLabelWords.forbidden[1]}} expects a sentence "
            "opening 'python' but now reads 'docker': the list has changed, and the sentence the pin opens is now at "
            "userFacingLabelWords.forbidden[2], so point the token there"
        )

    def test_a_mistyped_pin_is_not_called_a_changed_list(self) -> None:
        """The review's trial G: a pin can fail with the list unchanged, and
        then "the list has changed" sends the writer looking for a move that
        never happened."""
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[1] ~ pyhton}}.\n")
        code, output = self.check()
        self.assertNotEqual(code, 0, output)
        self.assertIn(
            "expects a sentence opening 'pyhton' but now reads 'python': no sentence at that place in the list "
            "opens with the pin, so either the pin is mistyped or the sentence was reworded",
            output,
        )
        self.assertNotIn("the list has changed", output)

    def test_a_pin_shorter_than_the_floor_is_refused(self) -> None:
        """A one-letter pin catches an insertion but not a case replaced in
        place by one that opens with the same letter (#952 review)."""
        self.fixture.replace(
            "contracts/shared-rules.json", '"forbidden": ["docker",', '"forbidden": ["Choose the folder again", "docker",'
        )
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[0] ~ C}}.\n")
        self.refused(
            "forbidden[0]}} has a pin, 'C', that is too short: a pin is the sentence's first 3 words or more, "
            "or the whole sentence when it is shorter"
        )
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[0] ~ Choose the folder}}.\n")
        code, output = self.check()
        self.assertEqual(code, 0, output)

    def test_a_pin_that_is_the_whole_short_sentence_is_enough(self) -> None:
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[1] ~ python}}.\n")
        code, output = self.check()
        self.assertEqual(code, 0, output)

    def test_a_pin_must_tell_its_sentence_from_the_others_in_the_list(self) -> None:
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[2] ~ script}}.\n")
        self.refused("forbidden[2]}} has a pin, 'script', that also opens userFacingLabelWords.forbidden[3]")

    def test_an_empty_pin_is_refused(self) -> None:
        self.fixture.page("second-look", "It is {{say:shared-rules#userFacingLabelWords.forbidden[1] ~ }}.\n")
        self.refused("forbidden[1]}} has an empty pin")

    def test_a_token_with_no_position_may_carry_a_pin_and_it_is_checked(self) -> None:
        self.fixture.page("second-look", "It says {{say:shared-rules#fixtureNotice.wording.button ~ Open in Browser}}.\n")
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.fixture.page("second-look", "It says {{say:shared-rules#fixtureNotice.wording.button ~ Show in Browser}}.\n")
        self.refused(
            "expects a sentence opening 'Show in Browser' but now reads 'Open in Browser': no sentence at that place"
        )

    def test_every_indexed_token_on_the_real_pages_carries_a_pin(self) -> None:
        import re

        unpinned = []
        for page in sorted((REPO / "help" / "pages").glob("*.md")):
            for number, text in enumerate(page.read_text(encoding="utf-8").split("\n"), 1):
                for found in re.finditer(r"\{\{say:([^{}]*)\}\}", text):
                    if re.search(r"\[\d+\]", found.group(1)) is not None and "~" not in found.group(1):
                        unpinned.append(page.name + ":" + str(number))
        self.assertEqual(unpinned, [])

    def test_an_unknown_fact_count_or_key_is_refused(self) -> None:
        self.fixture.page("second-look", "It is {{fact:nope}}.\n")
        self.refused("{{fact:nope}}: no such id")
        self.fixture.page("second-look", "It is {{count:nope}}.\n")
        self.refused("{{count:nope}}: the counts are")
        self.fixture.page("second-look", "Press {{key:nope}}.\n")
        self.refused("{{key:nope}}: no menu id or keys entry")

    def test_an_old_fact_is_a_warning_and_not_a_failure(self) -> None:
        code, output = self.fixture.run("--check")
        self.assertNotIn("days ago", output)
        from helpers import run_build

        code, output = run_build(
            ["--check", "--repo", str(self.fixture.repo), "--help-dir", str(self.fixture.help_dir), "--today", "2027-03-01"]
        )
        self.assertEqual(code, 0, output)
        self.assertIn("warning: help/facts.json: fixture-fact was read on 2026-11-01, more than 60 days ago", output)

    def test_an_unused_menu_id_is_a_warning_and_exits_zero(self) -> None:
        self.fixture.replace(
            "help/menu-paths.json",
            '"new-course": {',
            '"spare": {"mac": "Help ▸ Plantoir Help", "windows": null},\n  "new-course": {',
        )
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.assertIn("warning: help/menu-paths.json: spare is used by no page", output)

    # Tokens in a {{windows}} run (#1007).

    def test_an_empty_windows_column_is_a_warning_and_stops_the_release(self) -> None:
        self.fixture.page(
            "second-look",
            "{{windows}}\nChoose {{menu:preview}}, press {{control:keep-both}} or {{key:preview}}.\n{{/windows}}\n",
        )
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.assertIn("warning: help/pages/second-look.md:9: {{menu:preview}} has no Windows path yet", output)
        self.assertIn("{{control:keep-both}} has no Windows label yet", output)
        self.assertIn("{{key:preview}} has no Windows shortcut yet", output)
        self.assertNotIn("Section ▸ Preview", self.page_html("second-look"))
        code, output = self.fixture.run("--release-web", str(self.fixture.out))
        self.assertNotEqual(code, 0, output)
        # The warning above the refusal says the same words: read the refusal alone.
        refusal: str = self.release_refusal(output)
        self.assertEqual(refusal.count("help/pages/second-look.md:9: {{menu:preview}} has no Windows path yet"), 1, output)

    def release_refusal(self, output: str) -> str:
        """What --release-web refused, without the warnings printed before it."""
        self.assertIn("the web copy is not ready to go live", output)
        return output.split("the web copy is not ready to go live", 1)[1]

    def test_an_empty_windows_menu_path_is_a_gap(self) -> None:
        self.fixture.replace("help/menu-paths.json", '"Section ▸ Preview", "windows": null', '"Section ▸ Preview", "windows": ""')
        self.fixture.page("second-look", "{{windows}}\nChoose {{menu:preview}}.\n{{/windows}}\n")
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.assertIn("{{menu:preview}} has no Windows path yet", output)

    def test_a_windows_column_that_names_no_label_is_refused(self) -> None:
        source: str = '{"say": "shared-rules#fixtureNotice.wording.button"}, "windows": '
        self.fixture.replace("help/controls.json", source + "null", source + '{"label": ""}')
        self.refused("open-browser windows names no label")

    def test_a_filled_windows_column_is_what_the_run_shows(self) -> None:
        self.fixture.replace(
            "help/menu-paths.json", '"Section ▸ Preview", "windows": null',
            '"Section ▸ Preview", "windows": "Section ▸ Preview Now", "windowsKey": "Ctrl+Y"',
        )
        self.fixture.replace(
            "help/controls.json", '{"say": "shared-rules#fixtureNotice.wording.button"}, "windows": null',
            '{"say": "shared-rules#fixtureNotice.wording.button"}, "windows": {"say": "shared-rules#fixtureNotice.wording.button"}',
        )
        self.fixture.page(
            "second-look",
            "{{windows}}\nChoose {{menu:preview}} ({{key:preview}}), then {{control:open-browser}} on the {{machine}}.\n{{/windows}}\n",
        )
        shown: str = self.page_html("second-look")
        self.assertIn(
            '<b class="menu">Section ▸ Preview Now</b> (<kbd>Ctrl+Y</kbd>), then <b class="control">Open in Browser</b> on the PC.',
            shown,
        )

    def test_an_unknown_id_in_a_windows_run_is_still_refused(self) -> None:
        self.fixture.page("second-look", "{{windows}}\nChoose {{menu:nope}}.\n{{/windows}}\n")
        self.refused("{{menu:nope}}: no such id")

    def test_a_windows_label_that_is_not_the_contracts_is_refused(self) -> None:
        source: str = '{"say": "shared-rules#fixtureNotice.wording.button"}'
        self.fixture.replace(
            "help/controls.json", source + ', "windows": null',
            source + ', "windows": {"label": "Open it", "say": "shared-rules#fixtureNotice.wording.button"}',
        )
        self.refused("open-browser windows say 'shared-rules#fixtureNotice.wording.button' reads 'Open in Browser', not 'Open it'")

    # Sentences with a placeholder (#1007).

    SENDING = "shared-rules#fixtureNotice.wording.sending"

    def say_sending(self, rest: str) -> None:
        self.fixture.page("second-look", "It says {{say:" + self.SENDING + rest + "}}.\n")

    def test_an_unfilled_placeholder_is_refused(self) -> None:
        self.say_sending("")
        self.refused(
            "help/pages/second-look.md:8: {{say:" + self.SENDING + "}} would show a teacher {section}: write what stands "
            "there, as in {{say:" + self.SENDING + " ; section = <words>}}, or describe the sentence instead"
        )

    def test_a_fill_stands_in_the_placeholders_place(self) -> None:
        self.say_sending(" ; section = Section 2")
        shown: str = self.page_html("second-look")
        self.assertIn('<span class="say">Deploying Section 2 to the folder now.</span>', shown)

    def test_a_pin_is_the_opening_words_as_shown_and_comes_before_the_fills(self) -> None:
        self.say_sending(" ~ Deploying Section 2 to ; section = Section 2")
        code, output = self.check()
        self.assertEqual(code, 0, output)
        self.say_sending(" ~ Sending Section 2 to ; section = Section 2")
        self.refused("expects a sentence opening 'Sending Section 2 to' but now reads 'Deploying Section 2 to the folder now.'")

    def test_several_fills_and_an_ordinary_semicolon(self) -> None:
        self.fixture.replace(
            "contracts/shared-rules.json", "Deploying {section} to the folder now.", "{course}, {section}: ready on this {machine}."
        )
        self.say_sending(" ; course = Science; and Art ; section = Section 2")
        self.assertIn(">Science; and Art, Section 2: ready on this Mac.<", self.page_html("second-look"))

    def test_a_placeholder_named_with_an_underscore_is_filled(self) -> None:
        self.fixture.replace(
            "contracts/shared-rules.json", "Deploying {section} to the folder now.", "{CODE} was not saved, so {NOT_DONE}."
        )
        self.say_sending(" ; CODE = Science ; NOT_DONE = the page was not changed")
        self.assertIn(">Science was not saved, so the page was not changed.<", self.page_html("second-look"))

    def test_the_machine_is_filled_by_the_platform_and_never_by_the_page(self) -> None:
        self.fixture.replace("contracts/shared-rules.json", "Deploying {section} to the folder now.", "It stays on this {machine}.")
        token: str = "{{say:" + self.SENDING + "}}"
        self.fixture.page("second-look", token + "\n\n{{windows}}\n" + token + "\n{{/windows}}\n")
        shown: str = self.page_html("second-look")
        self.assertIn(">It stays on this Mac.<", shown)
        self.assertIn(">It stays on this PC.<", shown)
        self.say_sending(" ; machine = computer")
        self.refused("fills {machine}, which Help fills itself: take that fill away")

    def test_a_wrong_fill_is_refused(self) -> None:
        self.say_sending(" ; section = Section 2 ; moment = Monday")
        self.refused("fills {moment}, which its sentence does not hold: 'Deploying {section} to the folder now.'")
        self.say_sending(" ; section = Section 2 ; section = Section 3")
        self.refused("fills {section} twice")
        self.say_sending(" ; section =")
        self.refused("fills {section} with nothing: write the words a teacher would see there")
        self.say_sending(" ; section = Section 2 ~ Deploying Section 2 to")
        self.refused("fills {section} with words that hold a ~: a pin comes before the fills, never after one")

    def test_a_pins_neighbours_are_filled_too(self) -> None:
        self.fixture.replace(
            "contracts/shared-rules.json", '"forbidden": ["docker",',
            '"forbidden": ["Deploying {section} to the folder.", "Deploying {section} to the web.",',
        )
        token: str = "{{say:shared-rules#userFacingLabelWords.forbidden[0] ~ Deploying Section 2 to ; section = Section 2}}"
        self.fixture.page("second-look", "It says " + token + ".\n")
        self.refused("that also opens userFacingLabelWords.forbidden[1]")

    def test_no_sentence_is_owed_its_fill_any_more(self) -> None:
        # FILLS_OWED held schedule-deploy's one unfilled sentence until that page was rewritten
        # without it (batch 7, 2026-12-24). Nothing is owed now, so the same sentence is refused.
        self.assertEqual(FILLS_OWED, [])
        reference: str = "assist-wording#wording.scheduleReplaces"
        self.fixture.replace("help/outline.json", '"id": "second-look", "anchor": "second-look"', '"id": "schedule-deploy", "anchor": "schedule-deploy"')
        self.fixture.replace("contracts/assist-wording.json", '"greeting"', '"scheduleReplaces": "It is set for {moment}.",\n  "greeting"')
        self.fixture.page("schedule-deploy", "It says {{say:" + reference + "}}.\n")
        self.refused("help/pages/schedule-deploy.md:8: {{say:" + reference + "}} would show a teacher {moment}")

    def test_every_sentence_owed_its_fill_is_still_owed_it(self) -> None:
        """An entry left behind would let its fill be taken out again with only
        a warning: the commit that fills the sentence deletes the entry."""
        for file, reference in FILLS_OWED:
            self.assertIn(
                "{{say:" + reference + "}}", (REPO / file).read_text(encoding="utf-8"),
                file + " no longer shows this sentence unfilled: delete its entry from FILLS_OWED in help/helpbook/tokens.py",
            )

    def test_a_fill_meets_the_pages_word_rules(self) -> None:
        self.say_sending(" ; section = the docker section")
        self.refused("names the machinery ('docker')")
        self.say_sending(" ; section = the Mac section")
        self.refused('fills {section} with words that say "Mac"')


if __name__ == "__main__":
    unittest.main()
