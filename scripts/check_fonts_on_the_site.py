#!/usr/bin/env python3
"""
No page of a built site asks another website for a font (#566).

    python3 scripts/check_fonts_on_the_site.py <the built site's public folder>

`verify.sh` runs it on the site it built (6h, the font variables). There are
two kinds of page, and both are held to that rule:

* A page the site's builder WROTE: every page of the course. It also links the
  site's own fonts, static/fonts/fonts.css.
* A page the site CARRIES whole, with a program somebody else wrote: the
  simulations' own pages (static/phet, #674) and the circuit simulator with its
  licence page (static/circuitjs, #487). Each opens in a frame or a tab of its
  own and brings its own look, so it is not asked to link the course's fonts.
  Its scripts and stylesheets are read as well, since a font can be asked for
  there and never be named in the page.

The two folders are named one by one on purpose: a page anywhere else that does
not link the site's fonts is a fault, a new program's page included, until
somebody has decided which kind it is.
"""
from __future__ import annotations

import re
import sys
from html.parser import HTMLParser
from pathlib import Path

CARRIED_WHOLE = ("static/phet", "static/circuitjs")
SITE_FONTS = "static/fonts/fonts.css"

# A <link> of one of these kinds makes the browser ask the address for something.
# (A canonical address or a licence is only named.)
ASKING_LINKS = {"stylesheet", "preload", "prefetch", "preconnect", "dns-prefetch"}

OUTSIDE = r"""["'\\\s]*(?:https?:)?//"""
ASKS_IN_STYLE_OR_SCRIPT = [
    ("a stylesheet imported from another website", re.compile(r"@import\s*(?:url\()?" + OUTSIDE, re.I)),
    ("a typeface whose file is on another website", re.compile(r"@font-face\s*\{[^}]*url\(" + OUTSIDE, re.I)),
    ("a typeface a script fetches from another website",
     re.compile(r"new\s+FontFace\([^,()]*,\s*[\"'`]\s*url\(" + OUTSIDE, re.I)),
    ("a font file on another website",
     re.compile(r"(?:https?:)?//[^\s\"'`()<>\\]+\.(?:woff2?|ttf|otf|eot)\b", re.I)),
    ("Google's fonts", re.compile(r"fonts\.(?:googleapis|gstatic)\.com", re.I)),
]


class _Links(HTMLParser):
    def __init__(self) -> None:
        super().__init__()
        self.links: list[tuple[set[str], str]] = []

    def handle_starttag(self, tag: str, attributes) -> None:
        if tag == "link":
            named = dict(attributes)
            kinds = set((named.get("rel") or "").lower().split())
            self.links.append((kinds, (named.get("href") or "").strip()))

    handle_startendtag = handle_starttag


def links_in(html: str) -> list[tuple[set[str], str]]:
    reader = _Links()
    reader.feed(html)
    return reader.links


def asks_elsewhere(text: str) -> list[str]:
    """What a page's, stylesheet's or script's own text asks another website for."""
    found = []
    for name, pattern in ASKS_IN_STYLE_OR_SCRIPT:
        if pattern.search(text):
            found.append(name)
    return found


def linked_elsewhere(html: str) -> list[str]:
    found = []
    for kinds, address in links_in(html):
        if kinds & ASKING_LINKS and re.match(r"(?:https?:)?//", address, re.I):
            found.append(f"a link to {address}")
    return found


def carried_folder(page: str) -> str | None:
    for folder in CARRIED_WHOLE:
        if page.startswith(folder + "/"):
            return folder
    return None


def problems_with(public: Path) -> tuple[list[str], int, list[str]]:
    """(the problems, how many pages the builder wrote, the pages carried whole)"""
    problems: list[str] = []
    written = 0
    carried: list[str] = []
    for path in sorted(public.rglob("*.html")):
        page = path.relative_to(public).as_posix()
        html = path.read_text(encoding="utf-8", errors="replace")
        if carried_folder(page) is not None:
            carried.append(page)
            for asked in linked_elsewhere(html) + asks_elsewhere(html):
                problems.append(f"{page} asks another website for a font: {asked}")
            continue
        written += 1
        # The head alone: a teacher may write about a font's address in a page.
        head = html.split("</head>")[0]
        for asked in linked_elsewhere(head) + asks_elsewhere(head):
            problems.append(f"{page} asks another website for a font: {asked}")
        if "<head>" in head and 'http-equiv="refresh"' not in head:
            own = False
            for kinds, address in links_in(head):
                if "stylesheet" in kinds and re.fullmatch(r"(?:\.{0,2}/)*" + re.escape(SITE_FONTS), address):
                    own = True
            if not own:
                problems.append(f"{page} does not link the site's own fonts")
    for folder in CARRIED_WHOLE:
        for path in sorted((public / folder).rglob("*")):
            if path.suffix not in (".css", ".js", ".mjs") or not path.is_file():
                continue
            for asked in asks_elsewhere(path.read_text(encoding="utf-8", errors="replace")):
                problems.append(f"{path.relative_to(public).as_posix()} asks another website for a font: {asked}")
    if written == 0:
        problems.append("the site has no page of its own, so nothing was checked")
    return problems, written, carried


def main(arguments: list[str]) -> int:
    if len(arguments) != 1:
        print(__doc__)
        return 2
    problems, written, carried = problems_with(Path(arguments[0]))
    for problem in problems:
        print("   " + problem)
    print(f"   {written} pages link the site's own fonts or are named above; "
          f"{len(carried)} carried whole: {', '.join(carried) or 'none'}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
