#!/usr/bin/env python3
"""
GeoGebra's and PhET's own frames, pasted into a page as HTML (#1207, #1205).

geogebra.org and phet.colorado.edu each offer an `<iframe>` for other
websites. GeoGebra's loads advertising into every student's browser, and
PhET's reports to PhET and Google. A class site shows both from its own copy
already, for a page's ```geogebra and ```phet blocks, so the build puts that
block in the pasted frame's place (Russell's rulings of 2026-12-26).

It does so in the BUILD's copy of the page, before any pass reads the page's
blocks: from there a pasted frame IS a block, and geogebra.py and phet.py do
everything else (the copy fetched once and kept, the credit line, the Problems
tab, the stop). The teacher's own file is never changed.

A frame from any other website is the teacher's choice and is left alone.

Every rule a case can pin is in contracts/shared-rules.json -> pastedFrames,
and scripts/test_pasted_frames.py runs them. The reasons are in
documentation/05-build-pipeline.md -> "Pasted GeoGebra and PhET frames".
"""

import html
import re
import urllib.parse
from pathlib import Path

import contracts
import figures
import geogebra
import markdown_code
import phet

# The opening tag, a `>` inside a quoted value included, and its closing tag
# when it has one.
_FRAME = re.compile(
    r"<iframe\b(?P<attributes>(?:[^>\"']|\"[^\"]*\"|'[^']*')*)>"
    r"(?:(?:(?!<iframe\b).)*?</iframe\s*>)?",
    re.IGNORECASE | re.DOTALL)
_ATTRIBUTE = re.compile(r"([^\s=>\"'/]+)(?:\s*=\s*(\"[^\"]*\"|'[^']*'|[^\s>\"']+))?")
_HTML_COMMENT = re.compile(r"<!--.*?-->", re.DOTALL)
_FRONTMATTER = re.compile(r"\A\s*---[ \t]*\n.*?^-{3,}[ \t]*$", re.DOTALL | re.MULTILINE)
# What a line sits in: its callout markers, its indent, a list item's marker.
_CONTAINERS = re.compile(r"(?P<quote>(?:[ \t]{0,3}>[ \t]?)*)(?P<indent>[ \t]*)"
                         r"(?P<marker>(?:(?:[-*+]|[0-9]{1,9}[.)])[ \t]+)?)")
_PHET_LANGUAGE = re.compile(r"_([A-Za-z]{2,3}(?:_[A-Za-z]{2})?)\.html$")


def rules(*keys):
    return contracts.section("shared-rules", "pastedFrames", *keys)


# ---- Reading a frame -------------------------------------------------------------

def _attributes_of(text: str) -> dict:
    found = {}
    for match in _ATTRIBUTE.finditer(text):
        value = match.group(2) or ""
        if value[:1] in ("\"", "'"):
            value = value[1:-1]
        found.setdefault(match.group(1).lower(), " ".join(html.unescape(value).split()))
    return found


def provider_of(address: str):
    """`geogebra` or `phet` for an address on that provider's host or a host
    under it, else None (pastedFrames.providers)."""
    try:
        host = (urllib.parse.urlsplit(address).hostname or "").lower()
    except ValueError:
        return None
    for provider, provider_host in rules("providers").items():
        if host == provider_host or host.endswith("." + provider_host):
            return provider
    return None


def _geogebra_lines(address: str, title: str) -> list:
    parts = urllib.parse.urlsplit(address)
    material = geogebra.material_id_of("www.geogebra.org" + parts.path)
    lines = [f"material_id: {material or address}"]
    if title:
        lines.append(f"alt: {title}")
    if "/stb/true" in parts.path:
        lines.append("toolbar: true")
    if "/ai/true" in parts.path:
        lines.append("algebra: true")
    return lines


def _phet_lines(address: str, title: str) -> list:
    parts = urllib.parse.urlsplit(address)
    simulation = phet.sim_name_of("phet.colorado.edu" + parts.path)
    lines = [f"sim: {simulation or address}"]
    if title:
        lines.append(f"alt: {title}")
    asked = urllib.parse.parse_qs(parts.query)
    in_the_name = _PHET_LANGUAGE.search(parts.path)
    language = (asked.get("locale") or [in_the_name.group(1) if in_the_name else ""])[0]
    # "_all.html" is every language, not a language called "all".
    if language.lower() != "all" and phet.locale_tag(language):
        lines.append(f"locale: {phet.locale_tag(language)}")
    screens = (asked.get("screens") or [""])[0]
    if phet.screens_of(screens):
        lines.append(f"screens: {screens}")
    return lines


def block_for(attributes: str):
    """{"language", "body"} of the block that takes a frame's place, or None
    for a frame that is not GeoGebra's or PhET's."""
    said = _attributes_of(attributes)
    address = said.get("src") or ""
    if address.startswith("//"):
        address = "https:" + address
    provider = provider_of(address)
    if provider is None:
        return None
    title = said.get("title") or ""
    lines = _geogebra_lines(address, title) if provider == "geogebra" else _phet_lines(address, title)
    return {"language": provider, "body": "\n".join(lines)}


def frames_on_page(text: str) -> list:
    """The GeoGebra and PhET frames a page shows, in order: [{"start", "end",
    "line" (from 1), "language", "body", "key"}]. One in code, in a %% note,
    in an HTML comment or in the page's settings is not a frame."""
    if "<iframe" not in text.lower():
        return []
    left_out = ranges_left_out(text)
    found = []
    for match in _FRAME.finditer(text):
        if _is_inside(left_out, match.start()):
            continue
        block = block_for(match.group("attributes"))
        if block is not None:
            found.append({"start": match.start(), "end": match.end(),
                          "line": text.count("\n", 0, match.start()) + 1,
                          "key": figures.key_of(block["body"]), **block})
    return found


def ranges_left_out(text: str) -> list:
    """Where nothing a page holds is shown as itself: code, a %% note, an
    HTML comment, the page's settings. Read by models.py too (#691)."""
    left_out = markdown_code.not_a_link_ranges(text)
    settings = _FRONTMATTER.match(text)
    if settings is not None:
        left_out = left_out + [settings.span()]
    comments = []
    for comment in _HTML_COMMENT.finditer(text):
        if not _is_inside(left_out, comment.start()):
            comments.append(comment.span())
    return left_out + comments


def _is_inside(ranges: list, position: int) -> bool:
    return any(start <= position < end for start, end in ranges)


def lines_in_the_teachers_page(source) -> dict:
    """{a block's key: the line its frame is on in the teacher's own file},
    so a problem names a line the teacher can find."""
    lines = {}
    for frame in frames_on_page(source or ""):
        lines.setdefault(frame["key"], frame["line"])
    return lines


# ---- Putting the block in its place ----------------------------------------------

def _start_of_its_html(text: str, line_start: int) -> str | None:
    """The first line of the run of HTML lines the frame's line continues
    (a <div> above it), or None when it continues none."""
    first = None
    position = line_start
    while position > 0:
        above_start = text.rfind("\n", 0, position - 1) + 1
        above = text[above_start:position - 1]
        if not above[_CONTAINERS.match(above).end("quote"):].strip():
            break
        first = above
        position = above_start
    if first is not None and first[_CONTAINERS.match(first).end():].startswith("<"):
        return first
    return None


def _with_the_block(text: str, frame: dict, prefix: str | None) -> str:
    """`text` with the frame's block in its place, the block's lines starting
    with `prefix`, or with what the frame's own line sits in when None."""
    line_start = text.rfind("\n", 0, frame["start"]) + 1
    line_end = text.find("\n", frame["end"])
    if line_end < 0:
        line_end = len(text)
    before = text[line_start:frame["start"]]
    after = text[frame["end"]:line_end].strip()
    rest = text[line_end:]
    containers = _CONTAINERS.match(before)
    fence = [f"```{frame['language']}", *frame["body"].split("\n"), "```"]
    opens_an_item = False
    if prefix is None:
        html_starts = _start_of_its_html(text, line_start)
        if html_starts is not None:
            # In an HTML block the indent is the HTML's own: kept, it would
            # make the block, and the lines after it, indented code.
            around = _CONTAINERS.match(html_starts)
            prefix = around.group("quote") + around.group("indent") + " " * len(around.group("marker"))
            rest = _without_the_htmls_indent(rest, prefix)
        else:
            prefix = containers.group(0)[:containers.start("marker")] + " " * len(containers.group("marker"))
            opens_an_item = bool(containers.group("marker")) and containers.end() == len(before)
    empty = prefix.rstrip()
    lines = []
    if opens_an_item:
        lines.append(before + fence[0])
    else:
        if before[containers.end():].strip():
            lines.append(before.rstrip())
        lines.append(empty)
        lines.append(prefix + fence[0])
    for line in fence[1:]:
        lines.append(prefix + line)
    lines.append(empty)
    if after:
        lines.append(prefix + after)
    return text[:line_start] + "\n".join(lines) + rest


def _without_the_htmls_indent(rest: str, prefix: str) -> str:
    """The HTML lines after the frame, to the next empty line, starting where
    the HTML block itself starts."""
    lines = rest.split("\n")
    for index in range(1, len(lines)):
        words = lines[index][_CONTAINERS.match(lines[index]).end("quote"):].strip()
        if not words:
            break
        lines[index] = prefix + words
    return "\n".join(lines)


def _blocks_the_site_shows(text: str, frame: dict) -> int:
    count = 0
    for block in markdown_code.fenced_blocks_the_site_shows(text):
        if (block["lang"] == frame["language"] and not block["nested"]
                and figures.key_of(block["body"]) == frame["key"]):
            count += 1
    return count


def without_pasted_frames(text: str) -> tuple:
    """(the page with every GeoGebra and PhET frame replaced by its block, how
    many were replaced)."""
    frames = frames_on_page(text)
    return with_blocks_in_place(text, frames), len(frames)


def with_blocks_in_place(text: str, frames: list) -> str:
    """`text` with each of `frames` ({"start", "end", "language", "body",
    "key"}, in the page's order) replaced by its block. A model named by an
    embed is put in place by this too (models.py, #691)."""
    # Last first, so the places of those before it still hold.
    for frame in reversed(frames):
        shown = _blocks_the_site_shows(text, frame)
        changed = _with_the_block(text, frame, None)
        if _blocks_the_site_shows(changed, frame) <= shown:
            # Its own indent would leave the block as plain code.
            line_start = text.rfind("\n", 0, frame["start"]) + 1
            changed = _with_the_block(text, frame, _CONTAINERS.match(text, line_start).group("quote"))
        text = changed
    return text


def replace_in_the_builds_copy(content_root, skip=None, printer=print) -> int:
    """Every page of the build's copy (never the teacher's folder), outside
    any folder `skip(first part of its path)` leaves out. Answers how many
    frames were replaced."""
    root = Path(content_root)
    replaced = 0
    for page in sorted(root.rglob("*.md")):
        parts = page.relative_to(root).parts
        if skip is not None and skip(parts[0]):
            continue
        try:
            text = page.read_text(encoding="utf-8")
        except (OSError, UnicodeDecodeError):
            continue
        changed, count = without_pasted_frames(text)
        if count:
            page.write_text(changed, encoding="utf-8")
            replaced += count
    if replaced:
        printer(f"📐 {replaced} frame{'s' if replaced != 1 else ''} pasted from geogebra.org or "
                "phet.colorado.edu: shown from the class website's own copy instead.")
    return replaced
