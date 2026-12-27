"""Pages for one platform (#1007): an outline page's `platforms` list, and the
links and runs it makes wrong."""

from __future__ import annotations

import json
import shutil
import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import unittest  # noqa: E402

from helpers import Fixture  # noqa: E402


class PlatformTests(unittest.TestCase):
    def setUp(self) -> None:
        self.fixture = Fixture()

    def tearDown(self) -> None:
        self.fixture.close()

    def platforms(self, page_id: str, value: object) -> None:
        """Writes `platforms` on one page of the fixture's outline."""
        outline = json.loads(self.fixture.read("help/outline.json"))
        for section in outline["sections"]:
            for entry in section["pages"]:
                if entry["id"] == page_id:
                    entry["platforms"] = value
        self.fixture.write("help/outline.json", json.dumps(outline, ensure_ascii=False))

    def passes(self, *arguments: str) -> str:
        code, output = self.fixture.run(*(arguments or ("--check",)))
        self.assertEqual(code, 0, output)
        return output

    def refused(self, expected: str) -> None:
        code, output = self.fixture.run("--check")
        self.assertNotEqual(code, 0, output)
        self.assertIn(expected, output)

    def web(self) -> Path:
        self.passes("--web", str(self.fixture.out))
        return self.fixture.out

    def test_a_value_that_is_not_a_form_is_refused(self) -> None:
        self.platforms("second-look", ["mac", "linux"])
        self.refused("second-look: `platforms` holds 'linux', which is not one of mac, web, windows")
        self.platforms("second-look", [])
        self.refused("second-look: `platforms` is a list of one or more of mac, web, windows")
        self.platforms("second-look", "mac")
        self.refused("second-look: `platforms` is a list of one or more of mac, web, windows")
        self.platforms("second-look", ["mac", "mac"])
        self.refused("second-look: `platforms` names mac twice")

    def test_front_matter_may_not_restate_it(self) -> None:
        self.fixture.page("second-look", "Words.\n", "platforms: mac\n")
        self.refused("`platforms` comes from help/outline.json only")

    def test_all_three_forms_is_the_same_as_none(self) -> None:
        before: str = (self.web() / "second-look.html").read_text(encoding="utf-8")
        self.platforms("second-look", ["mac", "web", "windows"])
        self.assertEqual((self.web() / "second-look.html").read_text(encoding="utf-8"), before)

    def test_a_page_left_out_of_the_web_is_not_there_in_any_way(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["mac", "windows"])
        web: Path = self.web()
        self.assertFalse((web / "second-look.html").exists())
        self.assertNotIn("second-look", (web / "index.html").read_text(encoding="utf-8"))
        self.assertNotIn("second-look", (web / "assets" / "search-index.js").read_text(encoding="utf-8"))

    @unittest.skipIf(shutil.which("hiutil") is None, "hiutil comes with macOS")
    def test_a_windows_page_is_not_in_the_mac_book(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["windows"])
        book: Path = Path(self.fixture.temporary) / "Plantoir.help"
        self.passes("--mac", str(book))
        resources: Path = book / "Contents" / "Resources"
        self.assertFalse((resources / "en.lproj" / "second-look.html").exists())
        self.assertNotIn("second-look", (resources / "en.lproj" / "index.html").read_text(encoding="utf-8"))
        self.assertNotIn("second-look", (resources / "anchors.json").read_text(encoding="utf-8"))

    @unittest.skipIf(shutil.which("hiutil") is None, "hiutil comes with macOS")
    def test_a_page_the_web_leaves_out_is_still_in_the_mac_book(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["mac"])
        book: Path = Path(self.fixture.temporary) / "Plantoir.help"
        self.passes("--mac", str(book))
        self.assertTrue((book / "Contents" / "Resources" / "en.lproj" / "second-look.html").exists())

    def test_a_windows_pages_description_says_pc(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.fixture.replace("help/pages/second-look.md", "description: A fixture page.", "description: Look at the {{machine}} again.")
        self.platforms("second-look", ["web", "windows"])
        self.assertIn("Look at the PC again.", (self.web() / "second-look.html").read_text(encoding="utf-8"))

    def test_a_description_for_windows_is_only_in_the_windows_form(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.fixture.replace(
            "help/pages/second-look.md", "description: A fixture page.",
            "description: For the {{machine}}.\ndescriptionOnWindows: Signed in on the {{machine}}.",
        )
        self.assertIn('content="For the Mac."', (self.web() / "second-look.html").read_text(encoding="utf-8"))
        windows: Path = Path(self.fixture.temporary) / "windows"
        self.passes("--windows", str(windows))
        page: str = (windows / "second-look.html").read_text(encoding="utf-8")
        self.assertIn('content="Signed in on the PC."', page)
        self.assertNotIn("For the PC.", page)

    def test_an_empty_or_ill_worded_description_for_windows_is_refused(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.fixture.replace("help/pages/second-look.md", "description: A fixture page.", "description: A fixture page.\ndescriptionOnWindows:")
        self.refused("`descriptionOnWindows:` is one sentence")
        self.fixture.replace("help/pages/second-look.md", "descriptionOnWindows:", "descriptionOnWindows: On a Mac.")
        self.refused('says "Mac"')

    def test_the_introductions_links_are_checked(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["windows"])
        self.fixture.write("help/pages/index.md", "See [this](page:second-look).\n")
        self.refused("help/pages/index.md:1: links to page:second-look, which the outline leaves out of the mac form")

    def test_a_windows_page_on_the_web_speaks_of_windows(self) -> None:
        self.fixture.replace("help/menu-paths.json", '"Section ▸ Preview", "windows": null', '"Section ▸ Preview", "windows": "Section ▸ Look"')
        self.fixture.page("second-look", "Choose {{menu:preview}} on the {{machine}}.\n")
        self.platforms("second-look", ["web", "windows"])
        shown: str = (self.web() / "second-look.html").read_text(encoding="utf-8")
        self.assertIn('Choose <b class="menu">Section ▸ Look</b> on the PC.', shown)

    def test_an_empty_windows_column_fails_only_where_a_reader_sees_it(self) -> None:
        self.fixture.page("second-look", "Choose {{menu:preview}}.\n")
        self.platforms("second-look", ["windows"])
        self.assertIn("warning: help/pages/second-look.md:8: {{menu:preview}} has no Windows path yet", self.passes())
        self.platforms("second-look", ["web", "windows"])
        self.refused("{{menu:preview}} has no Windows path yet, and the web copy shows this page")

    def test_a_windows_page_is_checked_though_no_form_shows_it(self) -> None:
        self.fixture.page("second-look", "Choose {{menu:nope}}.\n")
        self.platforms("second-look", ["windows"])
        self.refused("{{menu:nope}}: no such id")

    def test_a_link_to_a_page_the_form_leaves_out_is_refused(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["windows"])
        for body in ("See [this](page:second-look).\n", "- **See [this](page:second-look)**\n", "| A |\n|---|\n| [this](page:second-look) |\n"):
            self.fixture.page("send-section", body)
            self.refused("links to page:second-look, which the outline leaves out of the mac form")
            self.refused("links to page:second-look, which the outline leaves out of the web form")

    def test_the_windows_form_is_checked_before_it_is_built(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["mac", "web"])
        self.fixture.page("send-section", "See [this](page:second-look).\n")
        self.refused("links to page:second-look, which the outline leaves out of the windows form")

    def test_a_link_in_a_run_for_a_platform_that_has_the_page_passes(self) -> None:
        self.fixture.page("second-look", "Words.\n")
        self.platforms("second-look", ["windows"])
        self.fixture.page("send-section", "Words.\n\n{{windows}}\nSee [this](page:second-look).\n{{/windows}}\n")
        self.passes()
        self.assertNotIn('href="second-look.html"', (self.web() / "send-section.html").read_text(encoding="utf-8"))
        self.platforms("second-look", ["mac", "web"])
        self.fixture.page("send-section", "Words.\n\n{{mac}}\nSee [this](page:second-look).\n{{/mac}}\n")
        self.passes()

    def test_a_run_no_reader_of_the_page_could_need_is_refused(self) -> None:
        self.platforms("second-look", ["windows"])
        self.fixture.page("second-look", "{{mac}}\nWords.\n{{/mac}}\n")
        self.refused("a {{mac}} run on a page whose outline `platforms` leave mac out")
        self.fixture.page("second-look", "{{windows}}\nWords.\n{{/windows}}\n")
        self.refused("a {{windows}} run on a page that is for Windows only")
        self.platforms("second-look", ["mac"])
        self.refused("a {{windows}} run on a page whose outline `platforms` leave windows out")


if __name__ == "__main__":
    unittest.main()
