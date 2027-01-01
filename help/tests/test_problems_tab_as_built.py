"""Help describes the Problems tab as #1235 leaves it (rulings 306 and 313.4):
the list names each problem in a few words, the chosen one is explained below
it, "Last found" is in the explanation and is no column, and Edit ▸ Copy
copies the explanation.
"""

from __future__ import annotations

import html
import re
import sys
import unittest
from pathlib import Path
from typing import Dict

sys.dont_write_bytecode = True
HELP_FOLDER = Path(__file__).resolve().parent.parent
REPO = HELP_FOLDER.parent
sys.path.insert(0, str(HELP_FOLDER))

from helpbook.problems import Problems  # noqa: E402
from helpbook.render import HelpSource, PageRenderer, pages_in_form  # noqa: E402

# What the pages said while the whole explanation stood in the row.
NO_LONGER_TRUE = [
    r"hold the pointer over (it to read all of it|the row's problem column)",
    r"\brow (gives the closest|tells you|names the page, the)\b",
    # A table's headings, "The row says" and "What is wrong", are not this.
    r"(?-i:\brow says (what is wrong|to)\b)",
    r"\bfixed in the source\b",
    r"\bbuttons under the table\b",
    r"\bcolumns?\b[^.]{0,40}\blast found\b",
]


def pages_shown(form: str) -> Dict[str, str]:
    """Every page of one computer's Help as its reader sees it, with no tags."""
    source = HelpSource(REPO, HELP_FOLDER, Problems())
    renderer = PageRenderer(source, form, pages_in_form(source, form))
    renderer.render_all()
    shown: Dict[str, str] = {}
    for page_id, page_html in renderer.pages_html.items():
        words: str = re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", page_html)))
        shown[page_id] = re.sub(r"\( ", "(", re.sub(r" ([.,:;)])", r"\1", words))
    return shown


class ProblemsTabAsBuiltTests(unittest.TestCase):
    mac: Dict[str, str] = {}
    pc: Dict[str, str] = {}

    @classmethod
    def setUpClass(cls) -> None:
        cls.mac = pages_shown("mac")
        cls.pc = pages_shown("windows")

    def test_both_computers_say_a_row_is_explained_below_the_table(self) -> None:
        for shown in (self.mac, self.pc):
            self.assertIn("Click a row, and its problem is explained below the table.", shown["problems"])

    def test_last_found_is_the_explanations_last_line_and_no_column(self) -> None:
        for shown in (self.mac, self.pc):
            self.assertIn("The last line says when Plantoir last found the problem.", shown["problems"])
            self.assertIn("Click Kind, Page or First found at the top of the table to sort by it.", shown["problems"])
            self.assertNotIn("Last found", shown["problems"])
        controls: str = (HELP_FOLDER / "controls.json").read_text(encoding="utf-8")
        self.assertNotIn("columnLastFound", controls)

    def test_copy_is_named_with_each_computers_own_key(self) -> None:
        said: str = "To copy what went wrong, where it is, the likely cause and what to do, choose Edit ▸ Copy ("
        self.assertIn(said + "⌘C).", self.mac["problems"])
        self.assertIn(said + "Ctrl+C).", self.pc["problems"])

    def test_no_page_says_the_row_holds_the_explanation(self) -> None:
        read: int = 0
        for shown in (self.mac, self.pc):
            for page_id, words in shown.items():
                for pattern in NO_LONGER_TRUE:
                    found = re.search(pattern, words, re.IGNORECASE)
                    self.assertIsNone(found, page_id + ": " + (found.group(0) if found is not None else ""))
                read += 1
        self.assertGreater(read, 160)


if __name__ == "__main__":
    unittest.main()
