"""The web form: the same pages as a plain folder of `<id>.html` files.

Flat, with relative links, so it works from `file://` (Windows will open it
that way) and on plantoir.app at `/help/<id>.html`, where these become
addresses that must never move once deployed. Search reads
`assets/search-index.js`, a script rather than a fetched file, so it works
from `file://` too. The assistant section is left out unless
help/facts.json -> assistantOnTheWeb is true (decision 12, #804).
"""

from __future__ import annotations

import html
import json
import re
import shutil
from pathlib import Path
from typing import Any, Callable, Dict, List, Optional, Set

from .folders import build_atomically, folder_size, human_size, place_picture
from .problems import HelpError
from .render import CONTENTS_FILE, SWITCH_STYLESHEET, HelpSource, PageRenderer
from .tokens import machine_word

ASSETS_FOR_THE_WEB = ["tokens.css", "help.css", "search.js"]


def web_page_ids(source: HelpSource) -> Set[str]:
    included: Set[str] = set()
    for page in source.pages:
        if not page.in_form("web"):
            continue
        if not source.registries.assistant_on_the_web:
            if page.assistant or page.id in source.withheld_pages:
                continue
        included.add(page.id)
    return included


def searchable_text(page_html: str) -> str:
    """What a reader of the web page reads, for the search index: the page's
    <main> as rendered, so menu paths, control labels, shortcuts and contract
    sentences are in it, without the Windows runs the page hides."""
    main_start: int = page_html.find("<main>")
    main_end: int = page_html.find("</main>")
    text: str = page_html[main_start + len("<main>"):main_end] if main_start >= 0 and main_end > main_start else page_html
    text = re.sub(r'<div data-platform="windows">.*?<!--/windows--></div>', " ", text, flags=re.DOTALL)
    # The fixed interface words (the stub box, a placeholder's heading) are not the page's.
    text = re.sub(r'<div class="being-written".*?</div>', " ", text, flags=re.DOTALL)
    text = re.sub(r'<p class="placeholder-heading">.*?</p>', " ", text, flags=re.DOTALL)
    text = re.sub(r"<[^>]+>", " ", text)
    return " ".join(html.unescape(text).split())


def words_searched(text: str, renderer: PageRenderer) -> str:
    """A question or a keyword as the search of this form holds it. Neither
    takes {{machine}}, so the Windows form says PC for Mac here."""
    if renderer.form != "windows":
        return text
    return re.sub(r"\bMac\b", machine_word("windows"), text)


def search_index(source: HelpSource, renderer: PageRenderer, included: Set[str]) -> str:
    entries: List[Dict[str, Any]] = []
    for page in source.pages:
        if page.id not in included or not page.indexed:
            continue
        keywords: List[str] = []
        for keyword in page.keywords:
            keywords.append(words_searched(keyword, renderer))
        entries.append(
            {
                "id": page.id,
                "title": page.title,
                "question": words_searched(page.question, renderer),
                "description": renderer.description(page),
                "keywords": keywords,
                "text": searchable_text(renderer.pages_html[page.id]),
            }
        )
    words: Dict[str, str] = {
        "resultsHeading": source.interface["searchResultsHeading"],
        "noMatch": source.interface["searchNoMatch"],
        "moreOne": source.interface["searchMoreOne"],
        "more": source.interface["searchMore"],
    }
    return (
        "window.PLANTOIR_HELP_WORDS = " + json.dumps(words, ensure_ascii=False) + ";\n"
        "window.PLANTOIR_HELP_INDEX = " + json.dumps(entries, ensure_ascii=False, indent=1) + ";\n"
    )


def release_refusals(source: HelpSource, renderer: PageRenderer, included: Set[str]) -> List[str]:
    """What stops the web copy going live: any stub, any Windows passage with
    a token that has no Windows words yet, any sentence still owed its fill, any
    placeholder picture
    (for website/build.py --deploy to call when #840 P6 integrates /help/)."""
    refusals: List[str] = []
    for page in source.pages:
        if page.id in included and page.is_stub:
            refusals.append(page.id + " is still a stub")
    for file, line, message in source.registries.windows_gaps:
        refusals.append(file + ":" + str(line) + ": " + message)
    for file, line, reference in source.registries.fills_owed_used:
        refusals.append(file + ":" + str(line) + ": {{say:" + reference + "}} still shows its placeholder")
    for scene_id in renderer.placeholders:
        refusals.append("scene " + scene_id + " is still a placeholder")
    return refusals


def build_web(
    source: HelpSource,
    renderer: PageRenderer,
    out: Path,
    release: bool,
    write_more: Optional[Callable[[Path], None]] = None,
    more_refusals: Optional[List[str]] = None,
) -> str:
    """`renderer` is a "web" renderer that has run render_all() and whose checks have passed.
    `write_more` adds the PC pages to the same folder, and `more_refusals` is
    what stops THEM going live (webswitch.py, #840)."""
    included: Set[str] = renderer.included_ids
    pages_html: Dict[str, str] = renderer.pages_html
    contents_html: str = renderer.contents_html
    if release:
        refusals: List[str] = release_refusals(source, renderer, included)
        if more_refusals is not None:
            refusals.extend(more_refusals)
        if len(refusals) > 0:
            shown: List[str] = refusals[:20]
            more: str = ""
            if len(refusals) > 20:
                more = "\n  … and " + str(len(refusals) - 20) + " more"
            raise HelpError(
                "the web copy is not ready to go live (" + str(len(refusals)) + " refusals):\n  "
                + "\n  ".join(shown) + more
            )
    assets_dir: Path = source.help_dir / "assets"
    old_pictures: Path = out / "pictures"

    def write(folder: Path) -> None:
        (folder / CONTENTS_FILE).write_text(contents_html, encoding="utf-8")
        for page_id in sorted(pages_html):
            (folder / (page_id + ".html")).write_text(pages_html[page_id], encoding="utf-8")
        (folder / "assets").mkdir()
        for name in ASSETS_FOR_THE_WEB:
            shutil.copy2(str(assets_dir / name), str(folder / "assets" / name))
        (folder / "assets" / "search-index.js").write_text(search_index(source, renderer, included), encoding="utf-8")
        for name in sorted(renderer.pictures_used):
            place_picture(source.help_dir / "pictures" / name, folder / "pictures" / name, old_pictures / name)
        if renderer.other_set_ids is not None:
            shutil.copy2(str(assets_dir / SWITCH_STYLESHEET), str(folder / "assets" / SWITCH_STYLESHEET))
        if write_more is not None:
            write_more(folder)

    build_atomically(out, write)
    return "web copy: " + str(len(pages_html)) + " pages, " + human_size(folder_size(out))
