"""The "Deploy to a folder" page tells a teacher who uploaded a website with
an earlier Plantoir to delete its old files from the web space once (#849).

A page used to be `X.html` and is now the folder `X/`, so an upload leaves the
old file there, still readable at its old address. The words are the owner's
own choice (ruling 357.2, 2027-01-01): change them only with a new ruling.
"""

from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.dont_write_bytecode = True

HELP_FOLDER = Path(__file__).resolve().parent.parent

RULED = (
    "If you uploaded the website with a version of Plantoir before 2.0.0, do this once: "
    "deploy the section again, delete the website's old files from the web space, then upload the folder. "
    "Until you do, a page you hide later can still be read at its old address."
)


class FolderDeployOldFilesTests(unittest.TestCase):
    def test_the_sentence_follows_the_one_about_hidden_pages(self) -> None:
        text = (HELP_FOLDER / "pages" / "folder-deploy.md").read_text(encoding="utf-8")
        part = text.split("\n## What is in the folder\n", 1)[1].split("\n## ", 1)[0]
        paragraphs = part.strip().split("\n\n")
        self.assertIn(RULED, paragraphs)
        before = paragraphs[paragraphs.index(RULED) - 1]
        self.assertTrue(before.startswith("Uploading does not remove a page you have hidden."), before)


if __name__ == "__main__":
    unittest.main()
