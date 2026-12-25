"""The website's Mac and Windows switch (#840): the web copy holds the PC pages in
`windows/`, in Windows' words, and each page links to the same page of the other
set."""

from __future__ import annotations

import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import unittest  # noqa: E402

from helpers import Fixture, fill_every_windows_word  # noqa: E402


class WebSwitchTests(unittest.TestCase):

    def setUp(self) -> None:
        self.fixture = Fixture()
        self.web: Path = self.fixture.out

    def tearDown(self) -> None:
        self.fixture.close()

    def build(self) -> str:
        code, output = self.fixture.run("--web", str(self.web))
        self.assertEqual(code, 0, output)
        return output

    def read(self, relative: str) -> str:
        return (self.web / relative).read_text(encoding="utf-8")

    def test_the_macs_pages_stay_where_they_were_and_the_pcs_are_in_windows(self) -> None:
        self.build()
        for name in ("index.html", "first-steps.html", "send-section.html"):
            self.assertTrue((self.web / name).exists(), name)
            self.assertTrue((self.web / "windows" / name).exists(), "windows/" + name)
        for name in ("tokens.css", "help.css", "switch.css", "search.js", "search-index.js"):
            self.assertTrue((self.web / "windows" / "assets" / name).exists(), name)
        self.assertTrue((self.web / "assets" / "switch.css").exists())

    def test_each_page_links_to_the_same_page_of_the_other_set(self) -> None:
        self.build()
        self.assertIn(
            '<nav class="platform-switch" aria-label="Mac or Windows"><span aria-current="true">Mac</span> '
            '<a href="windows/first-steps.html">Windows</a></nav>',
            self.read("first-steps.html"),
        )
        self.assertIn(
            '<nav class="platform-switch" aria-label="Mac or Windows"><a href="../first-steps.html">Mac</a> '
            '<span aria-current="true">Windows</span></nav>',
            self.read("windows/first-steps.html"),
        )
        self.assertIn('<a href="windows/index.html">Windows</a>', self.read("index.html"))
        self.assertIn('<a href="../index.html">Mac</a>', self.read("windows/index.html"))

    def test_the_switch_is_a_link_and_needs_no_script(self) -> None:
        self.build()
        page: str = self.read("first-steps.html")
        self.assertNotIn("<script", page)
        self.assertNotIn("<script", self.read("windows/first-steps.html"))

    def test_a_pc_page_says_pc_and_shows_the_windows_run_alone(self) -> None:
        fill_every_windows_word(self.fixture)
        self.build()
        pc_page: str = self.read("windows/first-steps.html")
        self.assertIn("Words for the PC only.", pc_page)
        self.assertNotIn("data-platform", pc_page)
        self.assertIn("File ▸ new-course", pc_page)
        self.assertIn("the PC", self.read("windows/second-look.html"))
        self.assertIn("the Mac", self.read("second-look.html"))
        # The Mac's page is as it was: its own words, the Windows run hidden.
        self.assertIn('<div data-platform="windows">', self.read("first-steps.html"))

    def test_a_pc_page_has_the_search_form_and_its_own_index(self) -> None:
        self.build()
        self.assertIn('<form class="search" role="search" action="index.html" method="get">', self.read("windows/first-steps.html"))
        self.assertIn('<script src="assets/search-index.js"></script>', self.read("windows/index.html"))

    def test_the_assistant_section_is_left_out_of_the_pc_pages_while_the_switch_is_off(self) -> None:
        self.build()
        self.assertFalse((self.web / "windows" / "helper-page.html").exists())
        self.assertNotIn("helper-page", self.read("windows/index.html"))
        self.assertNotIn("helper-page", self.read("windows/assets/search-index.js"))
        self.assertNotIn("assistant", self.read("windows/send-section.html"))

    def test_the_switch_on_puts_the_assistant_section_in_both_sets(self) -> None:
        self.fixture.replace("help/facts.json", '"assistantOnTheWeb": false', '"assistantOnTheWeb": true')
        self.build()
        self.assertTrue((self.web / "helper-page.html").exists())
        self.assertTrue((self.web / "windows" / "helper-page.html").exists())

    def test_a_page_windows_does_not_have_sends_the_switch_to_the_contents(self) -> None:
        outline: str = self.fixture.read("help/outline.json")
        self.fixture.write(
            "help/outline.json",
            outline.replace('{"id": "python-page",', '{"id": "python-page", "platforms": ["mac", "web"],', 1),
        )
        self.build()
        self.assertFalse((self.web / "windows" / "python-page.html").exists())
        self.assertIn('<a href="windows/index.html">Windows</a>', self.read("python-page.html"))

    @unittest.skipIf(shutil.which("hiutil") is None, "hiutil comes with macOS")
    def test_the_mac_book_shows_no_switch(self) -> None:
        mac: Path = Path(self.fixture.temporary) / "Plantoir.help"
        code, output = self.fixture.run("--mac", str(mac))
        self.assertEqual(code, 0, output)
        for page in mac.rglob("*.html"):
            self.assertNotIn("platform-switch", page.read_text(encoding="utf-8"), str(page))
        # The apps' Help carries no stylesheet for a switch it does not show.
        self.assertEqual(list(mac.rglob("switch.css")), [])

    def test_the_windows_book_shows_no_switch(self) -> None:
        windows: Path = Path(self.fixture.temporary) / "windows"
        code, output = self.fixture.run("--windows", str(windows))
        self.assertEqual(code, 0, output)
        for page in windows.rglob("*.html"):
            self.assertNotIn("platform-switch", page.read_text(encoding="utf-8"), str(page))
        self.assertEqual(list(windows.rglob("switch.css")), [])
        self.assertNotIn("platform-switch", (windows / "assets" / "help.css").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
