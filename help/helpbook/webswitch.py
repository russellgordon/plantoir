"""The website's Mac and Windows switch (#840, ruled 2026-11-14): "plantoir.app/help
gets a Mac/Windows switch in v2.0.0, so Windows teachers see their own steps
on the website too."

The web copy holds two sets of pages. The Mac's are where they always were,
`<id>.html`, addresses that never move. The PC's are in `windows/<id>.html`: every
page in Windows' words (menus, control names, keys, "PC", Windows' own
pictures), rendered by the same renderer as the Windows app's Help, so a PC
page on the website and in the app say the same thing. What differs from the
app's Help is only what the web copy differs in: a search form on each page,
the switch, and nothing the web copy withholds (#804).

Two sets and not one page that swaps its runs: a page's words OUTSIDE its
`{{mac}}` and `{{windows}}` runs differ by platform too (a menu path, a
control's label, a shortcut), and so can its step numbers.

The switch is two words in each page's top bar, Mac and Windows (the ruling's
words; a page's own text says PC, Help's word for the computer), the one being read marked
and the other a link to the same page in the other set. It is a link, so it
works with scripts turned off. It does not choose for the visitor and does
not remember: both are the owner's to rule.
"""

from __future__ import annotations

import shutil
from pathlib import Path
from typing import Callable, List, Set, Tuple

from .folders import place_picture
from .render import CONTENTS_FILE, PC_FOLDER, SWITCH_STYLESHEET, HelpSource, PageRenderer, pages_in_form
from .web import ASSETS_FOR_THE_WEB, search_index, web_page_ids
from .windowsbook import WINDOWS_PICTURES, Gap, what_windows_owes


def pc_page_ids(source: HelpSource) -> Set[str]:
    """The pages of the PC set: those the web copy holds that Windows has."""
    on_the_web: Set[str] = web_page_ids(source)
    for_windows: Set[str] = pages_in_form(source, "windows")
    ids: Set[str] = set()
    for page_id in on_the_web:
        if page_id in for_windows:
            ids.add(page_id)
    return ids


def render_pc(source: HelpSource, mac_ids: Set[str]) -> Tuple[PageRenderer, List[Gap]]:
    """The PC set, rendered, and the names on it that have no Windows words
    yet (kept apart from registries.windows_gaps, as render_windows keeps them)."""
    registries = source.registries
    gaps_already_found: List[Gap] = registries.windows_gaps
    registries.windows_gaps = []
    try:
        renderer = PageRenderer(source, "windows", pc_page_ids(source), on_the_web=True)
        renderer.other_set_ids = mac_ids
        renderer.render_all()
        return renderer, registries.windows_gaps
    finally:
        registries.windows_gaps = gaps_already_found


def what_the_pc_set_owes(source: HelpSource, renderer: PageRenderer, gaps: List[Gap]) -> List[str]:
    """What stops the PC set going live, one line for each thing: the same
    list the Windows app's Help answers to, for the pages this set holds."""
    owed: List[str] = []
    for line in what_windows_owes(source, renderer, gaps):
        owed.append("the PC pages: " + line)
    return owed


def pc_writer(source: HelpSource, renderer: PageRenderer, out: Path) -> Callable[[Path], None]:
    """What build_web calls, inside its own atomic write, to add `windows/`."""
    assets_dir: Path = source.help_dir / "assets"
    old_pictures: Path = out / PC_FOLDER / "pictures"

    def write(folder: Path) -> None:
        pc: Path = folder / PC_FOLDER
        pc.mkdir()
        (pc / CONTENTS_FILE).write_text(renderer.contents_html, encoding="utf-8")
        for page_id in sorted(renderer.pages_html):
            (pc / (page_id + ".html")).write_text(renderer.pages_html[page_id], encoding="utf-8")
        (pc / "assets").mkdir()
        for name in ASSETS_FOR_THE_WEB:
            shutil.copy2(str(assets_dir / name), str(pc / "assets" / name))
        shutil.copy2(str(assets_dir / SWITCH_STYLESHEET), str(pc / "assets" / SWITCH_STYLESHEET))
        (pc / "assets" / "search-index.js").write_text(
            search_index(source, renderer, renderer.included_ids), encoding="utf-8"
        )
        for name in sorted(renderer.pictures_used):
            place_picture(
                source.help_dir / "pictures" / WINDOWS_PICTURES / name, pc / "pictures" / name, old_pictures / name
            )

    return write
