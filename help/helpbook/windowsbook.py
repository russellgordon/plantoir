"""The Windows form: the folder the Windows app carries as `Help` beside
Plantoir.exe and shows in its own Help window (#886).

The same pages as the Mac book, the assistant section included, in Windows'
words: every {{menu:}}, {{control:}} and {{key:}} is read from the registries'
Windows column, {{machine}} says "PC", {{windows}} runs show and {{mac}} runs do
not, and a picture is Windows' own or is not there. Laid out flat like the web
copy, with the web copy's search on the contents page (`index.html?q=…`). No
page carries a search form, because the window has the one search box, as Help
Viewer does on the Mac.

It is built from the repository alone, on either platform. A name with no
Windows words yet is left empty, never filled with the Mac's, and
--release-windows refuses it.
"""

from __future__ import annotations

import json
import re
import shutil
from pathlib import Path
from typing import Dict, List, Tuple

from .checks import NEEDS_NO_RUN, run_lines
from .folders import build_atomically, folder_size, human_size, place_picture
from .problems import HelpError
from .render import CONTENTS_FILE, WINDOWS_PICTURES, HelpSource, Page, PageRenderer, pages_in_form
from .web import ASSETS_FOR_THE_WEB, search_index, searchable_text

# The ids of the pages the folder holds, for the app: the Mac book's anchors.json.
PAGES_FILE = "pages.json"

# What only a Mac has, or what only a Mac calls it. Not here: "iCloud",
# "Terminal" and "MacBook" (iCloud Drive and a Terminal are on Windows too, and
# a MacBook is a thing a PC's user may name), "menu bar", "Escape" and "Delete"
# (Plantoir's window and a PC's keyboard have them), "Command or Ctrl" and
# "Control on a Mac" (a student on any computer) and "Command Prompt".
MAC_WORDS = re.compile(
    "|".join(
        [
            r"(?<!\bControl on a )\bMac\b",
            r"\bmacOS\b",
            r"\bFinder\b",
            r"\bSystem (?:Settings|Preferences)\b",
            r"\bTrash\b",
            r"\bthe Dock\b",
            r"\bGet Info\b",
            r"\bQuick Look\b",
            r"\bKeychain\b",
            r"\bSpotlight\b",
            r"\bLaunchpad\b",
            r"\bActivity Monitor\b",
            r"\bTime Machine\b",
            r"\bForce Quit\b",
            r"\bApplications folder\b",
            r"\bApple menu\b",
            r"\bPlantoir menu\b",
            r"\bDesktop & Documents\b",
            # The keyboard: a PC has Ctrl, Alt and Enter.
            r"[⌘⌥⌃⇧]",
            r"\bCommand\b(?! or Ctrl\b| Prompt\b)",
            r"\bOption\b",
            r"\bControl-(?:click\b|[A-Z]\b)",
            r"\bReturn\b(?! to\b)",
        ]
    )
)

Gap = Tuple[str, int, str]


def render_windows(source: HelpSource) -> Tuple[PageRenderer, List[Gap]]:
    """The whole Windows form, rendered, and the names on it that have no
    Windows words yet. Those are kept apart from registries.windows_gaps, which
    is about the passages the web copy carries: a gap here is no reason to
    stop the website."""
    registries = source.registries
    gaps_the_web_carries: List[Gap] = registries.windows_gaps
    registries.windows_gaps = []
    try:
        renderer = PageRenderer(source, "windows", pages_in_form(source, "windows"))
        renderer.render_all()
        return renderer, registries.windows_gaps
    finally:
        registries.windows_gaps = gaps_the_web_carries


def needs_a_windows_run(page: Page) -> bool:
    return len(run_lines(page, "mac")) > 0 and len(run_lines(page, "windows")) == 0 and NEEDS_NO_RUN not in page.fields


def what_windows_owes(source: HelpSource, renderer: PageRenderer, gaps: List[Gap]) -> List[str]:
    """What stops the Windows form being released, one line for each thing."""
    owed: List[str] = []
    for page in source.pages:
        if page.id in renderer.included_ids and page.is_stub:
            owed.append(page.id + " is still a stub")
    for page in source.pages:
        if page.id not in renderer.included_ids:
            continue
        shown: str = page.title + " " + renderer.description(page) + " " + searchable_text(renderer.pages_html[page.id])
        words: List[str] = []
        for found in MAC_WORDS.finditer(shown):
            if found.group(0) not in words:
                words.append(found.group(0))
        if len(words) > 0:
            owed.append(source.page_file_label(page) + " shows a Windows reader the Mac's words: " + ", ".join(words))
    # What a {{mac}} run says is lost on a PC, a numbered step included, unless
    # a {{windows}} run says it for one or the page says why none is needed.
    for page in source.pages:
        if page.id not in renderer.included_ids or not needs_a_windows_run(page):
            continue
        lines: List[str] = []
        for line in run_lines(page, "mac"):
            lines.append(str(line))
        owed.append(
            source.page_file_label(page) + ":" + ", ".join(lines) + " leaves a {{mac}} run out and the page has no "
            "{{windows}} run: write one, or say why none is needed in the page's `" + NEEDS_NO_RUN + ":`"
        )
    # One line for each name, with every place it is used.
    places: Dict[str, List[str]] = {}
    for file, line, message in gaps:
        places.setdefault(message, []).append(file + ":" + str(line))
    for message in sorted(places):
        owed.append(message + ": " + ", ".join(places[message]))
    for file, line, reference in source.registries.fills_owed_used:
        owed.append(file + ":" + str(line) + ": {{say:" + reference + "}} still shows its placeholder")
    return owed


def build_windows(source: HelpSource, renderer: PageRenderer, out: Path, refusals: List[str]) -> str:
    """Writes the folder; returns the summary line. `refusals` is what
    what_windows_owes found, for a release; empty for a developer's build."""
    if len(refusals) > 0:
        raise HelpError(
            "Windows' Help is not ready to be released (" + str(len(refusals)) + " refusals):\n  " + "\n  ".join(refusals)
        )
    included: List[str] = []
    for page in source.pages:
        if page.id in renderer.included_ids:
            included.append(page.id)
    assets_dir: Path = source.help_dir / "assets"
    old_pictures: Path = out / "pictures"

    def write(folder: Path) -> None:
        (folder / CONTENTS_FILE).write_text(renderer.contents_html, encoding="utf-8")
        for page_id in included:
            (folder / (page_id + ".html")).write_text(renderer.pages_html[page_id], encoding="utf-8")
        (folder / "assets").mkdir()
        for name in ASSETS_FOR_THE_WEB:
            shutil.copy2(str(assets_dir / name), str(folder / "assets" / name))
        (folder / "assets" / "search-index.js").write_text(
            search_index(source, renderer, renderer.included_ids), encoding="utf-8"
        )
        for name in sorted(renderer.pictures_used):
            place_picture(
                source.help_dir / "pictures" / WINDOWS_PICTURES / name, folder / "pictures" / name, old_pictures / name
            )
        (folder / PAGES_FILE).write_text(json.dumps(included, indent=1) + "\n", encoding="utf-8")

    build_atomically(out, write)
    return "Windows' Help: " + str(len(included)) + " pages, " + human_size(folder_size(out))
