"""No word of how pictures are kept reaches a teacher (#785, 785b-9): the
Backups page names nothing of the mechanism behind Plantoir's own copies.

THE MODEL, line 4 (Russell, 2026-12-06): "No word of the mechanism reaches a
teacher." ANSWERS (2026-12-06): "The space saving feature should be entirely
transparent to the user."

"Shared" is refused about pictures or backups. "A shared page" (a page every
section shares, restored with one section) is a different thing a teacher
sees, so "shared page" and "shared pages" pass.
"""

from __future__ import annotations

import re
import sys
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

HELP_FOLDER = Path(__file__).resolve().parent.parent

WHOLE_WORDS = ("store", "stored", "shared", "checksum", "sweep")
PHRASES = ("_shared-media", "small backup", "whole zip", "kept once")


def page_body(text: str) -> str:
    """The page without its front matter."""
    if text.startswith("---\n"):
        end = text.find("\n---\n", 4)
        if end != -1:
            return text[end + len("\n---\n"):]
    return text


def words_found(body: str) -> list[str]:
    """Every mechanism word or phrase the body holds, case ignored."""
    lowered = body.lower()
    found: list[str] = []
    for phrase in PHRASES:
        if phrase in lowered:
            found.append(phrase)
    for word in WHOLE_WORDS:
        pattern = r"\b" + word + r"\b"
        if word == "shared":
            pattern = r"\bshared\b(?! pages?\b)"
        if re.search(pattern, lowered) is not None:
            found.append(word)
    return found


class BackupsPageNamesNoMechanismTests(unittest.TestCase):
    def test_the_page_names_no_mechanism(self) -> None:
        text = (HELP_FOLDER / "pages" / "backups.md").read_text(encoding="utf-8")
        found = words_found(page_body(text))
        self.assertEqual(found, [], f"the Backups page names the mechanism: {found}")

    def test_a_mechanism_word_is_caught(self) -> None:
        self.assertEqual(words_found("Pictures are kept once in a shared store."), ["kept once", "store", "shared"])
        self.assertEqual(words_found("A shared page made since the backup is hidden."), [])
        self.assertEqual(words_found("Restoring a backup puts the course back."), [])


if __name__ == "__main__":
    unittest.main()
