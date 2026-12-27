"""Reading help/ and turning each page into HTML, for the Mac book, the web
copy and the Windows app's Help alike. A page with no file under help/pages/ is a STUB: its outline title,
its question, and a fixed "being written" box.
"""

from __future__ import annotations

import datetime
import html
import re
import struct
from pathlib import Path
from typing import Any, Dict, List, Optional, Set, Tuple

from . import BOOK_TITLE, CONTENTS_ANCHOR, LANGUAGE_TAG
from .frontmatter import read_front_matter
from .markdown import continues_steps, parse_body, split_inline, step_sequence, walk_blocks
from .problems import HelpError, Problems
from .tokens import Registries, fill_machine, read_json, split_fills
from .words import WordRules

CONTENTS_FILE = "index.html"
# The folder of the web copy that holds the PC pages (webswitch.py, #840).
PC_FOLDER = "windows"
# The words of the website's switch: the owner's, from the ruling ("a
# Mac/Windows switch", #840, 2026-11-14). The pages themselves go on calling
# the computer a PC, which is Help's own word for it ({{machine}}).
SWITCH_WORDS = {"mac": "Mac", "windows": "Windows"}
# The stylesheet only the web copy links, for the switch.
SWITCH_STYLESHEET = "switch.css"
# The forms Help is built in. An outline page may carry `platforms`, a list of
# the forms it is in; without it, it is in all of them (#1007).
FORMS = ("mac", "web", "windows")
# Windows' own pictures, under the same scene names (#886).
WINDOWS_PICTURES = "windows"
INTRO_PAGE = "index"


class Page:
    """One outline entry, with its source file when there is one."""

    def __init__(self, outline_entry: Dict[str, Any], section: Dict[str, Any]) -> None:
        self.id: str = str(outline_entry.get("id", ""))
        self.entry = outline_entry
        self.section = section
        self.file: Optional[str] = None
        self.fields: Dict[str, Any] = {}
        self.blocks: List[Dict[str, Any]] = []

    @property
    def title(self) -> str:
        return str(self.entry.get("title", ""))

    @property
    def question(self) -> str:
        return str(self.entry.get("question", ""))

    @property
    def is_stub(self) -> bool:
        return self.file is None

    @property
    def assistant(self) -> bool:
        return self.entry.get("assistant") is True

    @property
    def indexed(self) -> bool:
        if "indexed" in self.fields:
            return self.fields["indexed"] is True
        return self.entry.get("indexed", True) is True

    @property
    def platforms(self) -> List[str]:
        """The forms this page is in; checks.py refuses a value that is not one."""
        written: Any = self.entry.get("platforms")
        if not isinstance(written, list):
            return list(FORMS)
        return written

    def in_form(self, form: str) -> bool:
        return form in self.platforms

    @property
    def words_platform(self) -> str:
        """Whose menus, labels and {{machine}} the page's own passages use:
        Windows' for a page that is for Windows and not for the Mac."""
        if self.in_form("windows") and not self.in_form("mac"):
            return "windows"
        return "mac"

    @property
    def scene_ids(self) -> List[str]:
        return list(self.entry.get("sceneIds", []))

    def description(self, platform: str) -> str:
        """The page's own summary, naming the computer as `platform` does, in
        Windows' own words where the page gives them."""
        if self.is_stub:
            return self.question
        if platform == "windows" and "descriptionOnWindows" in self.fields:
            return fill_machine(str(self.fields["descriptionOnWindows"]), platform)
        return fill_machine(str(self.fields.get("description", "")), platform)

    @property
    def keywords(self) -> List[str]:
        value = self.fields.get("keywords", [])
        if isinstance(value, list):
            return value
        return []


class HelpSource:
    """Everything under help/, read once, plus the repository files it is checked against."""

    def __init__(self, repo: Path, help_dir: Path, problems: Problems, today: Optional[datetime.date] = None) -> None:
        self.repo = repo
        self.help_dir = help_dir
        self.problems = problems
        self.today = today if today is not None else datetime.date.today()
        self.outline: Dict[str, Any] = read_json(help_dir / "outline.json")
        self.registries = Registries(repo, help_dir, self.today)
        self.words = WordRules.load(repo, help_dir)
        self.interface: Dict[str, str] = read_json(help_dir / "interface-words.json").get("words", {})
        for key in ("stubSentence", "placeholderHeading", "searchLabel", "searchButton", "searchResultsHeading", "searchNoMatch", "searchMoreOne", "searchMore", "factsChecked", "factsCheckedAgainst", "platformSwitchLabel"):
            if not isinstance(self.interface.get(key), str) or self.interface[key].strip() == "":
                raise HelpError("help/interface-words.json -> words needs `" + key + "`")
        withheld = read_json(help_dir / "withheld-on-the-web.json").get("terms", [])
        self.withheld_terms: List[Tuple[Any, str]] = []
        for term in withheld:
            try:
                compiled = re.compile(str(term.get("pattern", "")), re.IGNORECASE)
            except re.error as error:
                raise HelpError("help/withheld-on-the-web.json: the pattern " + repr(term.get("pattern")) + " is not a valid pattern (" + str(error) + ")")
            self.withheld_terms.append((compiled, str(term.get("why", ""))))
        self.withheld_pages: Set[str] = set()
        for entry in read_json(help_dir / "withheld-on-the-web.json").get("pages", []):
            self.withheld_pages.add(str(entry.get("id", "")))
        # Findings that stop only the web copy (#804): failures under --web and
        # --release-web, warnings under --check and --mac.
        self.web_findings: List[Tuple[str, Optional[int], str]] = []
        self.pages: List[Page] = []
        self.pages_by_id: Dict[str, Page] = {}
        self.intro: Optional[Page] = None
        for section in self.outline.get("sections", []):
            for entry in section.get("pages", []):
                page = Page(entry, section)
                self.pages.append(page)
                if page.id not in self.pages_by_id:
                    self.pages_by_id[page.id] = page
        self._read_page_files()

    def _read_page_files(self) -> None:
        pages_dir: Path = self.help_dir / "pages"
        if not pages_dir.exists():
            return
        for path in sorted(pages_dir.iterdir()):
            if path.name.startswith("."):
                continue
            relative: str = "help/pages/" + path.name
            if path.suffix != ".md" or not path.is_file():
                self.problems.fail(relative, None, "help/pages/ holds <id>.md files only")
                continue
            text: str = path.read_text(encoding="utf-8")
            fields, body, first_line = read_front_matter(relative, text, self.problems)
            page_id: str = path.stem
            if page_id == INTRO_PAGE:
                intro = Page({"id": INTRO_PAGE, "title": BOOK_TITLE, "indexed": False}, {})
                intro.file = relative
                intro.fields = fields
                intro.blocks = parse_body(relative, body, first_line, self.problems)
                self.intro = intro
                continue
            if "id" not in fields:
                self.problems.fail(relative, 1, "front matter carries `id`")
            elif fields["id"] != page_id:
                self.problems.fail(relative, 1, "`id: " + str(fields["id"]) + "` differs from the file name " + page_id)
            page = self.pages_by_id.get(page_id)
            if page is None:
                self.problems.fail(relative, 1, page_id + " is not a page in help/outline.json")
                continue
            page.file = relative
            page.fields = fields
            page.blocks = parse_body(relative, body, first_line, self.problems)

    def page_file_label(self, page: Page) -> str:
        if page.file is not None:
            return page.file
        return "help/outline.json (" + page.id + ")"


# MARK: pictures

def webp_size(path: Path) -> Tuple[int, int]:
    """A WebP's pixel width and height, read from its header (stdlib only)."""
    data: bytes = path.read_bytes()[:40]
    if len(data) < 30 or data[0:4] != b"RIFF" or data[8:12] != b"WEBP":
        raise HelpError(str(path) + " is not a WebP file")
    chunk: bytes = data[12:16]
    if chunk == b"VP8X":
        width = 1 + int.from_bytes(data[24:27], "little")
        height = 1 + int.from_bytes(data[27:30], "little")
        return width, height
    if chunk == b"VP8L":
        if data[20] != 0x2F:
            raise HelpError(str(path) + " has a bad lossless WebP signature")
        bits: int = struct.unpack("<I", data[21:25])[0]
        return 1 + (bits & 0x3FFF), 1 + ((bits >> 14) & 0x3FFF)
    if chunk == b"VP8 ":
        width_bits, height_bits = struct.unpack("<HH", data[26:30])
        return width_bits & 0x3FFF, height_bits & 0x3FFF
    raise HelpError(str(path) + " has an unknown WebP chunk " + repr(chunk))


# MARK: the page renderer

def pages_in_form(source: HelpSource, form: str) -> Set[str]:
    """The ids of the pages whose outline entry puts them in a form."""
    ids: Set[str] = set()
    for page in source.pages:
        if page.in_form(form):
            ids.add(page.id)
    return ids


def slug(text: str) -> str:
    lowered: str = re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-")
    if lowered == "":
        return "part"
    return lowered


class PageRenderer:
    """Renders pages for one form: "mac" (the Help book), "web", or "windows"
    (the Windows app's Help, where EVERY page speaks Windows' words, #886).

    `on_the_web` makes a "windows" renderer write the website's PC pages
    (#840, the Mac and PC switch): Windows' words on every page, as in the
    Windows app's Help, with what only the web copy has (the search form on
    each page, the switch) and without what the web copy withholds (#804)."""

    def __init__(self, source: HelpSource, form: str, included_ids: Set[str], on_the_web: bool = False) -> None:
        self.source = source
        self.form = form
        self.is_web: bool = form == "web" or on_the_web
        # The switch (webswitch.py): the ids of the pages the OTHER platform's
        # set on the website holds, or None when this renderer shows no switch.
        self.other_set_ids: Optional[Set[str]] = None
        self.included_ids = included_ids
        self.problems = source.problems
        self.registries = source.registries
        self.pictures_used: Set[str] = set()
        self.placeholders: List[str] = []
        self.list_starts: Dict[int, int] = {}
        self.prefix: str = "../" if form == "mac" else ""

    def words_platform(self, page: Page) -> str:
        """Whose menus, labels and {{machine}} this form's copy of a page uses."""
        return "windows" if self.form == "windows" else page.words_platform

    def description(self, page: Page) -> str:
        return page.description(self.words_platform(page))

    # MARK: inline

    def scan_web(self, fragment: str, page: Page, line: Optional[int]) -> None:
        """The withheld check, on what the web copy SHOWS: rendered text after
        every token is filled, code, alt text, titles and link targets. So no
        token, code span or link is a way round it (#804)."""
        if not self.is_web or page.assistant or self.registries.assistant_on_the_web:
            return
        # Inline tags join their words ("**Clau**de" reads "Claude"); other tags part them.
        joined: str = re.sub(r"</?(?:strong|em|b|i|code|span|kbd|a)\b[^>]*>", "", fragment)
        pieces: List[str] = [html.unescape(re.sub(r"<[^>]+>", " ", joined))]
        for value in re.findall(r'\b(?:alt|href|title|aria-label|content)="([^"]*)"', fragment):
            pieces.append(html.unescape(value))
        text: str = " ".join(" ".join(pieces).split())
        file: str = self.source.page_file_label(page)
        for pattern, why in self.source.withheld_terms:
            found = pattern.search(text)
            if found is not None:
                self.source.web_findings.append(
                    (file, line, "names " + repr(found.group(0)) + " (" + why + ") outside an {{assistant}} run: "
                     "the web copy may not say it yet (help/withheld-on-the-web.json, #804)")
                )

    def inline(self, text: str, page: Page, line: int, platform: str) -> str:
        rendered: str = self._inline(text, page, line, platform)
        self.scan_web(rendered, page, line)
        return rendered

    def _inline(self, text: str, page: Page, line: int, platform: str) -> str:
        file: str = self.source.page_file_label(page)
        parts: List[str] = []
        for kind, value in split_inline(text):
            if kind == "text":
                parts.append(html.escape(str(value), quote=False))
            elif kind == "code":
                parts.append("<code>" + html.escape(str(value), quote=False) + "</code>")
            elif kind == "token":
                self.check_fill_words(str(value), page, line)
                parts.append(self.registries.render_inline(str(value), platform, file, line, self.problems))
            elif kind == "bold":
                parts.append("<strong>" + self.inline(str(value), page, line, platform) + "</strong>")
            elif kind == "italic":
                parts.append("<em>" + self.inline(str(value), page, line, platform) + "</em>")
            else:
                words, target = value
                parts.append(self.link(words, target, page, line, platform))
        return "".join(parts)

    def check_fill_words(self, token: str, page: Page, line: int) -> None:
        """A say token's fills are the page's own words inside the app's
        sentence, so they meet the page's word rules (#1007)."""
        if not token.startswith("say:"):
            return
        file: str = self.source.page_file_label(page)
        _reference, fills = split_fills(token)
        for name, words in fills:
            self.source.words.check(page.id, file, line, words, self.problems)
            if re.search(r"\bMac\b", words) is not None:
                self.problems.fail(file, line, "fills {" + name + "} with words that say \"Mac\": the page is built for Windows too (#898)")

    def link(self, words: str, target: str, page: Page, line: int, platform: str) -> str:
        file: str = self.source.page_file_label(page)
        inner: str = self.inline(words, page, line, platform)
        if target.startswith("page:"):
            page_id: str = target[5:]
            if page_id not in self.source.pages_by_id:
                self.problems.fail(file, line, "links to page:" + page_id + ", which is not in help/outline.json")
                return inner
            if not self.source.pages_by_id[page_id].in_form(self.form):
                # Not a page of this form: checks.py refuses the link wherever this form shows it.
                return inner
            if self.is_web and not self.source.pages_by_id[page_id].in_form("web"):
                # The website's PC pages: a page the outline keeps off the web is in neither set.
                return inner
            if page_id not in self.included_ids:
                # Left out of this form (the assistant section on the web): the words stay, the link goes,
                # and a link to the assistant section from an ordinary page belongs in an {{assistant}} run.
                if self.is_web and not page.assistant:
                    self.source.web_findings.append(
                        (file, line, "links to " + page_id + ", which the web copy leaves out (#804), outside an "
                         "{{assistant}} run: its words would show there without it")
                    )
                return inner
            return '<a href="' + page_id + '.html">' + inner + "</a>"
        if re.match(r"^https://[A-Za-z0-9.-]+\.[A-Za-z]{2,}(?::\d+)?(?:[/?#][^\s<>\"]*)?$", target) is not None:
            return '<a href="' + html.escape(target) + '">' + inner + "</a>"
        self.problems.fail(file, line, "a link goes to page:<id> or to a well-formed https:// address, not " + repr(target))
        return inner

    # MARK: blocks

    def shown_runs(self) -> Tuple[str, ...]:
        """The runs this form shows a reader (hidden Windows runs excluded)."""
        if self.form == "windows":
            if self.is_web and not self.registries.assistant_on_the_web:
                return ("windows",)
            return ("windows", "assistant")
        if self.form == "mac" or self.registries.assistant_on_the_web:
            return ("mac", "assistant")
        return ("mac",)

    def number_steps(self, blocks: List[Dict[str, Any]]) -> None:
        """The number each numbered list starts at IN THIS FORM. The source
        numbers count as the Mac book shows the page; the web copy leaves out
        an {{assistant}} run while the switch is off, so its steps are counted
        again here and a web page never shows 1, 2, 4."""
        counter: int = 0
        for block, inside_run in step_sequence(blocks, self.shown_runs()):
            if block["kind"] == "list" and block["ordered"] and len(block["items"]) > 0:
                # Counted from what this form shows: a list whose earlier steps were all
                # in a run left out of this form starts at 1, never at its source number.
                start: int = counter + 1
                self.list_starts[id(block)] = start
                counter = start + len(block["items"]) - 1
                continue
            if continues_steps(block, inside_run):
                continue
            counter = 0

    def blocks(self, blocks: List[Dict[str, Any]], page: Page, platform: str, page_has_windows: bool) -> str:
        self.number_steps(blocks)
        output: List[str] = []
        heading_ids: Set[str] = set()
        self._render_blocks(blocks, page, platform, page_has_windows, output, heading_ids)
        return "\n".join(output)

    def _render_blocks(
        self,
        blocks: List[Dict[str, Any]],
        page: Page,
        platform: str,
        page_has_windows: bool,
        output: List[str],
        heading_ids: Set[str],
    ) -> None:
        for block in blocks:
            kind: str = block["kind"]
            line: int = block["line"]
            if kind == "heading":
                level: int = block["level"]
                base: str = slug(re.sub(r"\{\{[^}]*\}\}|`[^`]*`", "", block["text"]))
                anchor: str = base
                counter: int = 2
                while anchor in heading_ids:
                    anchor = base + "-" + str(counter)
                    counter += 1
                heading_ids.add(anchor)
                output.append(
                    "<h" + str(level) + ' id="' + anchor + '">' + self.inline(block["text"], page, line, platform)
                    + "</h" + str(level) + ">"
                )
            elif kind == "paragraph":
                texts: List[str] = []
                for number, text in block["lines"]:
                    texts.append(self.inline(text, page, number, platform))
                output.append("<p>" + "\n".join(texts) + "</p>")
            elif kind == "list":
                output.append(self.list_html(block, page, platform))
            elif kind == "code":
                css: str = "language-" + block["language"]
                if block["wrap"]:
                    css += " wrap"
                code_html: str = '<pre class="' + css + '"><code>' + html.escape(block["text"], quote=False) + "</code></pre>"
                self.scan_web(code_html, page, line)
                output.append(code_html)
            elif kind == "table":
                output.append(self.table_html(block, page, platform))
            elif kind == "note":
                inner: List[str] = []
                self._render_blocks(block["children"], page, platform, page_has_windows, inner, heading_ids)
                output.append('<aside class="note">' + "\n".join(inner) + "</aside>")
            elif kind == "picture":
                figure_html: str = self.picture_html(block, page, platform)
                self.scan_web(figure_html, page, line)
                output.append(figure_html)
            elif kind == "platform":
                run_platform: str = block["platform"]
                inner_output: List[str] = []
                if run_platform == "assistant":
                    # Kept in the apps' Help; on the web only once the switch is on (#804).
                    if not self.is_web:
                        self._render_blocks(block["children"], page, platform, page_has_windows, inner_output, heading_ids)
                        output.extend(inner_output)
                    elif self.registries.assistant_on_the_web:
                        self._render_blocks(block["children"], page, platform, page_has_windows, inner_output, heading_ids)
                        output.append('<div data-assistant="true">\n' + "\n".join(inner_output) + "\n</div>")
                    continue
                if self.form != "web":
                    if run_platform == self.form:
                        self._render_blocks(block["children"], page, run_platform, page_has_windows, inner_output, heading_ids)
                        output.extend(inner_output)
                    elif run_platform == "windows":
                        # Not shown in the Mac book; rendered only to check its tokens.
                        PageRenderer(self.source, "web", self.included_ids)._render_blocks(
                            block["children"], page, "windows", page_has_windows, inner_output, set()
                        )
                    continue
                self._render_blocks(block["children"], page, run_platform, page_has_windows, inner_output, heading_ids)
                attributes: str = 'data-platform="' + run_platform + '"'
                if run_platform == "mac" and not page_has_windows:
                    attributes += ' data-shared="true"'
                closing: str = "\n</div>"
                if run_platform == "windows":
                    # The marker lets the search index leave hidden Windows runs out.
                    closing = "\n<!--/windows--></div>"
                output.append("<div " + attributes + ">\n" + "\n".join(inner_output) + closing)

    def list_html(self, block: Dict[str, Any], page: Page, platform: str) -> str:
        tag: str = "ol" if block["ordered"] else "ul"
        opening: str = "<" + tag + ">"
        start: int = self.list_starts.get(id(block), block.get("start", 1))
        if block["ordered"] and start != 1:
            opening = '<ol start="' + str(start) + '">'
        items: List[str] = []
        for item in block["items"]:
            texts: List[str] = []
            for number, text in item["lines"]:
                texts.append(self.inline(text, page, number, platform))
            child: str = ""
            if item["children"] is not None:
                child = "\n" + self.list_html(item["children"], page, platform)
            items.append("<li>" + "\n".join(texts) + child + "</li>")
        return opening + "\n" + "\n".join(items) + "\n</" + tag + ">"

    def table_html(self, block: Dict[str, Any], page: Page, platform: str) -> str:
        rows: List[str] = []
        header_cells: List[str] = []
        index: int = 0
        for cell in block["header"]:
            align: str = block["aligns"][index] if index < len(block["aligns"]) else ""
            style: str = ' class="align-' + align + '"' if align != "" else ""
            header_cells.append('<th scope="col"' + style + ">" + self.inline(cell, page, block["line"], platform) + "</th>")
            index += 1
        rows.append("<thead><tr>" + "".join(header_cells) + "</tr></thead>")
        body_rows: List[str] = []
        for number, cells in block["rows"]:
            cell_html: List[str] = []
            column: int = 0
            for cell in cells:
                align = block["aligns"][column] if column < len(block["aligns"]) else ""
                style = ' class="align-' + align + '"' if align != "" else ""
                cell_html.append("<td" + style + ">" + self.inline(cell, page, number, platform) + "</td>")
                column += 1
            body_rows.append("<tr>" + "".join(cell_html) + "</tr>")
        rows.append("<tbody>" + "\n".join(body_rows) + "</tbody>")
        return '<table class="bordered">\n' + "\n".join(rows) + "\n</table>"

    def picture_html(self, block: Dict[str, Any], page: Page, platform: str) -> str:
        file: str = self.source.page_file_label(page)
        scene_id: str = block["scene"]
        line: int = block["line"]
        alt: str = html.escape(fill_machine(block["alt"], platform))
        if scene_id not in page.scene_ids:
            self.problems.fail(file, line, "{{picture:" + scene_id + "}} is not one of this page's outline sceneIds")
        scene: Optional[Dict[str, Any]] = self.registries.scenes.get(scene_id)
        if scene is None:
            self.problems.fail(file, line, "{{picture:" + scene_id + "}}: no such scene in help/scenes.json")
            return ""
        self.registries.used["scene"].add(scene_id)
        if scene.get("page") != page.id:
            self.problems.fail(file, line, "scene " + scene_id + " belongs to page " + str(scene.get("page")) + " in help/scenes.json")
        if self.form == "windows":
            return self.windows_picture_html(scene_id, scene, alt, file, line)
        pictures_dir: Path = self.source.help_dir / "pictures"
        light: Path = pictures_dir / (scene_id + "-light.webp")
        dark: Path = pictures_dir / (scene_id + "-dark.webp")
        if scene.get("awaiting_capture") is not True:
            if not light.exists() or not dark.exists():
                self.problems.fail(file, line, "scene " + scene_id + " is not awaiting capture, but its two pictures are not both in help/pictures/")
            else:
                self.pictures_used.add(light.name)
                self.pictures_used.add(dark.name)
                width, height = webp_size(light)
                return self.figure_html(light.name, dark.name, alt, width, height)
        self.placeholders.append(scene_id)
        shows: str = str(scene.get("shows", ""))
        labels: List[str] = []
        for label in scene.get("labels", []):
            labels.append("<li>" + html.escape(str(label)) + "</li>")
        parts: List[str] = [
            '<figure class="placeholder" aria-label="' + alt + '">',
            '<div class="placeholder-box">',
            '<p class="placeholder-heading">' + html.escape(self.source.interface["placeholderHeading"]) + ": <code>" + html.escape(scene_id) + "</code></p>",
        ]
        if shows.strip() == "":
            self.problems.warn(file, line, "scene " + scene_id + " has no `shows` yet: its placeholder shows the scene id only")
        else:
            parts.append('<p class="placeholder-shows">' + html.escape(shows) + "</p>")
        if len(labels) > 0:
            parts.append('<ul class="placeholder-labels">' + "".join(labels) + "</ul>")
        parts.append("</div>")
        parts.append("</figure>")
        return "\n".join(parts)

    def windows_picture_html(self, scene_id: str, scene: Dict[str, Any], alt: str, file: str, line: int) -> str:
        """Windows' own picture of the scene, or nothing at all: a page whose
        Windows picture is not ready shows no picture and no placeholder, and
        never the Mac's (Russell, 2026-11-13, #886)."""
        if scene.get("windows") is not True:
            return ""
        folder: Path = self.source.help_dir / "pictures" / WINDOWS_PICTURES
        light: Path = folder / (scene_id + "-light.webp")
        dark: Path = folder / (scene_id + "-dark.webp")
        if not light.exists() or not dark.exists():
            self.problems.fail(file, line, "scene " + scene_id + " says its Windows pictures are ready, but the two are not both in help/pictures/" + WINDOWS_PICTURES + "/")
            return ""
        self.pictures_used.add(light.name)
        self.pictures_used.add(dark.name)
        width, height = webp_size(light)
        return self.figure_html(light.name, dark.name, alt, width, height)

    def figure_html(self, light_name: str, dark_name: str, alt: str, width: int, height: int) -> str:
        return (
            "<figure>\n<picture>\n"
            '<source media="(prefers-color-scheme: dark)" srcset="' + self.prefix + "pictures/" + dark_name + '">\n'
            '<img src="' + self.prefix + "pictures/" + light_name + '" alt="' + alt + '" width="'
            + str(width // 2) + '" height="' + str(height // 2) + '">\n'
            "</picture>\n</figure>"
        )

    # MARK: whole pages

    def head(self, title: str, keywords: List[str], description: str, indexed: bool) -> str:
        robots: str = "index, anchors" if indexed else "anchors"
        lines: List[str] = [
            "<!DOCTYPE html>",
            '<html lang="' + LANGUAGE_TAG + '">',
            "<head>",
            '<meta charset="utf-8">',
            "<title>" + html.escape(title) + "</title>",
            '<meta name="keywords" content="' + html.escape(", ".join(keywords)) + '">',
            '<meta name="description" content="' + html.escape(description) + '">',
            '<meta name="robots" content="' + robots + '">',
            '<meta name="color-scheme" content="light dark">',
            '<meta name="viewport" content="width=device-width, initial-scale=1">',
            '<link rel="stylesheet" href="' + self.prefix + 'assets/tokens.css">',
            '<link rel="stylesheet" href="' + self.prefix + 'assets/help.css">',
        ]
        if self.other_set_ids is not None:
            lines.append('<link rel="stylesheet" href="' + self.prefix + "assets/" + SWITCH_STYLESHEET + '">')
        lines.append("</head>")
        return "\n".join(lines)

    def platform_switch(self, file_name: str) -> str:
        """The website's Mac and PC switch (#840): two words, the one being
        read marked and the other a plain link to the same page in the other
        platform's set, or to that set's contents when it has no such page.
        A link, so it works with scripts turned off."""
        if self.other_set_ids is None:
            return ""
        reading_windows: bool = self.form == "windows"
        target: str = file_name
        if file_name != CONTENTS_FILE and file_name[: -len(".html")] not in self.other_set_ids:
            target = CONTENTS_FILE
        other_href: str = ("../" if reading_windows else PC_FOLDER + "/") + target
        mac_word: str = html.escape(SWITCH_WORDS["mac"])
        windows_word: str = html.escape(SWITCH_WORDS["windows"])
        if reading_windows:
            words: str = '<a href="' + html.escape(other_href) + '">' + mac_word + '</a> <span aria-current="true">' + windows_word + "</span>"
        else:
            words = '<span aria-current="true">' + mac_word + '</span> <a href="' + html.escape(other_href) + '">' + windows_word + "</a>"
        return (
            '<nav class="platform-switch" aria-label="' + html.escape(self.source.interface["platformSwitchLabel"]) + '">'
            + words + "</nav>"
        )

    def top_bar(self, file_name: str = CONTENTS_FILE) -> str:
        parts: List[str] = ['<header class="top">', '<a class="home" href="' + CONTENTS_FILE + '">' + html.escape(BOOK_TITLE) + "</a>"]
        switch: str = self.platform_switch(file_name)
        if switch != "":
            parts.append(switch)
        if self.is_web:
            parts.append(
                '<form class="search" role="search" action="' + CONTENTS_FILE + '" method="get">'
                '<label for="help-search">' + html.escape(self.source.interface["searchLabel"]) + "</label>"
                '<input type="search" id="help-search" name="q">'
                '<button type="submit">' + html.escape(self.source.interface["searchButton"]) + "</button>"
                "</form>"
            )
        parts.append("</header>")
        return "\n".join(parts)

    def tail(self, contents: bool = False) -> str:
        # Only the contents page searches: the web pages' form and the Windows
        # window's search box both send ?q= there.
        if self.form in ("web", "windows") and contents:
            return (
                '<script src="assets/search-index.js"></script>\n'
                '<script src="assets/search.js"></script>\n</body>\n</html>\n'
            )
        return "</body>\n</html>\n"

    def page_has_windows(self, page: Page) -> bool:
        for block in walk_blocks(page.blocks):
            if block["kind"] == "platform" and block["platform"] == "windows":
                return True
        return False

    def facts_checked_html(self, page: Page) -> str:
        """The date a page's facts were checked, and the page they were checked
        against, printed at the foot of the page (ruled on #839 for the GitHub
        education page: "with the date checked printed on the page", linking
        GitHub's page as the authority). The words are interface-words.json's."""
        date: str = str(page.fields.get("factsChecked", "")).strip()
        if date == "":
            return ""
        authority: str = str(page.fields.get("authority", "")).strip()
        date_html: str = '<time datetime="' + html.escape(date) + '">' + html.escape(date) + "</time>"
        if authority == "":
            sentence: str = html.escape(self.source.interface["factsChecked"]).replace("{date}", date_html)
        else:
            shown: str = re.sub(r"^https://", "", authority).rstrip("/")
            link: str = '<a href="' + html.escape(authority) + '">' + html.escape(shown) + "</a>"
            sentence = html.escape(self.source.interface["factsCheckedAgainst"]).replace("{date}", date_html).replace("{authority}", link)
        return '<p class="facts-checked">' + sentence + "</p>"

    def render_page(self, page: Page) -> str:
        self.scan_web(self.head(page.title, page.keywords, self.description(page), page.indexed), page, 1)
        # Every page's question is in the web search index, so it is checked on every page.
        self.scan_web(html.escape(page.question), page, 1)
        parts: List[str] = [
            self.head(page.title, page.keywords, self.description(page), page.indexed),
            "<body>",
            '<a name="' + html.escape(page.id) + '"></a>',
            self.top_bar(page.id + ".html"),
            "<main>",
            "<h1>" + html.escape(page.title) + "</h1>",
        ]
        if page.is_stub:
            parts.append('<p class="question">' + html.escape(page.question) + "</p>")
            parts.append('<div class="being-written" role="note"><p>' + html.escape(self.source.interface["stubSentence"]) + "</p></div>")
        else:
            parts.append(self.blocks(page.blocks, page, self.words_platform(page), self.page_has_windows(page)))
            facts_line: str = self.facts_checked_html(page)
            if facts_line != "":
                self.scan_web(facts_line, page, 1)
                parts.append(facts_line)
        parts.append("</main>")
        return "\n".join(parts) + "\n" + self.tail()

    def render_all(self) -> None:
        """Renders every included page and the contents once, keeping the
        HTML; rendering is also what checks every token and link."""
        self.pages_html: Dict[str, str] = {}
        for page in self.source.pages:
            if page.id in self.included_ids:
                self.pages_html[page.id] = self.render_page(page)
        self.contents_html: str = self.render_contents()

    def render_contents(self) -> str:
        """The table of contents: section titles and page titles only. The
        sections' purposes are the planner's words, not Help prose (decision
        5); an introduction appears once help/pages/index.md is written."""
        parts: List[str] = [
            self.head(BOOK_TITLE, [], "", False),
            "<body>",
            '<a name="' + CONTENTS_ANCHOR + '"></a>',
            self.top_bar(),
            "<main>",
            "<h1>" + html.escape(BOOK_TITLE) + "</h1>",
        ]
        if self.form in ("web", "windows"):
            parts.append('<section id="help-results" aria-live="polite" hidden></section>')
        if self.source.intro is not None:
            intro = self.source.intro
            parts.append(self.blocks(intro.blocks, intro, "windows" if self.form == "windows" else "mac", False))
        for section in self.source.outline.get("sections", []):
            items: List[str] = []
            for entry in section.get("pages", []):
                page_id: str = str(entry.get("id", ""))
                if page_id not in self.included_ids:
                    continue
                items.append('<li><a href="' + html.escape(page_id) + '.html">' + html.escape(str(entry.get("title", ""))) + "</a></li>")
            if len(items) == 0:
                continue
            parts.append('<section class="contents-section">')
            parts.append("<h2>" + html.escape(str(section.get("title", ""))) + "</h2>")
            parts.append("<ul>\n" + "\n".join(items) + "\n</ul>")
            parts.append("</section>")
        parts.append("</main>")
        contents_html: str = "\n".join(parts) + "\n" + self.tail(contents=True)
        # The contents page: its section and page titles (the introduction's
        # blocks were scanned as they rendered).
        listing_start: int = contents_html.find('<section class="contents-section">')
        if listing_start >= 0:
            outline_page = Page({"id": "contents", "title": BOOK_TITLE}, {})
            self.scan_web(contents_html[listing_start:], outline_page, None)
        return contents_html
