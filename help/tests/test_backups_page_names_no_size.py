"""No backup shows a size (#785, 785b-7): the Backups page says nothing about
what a backup takes, and the table's Size column has no Help control.

Russell, 2026-12-07: "Don't show backup sizes at all."
"""

from __future__ import annotations

import json
import re
import sys
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

HELP_FOLDER = Path(__file__).resolve().parent.parent


def page_body(text: str) -> str:
    """The page without its front matter."""
    if text.startswith("---\n"):
        end = text.find("\n---\n", 4)
        if end != -1:
            return text[end + len("\n---\n"):]
    return text


class BackupsPageNamesNoSizeTests(unittest.TestCase):
    def test_the_page_names_no_size(self) -> None:
        text = (HELP_FOLDER / "pages" / "backups.md").read_text(encoding="utf-8")
        body = page_body(text)
        lowered = body.lower()
        self.assertIsNone(re.search(r"\bsize\b", lowered), "the Backups page still says 'size'")
        self.assertNotIn("how much room", lowered)
        self.assertNotIn("room it takes", lowered)

    def test_the_page_lists_no_space_keywords(self) -> None:
        text = (HELP_FOLDER / "pages" / "backups.md").read_text(encoding="utf-8")
        front_matter = text[: len(text) - len(page_body(text))]
        for keyword in ("- disk space", "- storage"):
            self.assertNotIn(keyword, front_matter, f"the Backups page still lists the keyword {keyword[2:]!r}")

    def test_the_reference_doors_pages_name_no_size(self) -> None:
        # Russell, 2026-12-07, of Import for Reference and Replace a
        # Reference Course: "Remove it too."
        for name in ("import-for-reference.md", "replace-reference-course.md"):
            text = (HELP_FOLDER / "pages" / name).read_text(encoding="utf-8")
            lowered = page_body(text).lower()
            self.assertIsNone(re.search(r"\bsize\b", lowered), f"{name} still says 'size'")

    def test_the_size_column_has_no_control(self) -> None:
        controls = json.loads((HELP_FOLDER / "controls.json").read_text(encoding="utf-8"))
        entries = controls.get("entries", {})
        self.assertFalse("allBackupsColumnSize" in entries, "help/controls.json still has allBackupsColumnSize")


if __name__ == "__main__":
    unittest.main()
