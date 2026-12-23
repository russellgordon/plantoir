#!/usr/bin/env python3
"""
A page with ordinary HTML in it builds, and keeps every word (#1119).

Quartz turns the HTML a teacher types in a page into the site's own with
hast-util-raw, which drives parse5 from the inside. The two only work as a
pair: with parse5 8.1.1 and Quartz's own hast-util-raw 9.0.1, a `<div>`
followed at once by words and then a list stopped the WHOLE build ("Cannot
read properties of null (reading 'chars')"), and a comment followed by words
lost the last of them, while every check of the version numbers was green. So
this builds pages, with build_site.py and the Quartz that is really installed,
and reads the words back.

It needs that Quartz. verify.sh runs it in the image, and Windows'
PythonToolchainTests runs it against windows-app\\Vendor\\runtime. A Mac's own
checkout has no Quartz, and a Windows clone may have no runtime: there it is
skipped, saying so. Anywhere else a missing Quartz is a failure.

    python3 scripts/test_raw_html_pages.py
"""
from __future__ import annotations

import json
import os
import re
import subprocess
import sys
import tempfile
import unittest
from html.parser import HTMLParser
from pathlib import Path

HERE = Path(__file__).resolve().parent

# Each page: what the teacher typed, then what the page must show, as its tags
# and words in order. White space between them is not compared: a browser
# shows none of it, and it is what the two versions of hast-util-raw differ in.
PAGES = {
    "Div With A List": (
        '<div class="note">\nRead chapter 3.\n\n- one\n- two\n\n</div>\n\nAfter the note.\n',
        "<div> Read chapter 3. <ul> <li> one </li> <li> two </li> </ul> </div> <p> After the note. </p>",
    ),
    "Comment Before Words": (
        "<!-- remind them twice --> Bring your book today\n\nSee you there.\n",
        "Bring your book today <p> See you there. </p>",
    ),
    "Table With HTML": (
        "Before the table.\n\n"
        "| Term | Meaning |\n| --- | --- |\n"
        "| first<br>second | <b>bold</b> words |\n"
        '| <span style="color: red">red</span> | R&D |\n\n'
        "After the table.\n",
        "<p> Before the table. </p> <div> <table> <thead> <tr> <th> Term </th> <th> Meaning </th> </tr> </thead> "
        "<tbody> <tr> <td> first <br> second </td> <td> <b> bold </b> words </td> </tr> "
        "<tr> <td> <span> red </span> </td> <td> R&D </td> </tr> </tbody> </table> </div> "
        "<p> After the table. </p>",
    ),
    "Details Block": (
        "<details><summary>Answer</summary>\nThe answer is 42.\n\nIt is **always** 42.\n\n</details>\n\nNext question.\n",
        "<details> <summary> Answer </summary> The answer is 42. <p> It is <strong> always </strong> 42. </p> "
        "</details> <p> Next question. </p>",
    ),
    "Words After A Rule": (
        "<hr>\nWords right after the rule\n\n<p>one</p>\ntwo\n\nthree\n",
        "<hr> Words right after the rule <p> one </p> two <p> three </p>",
    ),
    "Accents In A Centred Block": (
        "<center>\nÉcole d'été 🎉\n\nà bientôt\n\n</center>\n",
        "<center> École d'été 🎉 <p> à bientôt </p> </center>",
    ),
}

WITHOUT_AN_END = {"br", "hr", "img", "input", "source", "wbr"}


class ArticleOutline(HTMLParser):
    """The page's own part (inside <article>) as tags and words in order."""

    def __init__(self) -> None:
        super().__init__(convert_charrefs=True)
        self.inside = False
        self.parts: list[str] = []

    def handle_starttag(self, tag: str, attributes) -> None:
        if tag == "article":
            self.inside = True
        elif self.inside:
            self.parts.append(f"<{tag}>")

    def handle_endtag(self, tag: str) -> None:
        if tag == "article":
            self.inside = False
        elif self.inside and tag not in WITHOUT_AN_END:
            self.parts.append(f"</{tag}>")

    def handle_data(self, words: str) -> None:
        if self.inside:
            self.parts.append(words)


def outline(page: str) -> str:
    reader = ArticleOutline()
    reader.feed(page)
    reader.close()
    return re.sub(r"\s+", " ", " ".join(reader.parts)).strip()


def windows_runtime() -> Path:
    named = os.environ.get("PLANTOIR_RUNTIME", "").strip()
    return Path(named) if named else HERE.parent / "windows-app" / "Vendor" / "runtime"


def toolchain_environment(root: Path) -> dict:
    """What the launchers hand build_site.py, with the course and everything
    built inside `root`."""
    environment = dict(os.environ)
    environment["PLANTOIR_COURSES_DIR"] = str(root / "courses")
    environment["PLANTOIR_BUILD_ROOT"] = str(root / "builds")
    environment["PLANTOIR_WORK_DIR"] = str(root / "work")
    environment["PLANTOIR_TRAIL_DIR"] = str(root / "trail")
    environment["PYTHONDONTWRITEBYTECODE"] = "1"
    environment["PYTHONUTF8"] = "1"
    environment["PYTHONIOENCODING"] = "utf-8"
    if os.name == "nt":
        # preview.ps1's own names, for the runtime this clone builds from.
        runtime = windows_runtime()
        environment["PLANTOIR_SCRIPTS_DIR"] = str(HERE)
        environment["PLANTOIR_SUPPORT_DIR"] = str(HERE.parent / "support")
        environment["PLANTOIR_CONTRACTS_DIR"] = str(HERE.parent / "contracts")
        environment["PLANTOIR_QUARTZ_DIR"] = str(runtime / "quartz")
        environment["PLANTOIR_EMOJI_FONT"] = str(runtime / "fonts" / "NotoColorEmoji.ttf")
        environment["PATH"] = str(runtime / "node") + os.pathsep + environment.get("PATH", "")
    return environment


def quartz_folder() -> Path:
    if os.name == "nt":
        return windows_runtime() / "quartz"
    return Path(os.environ.get("PLANTOIR_QUARTZ_DIR", "").strip() or "/opt/quartz")


class RawHtmlPagesTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls) -> None:
        if not (quartz_folder() / "node_modules" / "hast-util-raw").is_dir():
            if sys.platform in ("darwin", "win32"):
                raise unittest.SkipTest(f"no Quartz at {quartz_folder()}: verify.sh runs this in the image, "
                                        "and Windows runs it once fetch-runtime.ps1 has been run")
            raise AssertionError(f"no Quartz at {quartz_folder()}")
        cls.temporary = tempfile.TemporaryDirectory(prefix="plantoir-raw-html-", ignore_cleanup_errors=True)
        cls.addClassCleanup(cls.temporary.cleanup)
        root = Path(cls.temporary.name).resolve()
        course = root / "courses" / "RAW1H"
        (course / "Concepts").mkdir(parents=True)
        (course / "section1").mkdir()
        (course / "course_config.json").write_text(json.dumps({
            "course_code": "RAW1H", "course_name": "Raw HTML", "num_sections": 1, "section_numbers": [1],
            "shared_folders": ["Concepts"], "shared_files": [], "per_section_folders": [],
            "per_section_files": [], "hidden": [], "expandable": ["Concepts"],
        }), encoding="utf-8")
        (course / "section1" / "index.md").write_text("---\ntitle: Welcome\n---\nWelcome.\n", encoding="utf-8")
        for name, (typed, _shown) in PAGES.items():
            page = course / "Concepts" / f"{name}.md"
            page.write_text(f"---\ntitle: {name}\n---\n{typed}", encoding="utf-8")
        cls.run_said = subprocess.run(
            [sys.executable, str(HERE / "build_site.py"), "--course=RAW1H", "--section=1", "--build-only"],
            env=toolchain_environment(root), cwd=root, capture_output=True, text=True, encoding="utf-8",
            errors="replace", timeout=540)
        cls.pages: dict[str, str] = {}
        for page in root.rglob("public/Concepts/*.html"):
            cls.pages[page.stem.replace("-", " ")] = page.read_text(encoding="utf-8")

    def test_the_site_builds(self) -> None:
        said = (self.run_said.stdout + self.run_said.stderr)[-3000:]
        self.assertEqual(self.run_said.returncode, 0, said)

    def test_every_page_keeps_its_words_and_its_shape(self) -> None:
        for name, (_typed, shown) in PAGES.items():
            with self.subTest(page=name):
                self.assertIn(name, self.pages, "the page was not built")
                self.assertEqual(outline(self.pages[name]), shown)


if __name__ == "__main__":
    unittest.main()
