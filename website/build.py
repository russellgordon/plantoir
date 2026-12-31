#!/usr/bin/env python3
"""Build plantoir.app from the sources in this folder.

The finished site is written to ``site/`` at the top of the repository, which
is what Netlify deploys. Nothing here is served: page sources, the layout and
the screenshot harness stay outside the deployed folder.

Usage::

    python3 website/build.py             # write site/
    python3 website/build.py --check     # report problems, write nothing
    python3 website/build.py --serve     # preview locally; rebuild on refresh
    python3 website/build.py --deploy    # build, then deploy to plantoir.app

Deploying is deliberately a separate, explicit flag: the Netlify site is not
connected to GitHub, so plantoir.app changes ONLY when --deploy (or
website/netlify_deploy.py directly) is run. Build, look at site/ locally,
deploy when it is right.

A page is one file in ``website/pages/``: a short front matter block, then the
body as HTML. Everything shared -- masthead, navigation, footer, the head tags
-- lives in ``website/layout/base.html`` so it cannot drift between pages.

Screenshots are referenced by name rather than by path::

    {{shot:courses}}

which expands to a <picture> that serves the dark-appearance capture to a
visitor whose computer is set to dark, and the light one otherwise. The alt
text and caption come from ``website/shots.json``; the image dimensions are
read from the PNG itself so the page reserves the right space before the image
arrives. A named shot with no file yet builds as a labelled placeholder and a
warning, so the site can be built before the captures are taken.
"""

from __future__ import annotations

import argparse
import http.server
import json
import re
import shutil

import mirror
import update_feeds
import windows_feed
import struct
import subprocess
import sys
from pathlib import Path

if sys.stdout.encoding and sys.stdout.encoding.lower() != "utf-8":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

WEBSITE = Path(__file__).resolve().parent
REPO = WEBSITE.parent
OUTPUT = REPO / "site"
IMAGE_DIR = OUTPUT / "img"
SUPPORT = REPO / "support"


# ---------- Numbers the site states, counted rather than typed ----------

NUMBER_WORDS = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"]


def number_in_words(count: int) -> str:
    """One to nine in words, the rest in digits, the way the site writes them."""
    if 0 <= count < len(NUMBER_WORDS):
        return NUMBER_WORDS[count]
    return f"{count:,}"


def about(count: int) -> str:
    """A count the page introduces with "about": the nearest hundred, with a
    thousands comma. 1,892 reads "1,900"."""
    rounded = int(round(count / 100.0)) * 100
    return f"{rounded:,}"


def site_counts(support: Path = SUPPORT) -> dict:
    """The numbers the pages quote, counted from `support/` at every build.

    A ready-made course is a payload folder with a `manifest.json`; it is
    Ontario's unless its manifest names another `jurisdiction` (MCMPR11, the
    British Columbia course, says "BC"). Every other code in Ontario's
    catalogue gets a starting outline instead, so that count is the catalogue
    less the Ontario payloads — written as "about" a round number, because the
    catalogue changes and a page that said 1,892 would be wrong by next year.

    These used to be typed into the pages ("39 Ontario codes"), and the typed
    number was wrong the day it was written: one of the 39 is not Ontario's.
    `--check` now refuses a typed count (see `typed_count_problems`).
    """
    ontario_payloads: set[str] = set()
    other_payloads: dict[str, int] = {}
    for manifest_path in sorted((support / "example_content").glob("*/manifest.json")):
        manifest = read_json(manifest_path)
        jurisdiction = str(manifest.get("jurisdiction", "ON")).upper()
        if jurisdiction == "ON":
            ontario_payloads.add(manifest_path.parent.name)
        else:
            other_payloads[jurisdiction] = other_payloads.get(jurisdiction, 0) + 1

    catalogue = read_json(support / "ontario_secondary_courses.json")
    outline_codes = 0
    for code in catalogue:
        if code not in ontario_payloads:
            outline_codes += 1

    british_columbia = other_payloads.get("BC", 0)
    other_sentence = ""
    if british_columbia == 1:
        other_sentence = ", and one British Columbia course"
    elif british_columbia > 1:
        other_sentence = f", and {number_in_words(british_columbia)} British Columbia courses"

    return {
        "ready_made_ontario": str(len(ontario_payloads)),
        "ready_made_bc": str(british_columbia),
        "ready_made_other_sentence": other_sentence,
        "skeleton_codes": about(outline_codes),
        "skeleton_codes_exact": str(outline_codes),
    }


# ---------- Reading the sources ----------

def read_json(path: Path) -> dict:
    with path.open(encoding="utf-8") as handle:
        return json.load(handle)


def split_front_matter(text: str) -> tuple[dict, str]:
    """Separate a page's leading `---` block from its body."""
    if not text.startswith("---\n"):
        raise ValueError("a page must begin with a --- front matter block")
    end = text.find("\n---\n", 4)
    if end == -1:
        raise ValueError("the front matter block is never closed with ---")
    header = text[4:end]
    body = text[end + 5:]

    fields: dict = {}
    for line in header.splitlines():
        stripped = line.strip()
        if not stripped or stripped.startswith("#"):
            continue
        if ":" not in stripped:
            raise ValueError(f"front matter line is not `key: value`: {line}")
        key, value = stripped.split(":", 1)
        fields[key.strip()] = value.strip()
    return fields, body


def load_pages() -> list[dict]:
    pages: list[dict] = []
    for path in sorted((WEBSITE / "pages").glob("*.html")):
        source = path.read_text(encoding="utf-8")
        fields, body = split_front_matter(source)
        missing = []
        for required in ("title", "description", "nav_label"):
            if required not in fields:
                missing.append(required)
        if missing:
            raise ValueError(f"{path.name} is missing front matter: {', '.join(missing)}")
        fields["slug"] = path.stem
        fields["body"] = body
        # The line the body starts on, so a problem can name the source line.
        fields["body_line"] = source.count("\n", 0, len(source) - len(body)) + 1
        pages.append(fields)
    return pages


# ---------- Images ----------

def png_size(path: Path) -> tuple[int, int]:
    """Width and height of a PNG, read from its header."""
    with path.open("rb") as handle:
        header = handle.read(24)
    if len(header) < 24 or header[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"{path} is not a PNG")
    width, height = struct.unpack(">II", header[16:24])
    return width, height


def picture_element(shot: dict, problems: list[str], modifier: str, up: str) -> str:
    """The <picture> for one screenshot, or a placeholder when it is missing."""
    identifier = shot["id"]

    # A STATIC shot is one image that does not follow the visitor's colour
    # scheme, because the colours in it are the subject. A figure showing what
    # three different courses look like, or that a built site does both light
    # and dark, would be arguing against itself if it changed to match the
    # reader's own setting.
    if shot.get("static"):
        return static_element(shot, problems, modifier, up)

    light = IMAGE_DIR / f"{identifier}-light.png"
    dark = IMAGE_DIR / f"{identifier}-dark.png"
    win_light = IMAGE_DIR / f"{identifier}-windows-light.png"
    win_dark = IMAGE_DIR / f"{identifier}-windows-dark.png"

    classes = ["shot"]
    if shot.get("capture", {}).get("kind") == "composite":
        classes.append("shot-composite")
    if modifier:
        classes.append(f"shot-{modifier}")
    classes_html = " ".join(classes)

    caption = shot.get("caption", "")
    caption_html = ""
    if caption:
        caption_html = f"\n    <figcaption>{caption}</figcaption>"

    if not light.exists() or not dark.exists():
        if shot.get("awaiting_capture"):
            # A shot written into the pages before the app it photographs has
            # been released (website/README.md, "Regenerating every image").
            # It renders as NOTHING rather than a "pending" box, so the site
            # stays deployable meanwhile; `awaiting_capture_notes` lists it
            # on every build, and the capture removes the flag.
            return ""
        problems.append(f"screenshot '{identifier}' has not been captured yet")
        return (
            f'<figure class="{classes_html}">\n'
            f'    <div class="shot-missing">Screenshot pending: {identifier}</div>'
            f'{caption_html}\n'
            f'</figure>'
        )

    width, height = png_size(light)
    display_width = width // 2
    display_height = height // 2

    # `windows: false` says Windows has no such scene yet, so a Windows
    # visitor sees the Mac picture — with the alt text and caption that were
    # written for it. Only the image is swapped on Windows, never the words,
    # so an older Windows capture left on disk would sit under a caption about
    # a different picture (website-B review M1: courses and new-course).
    has_windows = shot.get("windows") is not False and win_light.exists() and win_dark.exists()
    win_prefix = f"{identifier}-windows-" if has_windows else ""

    sources: list[str] = []
    for scheme in ("dark", "light"):
        path = dark if scheme == "dark" else light
        query = ' media="(prefers-color-scheme: dark)"' if scheme == "dark" else ""

        if path.with_suffix(".webp").exists():
            win_webp_attr = ""
            if has_windows and (IMAGE_DIR / f"{win_prefix}{scheme}.webp").exists():
                win_webp_attr = f' data-win-srcset="{up}img/{win_prefix}{scheme}.webp"'
            sources.append(
                f'      <source srcset="{up}img/{identifier}-{scheme}.webp"{win_webp_attr} '
                f'type="image/webp"{query}>'
            )

        if scheme == "dark":
            win_png_attr = ""
            if has_windows:
                win_png_attr = f' data-win-srcset="{up}img/{win_prefix}dark.png"'
            sources.append(
                f'      <source srcset="{up}img/{identifier}-dark.png"{win_png_attr}{query}>'
            )

    joined = "\n".join(sources)
    win_src_attr = f' data-win-src="{up}img/{win_prefix}light.png"' if has_windows else ""
    # `windowsAlt` in shots.json: the alt text for the Windows picture, where
    # the shared one names something only the Mac picture shows (schedule's
    # macOS notification). base.html swaps it exactly as it swaps the image,
    # so a Mac visitor's words never change.
    if has_windows and shot.get("windowsAlt"):
        win_src_attr += f' data-win-alt="{shot["windowsAlt"]}"'

    return (
        f'<figure class="{classes_html}">\n'
        f'    <picture>\n'
        f'{joined}\n'
        f'      <img src="{up}img/{identifier}-light.png"{win_src_attr} alt="{shot["alt"]}"\n'
        f'           width="{display_width}" height="{display_height}" loading="lazy" decoding="async">\n'
        f'    </picture>{caption_html}\n'
        f'</figure>'
    )


# ---------- Assembling ----------

def awaiting_capture_notes(shots: dict) -> list[str]:
    """The shots the pages name that are still waiting for their capture."""
    notes: list[str] = []
    for identifier, shot in shots.items():
        if not shot.get("awaiting_capture"):
            continue
        light = IMAGE_DIR / f"{identifier}-light.png"
        dark = IMAGE_DIR / f"{identifier}-dark.png"
        if light.exists() and dark.exists():
            notes.append(f"'{identifier}' is captured but still marked awaiting_capture in shots.json — remove the flag")
        else:
            issue = waiting_on_issue(shot)
            owner = f", waiting on {issue}" if issue else ""
            if shot.get("capture", {}).get("kind") == "owed":
                # A picture place with no scene written for it yet: there is
                # no capture.py command to name.
                notes.append(f"'{identifier}' is not captured yet, so its page shows no picture there{owner} "
                             "(no capture scene is written for it yet: website/notes/v2-TO-ADD-AT-THE-CUT.md)")
                continue
            scene = shot.get("capture", {}).get("scene", identifier)
            # The print set and the Code and Quizzes pages' figures are taken
            # by flags of their own (previews, not app scenes); every other
            # scene by --only.
            command = f"--{scene}" if scene in ("print-set", "code", "quizzes") else f"--only {scene}"
            notes.append(f"'{identifier}' is not captured yet, so its page shows no picture there{owner} "
                         f"(capture.py {command})")
    return notes


def static_element(shot: dict, problems: list[str], modifier: str, up: str) -> str:
    """One image, served to everybody, whatever their colour scheme — or,
    for a static shot marked `"dark": true` in shots.json, the same figure
    taken in Dark Mode (`<id>-dark.png`/`.webp`) for a page in dark mode,
    with `<id>.png` kept as the light one so its name never changes
    (`colour-schemes`, Russell 2026-10-04: "It needs a dark mode version").
    A Windows visitor gets `<id>-windows.png`, and `<id>-windows-dark.png`
    for a page in dark mode whenever it exists (#380)."""
    identifier = shot["id"]
    source = IMAGE_DIR / f"{identifier}.png"
    win_source = IMAGE_DIR / f"{identifier}-windows.png"
    has_windows = shot.get("windows") is not False and win_source.exists()

    classes = "shot shot-static"
    if modifier:
        classes = f"shot shot-static shot-{modifier}"

    caption = shot.get("caption", "")
    caption_html = f"\n    <figcaption>{caption}</figcaption>" if caption else ""

    if not source.exists():
        problems.append(f"screenshot '{identifier}' has not been captured yet")
        return (
            f'<figure class="{classes}">\n'
            f'    <div class="shot-missing">Screenshot pending: {identifier}</div>'
            f'{caption_html}\n'
            f'</figure>'
        )

    width, height = png_size(source)
    webp = source.with_suffix(".webp")
    win_webp = IMAGE_DIR / f"{identifier}-windows.webp"

    webp_source = ""
    win_webp_attr = f' data-win-srcset="{up}img/{identifier}-windows.webp"' if (has_windows and win_webp.exists()) else ""
    # A Dark Mode version of a static figure (colour-schemes, Russell
    # 2026-10-04). The mac's is `<id>-dark.png`, offered when shots.json says
    # `"dark": true` (the mac's website branch adds that, with its picture);
    # Windows' is `<id>-windows-dark.png`, offered to a Windows visitor in dark
    # mode whenever it exists. `<id>.png` and `<id>-windows.png` stay the light
    # ones, so neither name ever changes. Until the mac's dark picture lands,
    # a dark page's Mac visitor is given the light figure, as before.
    mac_dark = shot.get("dark") and (IMAGE_DIR / f"{identifier}-dark.png").exists() \
        and (IMAGE_DIR / f"{identifier}-dark.webp").exists()
    if shot.get("dark") and not mac_dark:
        problems.append(f"screenshot '{identifier}' is marked dark in shots.json but {identifier}-dark.png "
                        f"or .webp is missing (capture.py --colour-figures)")
    win_dark = has_windows and (IMAGE_DIR / f"{identifier}-windows-dark.png").exists() \
        and (IMAGE_DIR / f"{identifier}-windows-dark.webp").exists()
    if mac_dark or win_dark:
        dark_stem = f"{identifier}-dark" if mac_dark else identifier
        if win_dark:
            win_dark_webp = f' data-win-srcset="{up}img/{identifier}-windows-dark.webp"'
            win_dark_png = f' data-win-srcset="{up}img/{identifier}-windows-dark.png"'
        else:
            win_dark_webp = win_webp_attr
            win_dark_png = f' data-win-srcset="{up}img/{identifier}-windows.png"' if has_windows else ""
        dark_query = ' media="(prefers-color-scheme: dark)"'
        webp_source += (f'      <source srcset="{up}img/{dark_stem}.webp"{win_dark_webp} '
                        f'type="image/webp"{dark_query}>\n')
        webp_source += f'      <source srcset="{up}img/{dark_stem}.png"{win_dark_png}{dark_query}>\n'
    if webp.exists():
        webp_source += f'      <source srcset="{up}img/{identifier}.webp"{win_webp_attr} type="image/webp">\n'

    win_src_attr = f' data-win-src="{up}img/{identifier}-windows.png"' if has_windows else ""

    return (
        f'<figure class="{classes}">\n'
        f'    <picture>\n'
        f'{webp_source}'
        f'      <img src="{up}img/{identifier}.png"{win_src_attr} alt="{shot["alt"]}"\n'
        f'           width="{width // 2}" height="{height // 2}" loading="lazy" decoding="async">\n'
        f'    </picture>{caption_html}\n'
        f'</figure>'
    )


SHOT_TOKEN = re.compile(r"\{\{shot:([a-z0-9-]+)(?:\|([a-z-]+))?\}\}")


def expand_shots(body: str, shots: dict, problems: list[str], page_name: str, up: str) -> str:
    def replace(match: re.Match) -> str:
        identifier = match.group(1)
        modifier = match.group(2) or ""
        shot = shots.get(identifier)
        if shot is None:
            problems.append(f"{page_name} refers to an unknown screenshot: {identifier}")
            return ""
        return picture_element(shot, problems, modifier, up)

    return SHOT_TOKEN.sub(replace, body)


def demo_links_html(site: dict) -> str:
    """The list of live example class sites, or nothing when they are off.

    The sites are built and deployed by ``website/shots/capture.py`` when the
    screenshots are taken, and their addresses are recorded in site.json. Set
    ``show_links`` to false there and the block disappears from the page --
    which is what to do if the example sites are ever taken down.
    """
    demo = site.get("demo_sites", {})
    if not demo.get("show_links"):
        return ""

    rows: list[str] = []
    for entry in demo.get("sites", []):
        rows.append(
            f'    <li><span class="label">{entry["code"]}</span> '
            f'<a href="{entry["url"]}">{entry["label"]}</a></li>'
        )
    if not rows:
        return ""
    joined = "\n".join(rows)
    return f'<ul class="links">\n{joined}\n  </ul>'


def navigation_html(pages: list[dict], order: list[str], current_slug: str, up: str) -> str:
    links: list[str] = []
    for slug in order:
        page = None
        for candidate in pages:
            if candidate["slug"] == slug:
                page = candidate
        if page is None:
            continue
        href = up if slug == "index" else f"{up}{slug}/"
        if slug == current_slug:
            links.append(
                f'<a href="{href}" aria-current="page">{page["nav_label"]}</a>'
            )
        else:
            links.append(f'<a href="{href}">{page["nav_label"]}</a>')
    return "\n      ".join(links)


def plain_navigation_html(pages: list[dict], order: list[str], up: str) -> str:
    """The footer's copy of the navigation: no current-page marking, since
    the footer is a way out of the page rather than a description of it."""
    links: list[str] = []
    for slug in order:
        for candidate in pages:
            if candidate["slug"] == slug:
                href = up if slug == "index" else f"{up}{slug}/"
                links.append(f'<a href="{href}">{candidate["nav_label"]}</a>')
    return "\n    ".join(links)


# ---------- What a page may and may not say ----------

# A number within this many words of "course" or "code" is a count, and a
# count is computed (`site_counts`), never typed.
TYPED_COUNT_REACH = 4
COUNT_NOUNS = re.compile(r"^(course|courses|code|codes)$", re.IGNORECASE)

# Rule 1 of the repository: what a teacher reads never names the machinery.
# The app enforces it for its own sentences; the site is the same product to
# a teacher, so it is enforced here too. "token" is deliberately NOT on the
# list: Cloudflare asks the teacher for an "API token" by that name, and the
# Deploying page has to call it what the dashboard calls it.
# What runs a student's code is machinery too (#562): the page says Python
# and Swift run on the site, never what carries them there.
MACHINERY = re.compile(
    r"\b(toolchain|scripts?|docker|colima|containers?|launchd|launchagents?|mcp|"
    r"models?|sparkle|appcast|feeds?|pyodide|webassembly|wasm|workers?)\b",
    re.IGNORECASE,
)
# Exact phrases a page needs although they contain a word above. Add a phrase
# here, with the reason, rather than loosening the pattern.
MACHINERY_ALLOWED: list[str] = [
    # A 3D model students turn on a class website (#691): the feature's own
    # name in the app and in Help, never a language model.
    "3D model",
    # The name of the button students press to open one (help/pages/models-3d.md).
    "Open the model",
]


# A phrase that holds a word from Help's banned list and is not a marketing
# tell. It is blanked before the tone patterns run; add a phrase here, with
# the reason, rather than loosening a pattern.
TONE_ALLOWED: list[str] = [
    # The name mathematics teachers use for the line a scatter plot takes
    # (ruling 318.10; help/tone.json exempts the same phrase for Help). It
    # praises nothing.
    "line of best fit",
]


def blank_out(text: str, pattern: str, flags: int = 0) -> str:
    """Replace every match with spaces (newlines kept), so offsets and line
    numbers in what is left still point at the source."""
    def spaces(match: re.Match) -> str:
        return re.sub(r"[^\n]", " ", match.group(0))
    return re.sub(pattern, spaces, text, flags=flags)


def readable_text(body: str) -> str:
    """What a visitor reads: the body without comments, tags, code or
    placeholders — each replaced by spaces so line numbers still hold."""
    text = blank_out(body, r"<!--.*?-->", re.DOTALL)
    text = blank_out(text, r"<code>.*?</code>", re.DOTALL)
    text = blank_out(text, r"\{\{[^}]*\}\}")
    text = blank_out(text, r"<[^>]+>")
    # A year or a school year ("2025–26") is a date, not a count.
    text = blank_out(text, r"\b(?:19|20)\d\d(?:[–-]\d\d)?\b")
    return text


def line_of(text: str, offset: int) -> int:
    return text.count("\n", 0, offset) + 1


def ends_sentence(word: str) -> bool:
    return re.search(r"[.!?]\)?$", word) is not None and not re.fullmatch(r"\d+(\.\d+)+", word)


def typed_count_problems(name: str, body: str, first_line: int = 1) -> list[str]:
    """A digit written near "course" or "code" is a count somebody typed."""
    text = readable_text(body)
    words = list(re.finditer(r"[A-Za-z0-9(][A-Za-z0-9,.'’()-]*", text))
    problems: list[str] = []
    for index, word in enumerate(words):
        token = word.group(0).rstrip(".,")
        if not re.fullmatch(r"\d[\d,]*", token):
            continue
        # Neighbours within reach and within the same sentence: "Windows 10
        # or 11 (64-bit). A few gigabytes … your courses" is not a count.
        neighbours: list[re.Match] = []
        if not ends_sentence(word.group(0)):
            for step in range(1, TYPED_COUNT_REACH + 1):
                if index + step >= len(words):
                    break
                neighbours.append(words[index + step])
                if ends_sentence(words[index + step].group(0)):
                    break
        for step in range(1, TYPED_COUNT_REACH + 1):
            if index - step < 0 or ends_sentence(words[index - step].group(0)):
                break
            neighbours.append(words[index - step])
        for neighbour in neighbours:
            if COUNT_NOUNS.match(neighbour.group(0).rstrip(".,")):
                line = first_line + line_of(text, word.start()) - 1
                problems.append(
                    f"{name}:{line} types a count ({token!r} near {neighbour.group(0)!r}). "
                    "Counts come from support/ — use {{ready_made_ontario}}, "
                    "{{ready_made_other_sentence}} or {{skeleton_codes}} (build.py, site_counts)."
                )
                break
    return problems


def tone_patterns(tone_file: Path | None = None) -> list[tuple[re.Pattern, str]]:
    """Help's banned words and shapes (help/tone.json -> banned): the site is
    held to the same list (#840, ruled 2026-11-13: "the same mechanical check
    for marketing tells")."""
    tone_file = REPO / "help" / "tone.json" if tone_file is None else tone_file
    patterns: list[tuple[re.Pattern, str]] = []
    for entry in read_json(tone_file).get("banned", []):
        patterns.append((re.compile(entry["pattern"], re.IGNORECASE), entry["why"]))
    return patterns


def tone_problems(name: str, body: str, first_line: int = 1, patterns=None) -> list[str]:
    """A marketing tell in what a visitor reads. Typed examples (<pre>) and
    code are not read: they are what a teacher types, not the site's voice."""
    patterns = tone_patterns() if patterns is None else patterns
    text = readable_text(blank_out(body, r"<pre\b.*?</pre>", re.DOTALL))
    for phrase in TONE_ALLOWED:
        text = text.replace(phrase, " " * len(phrase))
    problems: list[str] = []
    for pattern, why in patterns:
        for match in pattern.finditer(text):
            problems.append(
                f"{name}:{line_of(text, match.start()) + first_line - 1} says {match.group(0)!r} ({why}): "
                "the site states facts in a plain voice (#840; the list is help/tone.json)"
            )
    return problems


def machinery_problems(name: str, body: str, first_line: int = 1) -> list[str]:
    """A word for the machinery, on a page a teacher reads."""
    text = readable_text(body)
    for phrase in MACHINERY_ALLOWED:
        text = text.replace(phrase, " " * len(phrase))
    problems: list[str] = []
    for match in MACHINERY.finditer(text):
        line = first_line + line_of(text, match.start()) - 1
        problems.append(
            f"{name}:{line} names the machinery ({match.group(0)!r}). The site talks the way the app "
            "does: plain words (CLAUDE.md rule 1)."
        )
    return problems


# DEPLOY puts a site online; PUBLISH only marks a page so that it is included
# in a deploy (#443, v1.4.4). The site teaches the app's words, so every
# "publish" a visitor can read must be one of the page-marking sentences
# below; anything else is a deploy in the wrong word. The opposite of the
# MACHINERY list on purpose: a list of forbidden phrases catches only the
# sentences somebody thought of, and the site is small enough to name every
# sentence that is allowed. A NEW sentence that marks a page goes here, with
# its page; one that puts a site online says deploy.
PUBLISH_MEANS_MARKING_A_PAGE: list[str] = [
    # The v2.0.0 rewrite (#840) replaced every sentence the list held before.
    # Menu commands, by the names the app gives them.
    "Publish Class for a Date",
    "Undo Publish Pages",
    "Publish Pages",
    # features.html: Copy a Page (mirrors referenceCourses copiesStartHidden),
    # the Coverage tab, Undo and backups.
    "until you publish it and deploy.",
    "Its map counts hidden pages as well as published ones",
    "with every page published",
    "after you publish pages",
    "such as publishing pages from the Section menu",
    # day-to-day.html: its description, then the page in order.
    "publishing a class, moving dates",
    "still has every page published",
    "with the pages that are published for that section",
    "Publishing and deploying are two different acts. Publishing marks a page",
    "Publishing and deploying",
    "publishes the class page dated on one day",
    "publish or hide pages you choose",
    "every page that is published for the section",
    "If a published class is dated after",
    "A page can be published for one section and hidden in another",
    "Publishing, hiding, adding a class",
    "Taking back a publish changes your course",
    "with the pages published for that section",
    # deploying.html: Netlify's credits, and a scheduled deploy.
    "Publishing or hiding a page uses no credits",
    "so every published class goes out",
    # support.html: a page's own setting, and the problem report's record of it.
    "a page you haven't published to a section",
    "If the page is published and still missing",
    "The record notes that a page was published",
]

PUBLISH_WORD = re.compile(r"\w*publish\w*", re.IGNORECASE)


def deploy_word_problems(name: str, text: str, readable: bool = True) -> list[str]:
    """A "publish" on the site that is not one of the page-marking sentences."""
    if readable:
        text = readable_text(text)
    for entity, character in (("&mdash;", "—"), ("&hellip;", "…"), ("&rsquo;", "’"), ("&amp;", "&")):
        text = text.replace(entity, character)
    text = re.sub(r"\s+", " ", text)
    for phrase in PUBLISH_MEANS_MARKING_A_PAGE:
        text = text.replace(phrase, " " * len(phrase))
    problems: list[str] = []
    for match in PUBLISH_WORD.finditer(text):
        start = max(0, match.start() - 50)
        context = text[start:match.end() + 30].strip()
        problems.append(
            f"{name} says {match.group(0)!r} (\"…{context}…\"). DEPLOY puts a site online and PUBLISH only "
            "marks a page (#443): say deploy, or add a sentence that really marks a page to "
            "PUBLISH_MEANS_MARKING_A_PAGE in build.py."
        )
    return problems


def shot_texts(shot: dict) -> list[tuple[str, str]]:
    """Every word a shot carries that a visitor or a capture reads: alt and
    caption (and a pending retake's), and the expectText a picture must show.
    A shot's current alt is skipped while a retake carries a new one: it
    describes the picture on disk, and is replaced with it."""
    texts: list[tuple[str, str]] = []
    retake = shot.get("retake") or {}
    for key in ("alt", "caption"):
        if shot.get(key) and key not in retake:
            texts.append((key, shot[key]))
        if retake.get(key):
            texts.append((f"retake {key}", retake[key]))
    for word in shot.get("expectText", []) + retake.get("expectText", []):
        texts.append(("expectText", word))
    for part_name, part in shot.get("parts", {}).items():
        for word in part.get("expectText", []):
            texts.append((f"{part_name} expectText", word))
    return texts


def site_json_texts(site: dict) -> list[tuple[str, str]]:
    """The words site.json puts on a page."""
    texts: list[tuple[str, str]] = [("headline", site.get("headline", "")), ("tagline", site.get("tagline", ""))]
    for entry in site.get("downloads", []):
        texts.append((f"downloads {entry.get('platform', '')}", entry.get("meta", "")))
    texts.append(("availability note", site.get("availability", {}).get("note", "")))
    for entry in site.get("demo_sites", {}).get("sites", []):
        texts.append((f"demo site {entry.get('code', '')}", entry.get("label", "")))
    return texts


# ---------- Blocks drawn from site.json ----------

AVAILABILITY_TOKEN = re.compile(r"\{\{availability:([a-z0-9-]+)\}\}")


def expand_availability(body: str, site: dict, problems: list[str], page_name: str) -> str:
    """`{{availability:key}}`: one line saying a feature is on the Mac only,
    for as long as `site.json -> availability -> key -> windows` is false.

    The Windows download is a separate, older release (see `downloads`), so a
    section describing something that release lacks has to say so. When the
    Windows version catches up, one boolean flips and the line goes.
    """
    features = site.get("availability", {}).get("features", {})
    note = site.get("availability", {}).get("note", "")

    def replace(match: re.Match) -> str:
        key = match.group(1)
        feature = features.get(key)
        if feature is None:
            problems.append(f"{page_name} names an unknown availability key: {key}")
            return ""
        if feature.get("windows"):
            return ""
        return f'<p class="availability">{note}</p>'

    return AVAILABILITY_TOKEN.sub(replace, body)


def download_cards_html(site: dict) -> str:
    """The download cards, one per platform, from `site.json -> downloads`.

    A card with no `pinned` version links GitHub's evergreen
    `releases/latest/download/<asset>`, which serves the newest release's
    asset for as long as the asset NAME stays the same (the names are frozen
    in RELEASING.md). A platform whose installer is missing from the newest
    release would 404 there, so its card is PINNED to the last release that
    has it, and says which version it is. See website/README.md, "Download
    cards".
    """
    cards: list[str] = []
    for entry in site.get("downloads", []):
        pinned = entry.get("pinned")
        if pinned:
            href = f"{{{{repo_url}}}}/releases/download/v{pinned}/{entry['asset']}"
            meta = f"{entry['meta']} &middot; version {pinned}"
        else:
            href = f"{{{{repo_url}}}}/releases/latest/download/{entry['asset']}"
            meta = entry["meta"]
        cards.append(
            f'    <a class="dl" href="{href}">\n'
            f'      <span class="platform">{entry["platform"]}</span>\n'
            f'      <span class="meta">{meta}</span>\n'
            f'    </a>'
        )
    return "\n".join(cards)


def broken_fragment_problems(rendered: dict[str, str]) -> list[str]:
    """A link to `page/#section` whose page has no `id="section"`.

    A cross-reference pointing at a section that was renamed
    or never landed goes to the top of the page with nothing said.
    """
    ids: dict[str, set] = {}
    for slug, html in rendered.items():
        ids[slug] = set(re.findall(r'\sid="([^"]+)"', html))
    problems: list[str] = []
    link = re.compile(r'href="(?:\./|\.\./)?(?:([a-z0-9-]+)/)?#([^"]+)"')
    for slug, html in rendered.items():
        for match in link.finditer(html):
            target = match.group(1) or slug
            if target == "" or target not in ids:
                continue
            if match.group(2) not in ids[target]:
                problems.append(f"{slug}.html links to {target}/#{match.group(2)}, which is not on that page")
    return problems


# ---------- Pages that moved ----------

# A page that moves keeps its old address working: site.json's "redirects"
# names each move, build.py writes them into site/_redirects (Netlify reads
# that file from the deployed folder, as it reads _headers), and the old
# address answers 301 with the new one. A browser carries the #fragment over
# a redirect itself, so /publishing/#on-a-schedule lands on
# /deploying/#on-a-schedule. The rules are FORCED (301!) so that a stale copy
# of the old page left anywhere can never shadow them.
REDIRECTS_FILE = "_redirects"


def moved_pages(site: dict) -> list[dict]:
    return list(site.get("redirects", {}).get("moved", []))


def redirects_text(site: dict) -> str:
    lines: list[str] = [
        "# Written by website/build.py from site.json \"redirects\". Do not edit by hand.",
    ]
    for move in moved_pages(site):
        old = move["from"]
        new = move["to"]
        lines.append(f"/{old}    /{new}/    301!")
        lines.append(f"/{old}/*    /{new}/:splat    301!")
    return "\n".join(lines) + "\n"


def redirect_problems(site: dict, slugs: list[str], rendered: dict[str, str]) -> list[str]:
    """A move whose new page does not exist, whose old address is still a
    page, or whose old address a page still links to (it would work, by way
    of a redirect, and the link should say where the page is now)."""
    problems: list[str] = []
    for move in moved_pages(site):
        old = move["from"]
        new = move["to"]
        if new not in slugs:
            problems.append(f"site.json redirects /{old}/ to /{new}/, which is not a page")
        if old in slugs:
            problems.append(f"site.json redirects /{old}/ away, but pages/{old}.html still exists")
        if old in site.get("nav", []):
            problems.append(f"site.json's nav still lists {old!r}, which moved to {new!r}")
        # Relative ("../publishing/"), root-relative ("/publishing/") and
        # absolute ("https://plantoir.app/publishing/") links all count.
        link = re.compile(r'href="(?:https?://plantoir\.app)?/?(?:\./|\.\./)*' + re.escape(old) + r'/')
        for slug, html in rendered.items():
            if link.search(html):
                problems.append(f"{slug}.html links to {old}/, which moved to {new}/")
    return problems


# ---------- Short addresses ----------

# site.json's "shortcuts": an address like /math that lands on a section of a
# page (/visualizations/#diagrams-and-graphs). Written as a page of its own that sends the
# browser on, rather than a _redirects rule: Netlify's handling of a redirect
# whose destination carries a #section was never measured here, and this
# works the same on any server and under --serve.


def shortcuts(site: dict) -> list[dict]:
    return list(site.get("shortcuts", {}).get("to", []))


def shortcut_page(site: dict, destination: str) -> str:
    target = "../" + destination
    absolute = f"{site['base_url']}/{destination}"
    return (
        "<!doctype html>\n"
        "<html lang=\"en\">\n"
        "<head>\n"
        "<meta charset=\"utf-8\">\n"
        f"<title>{site['name']}</title>\n"
        f"<meta http-equiv=\"refresh\" content=\"0; url={target}\">\n"
        f"<link rel=\"canonical\" href=\"{absolute}\">\n"
        "<meta name=\"robots\" content=\"noindex\">\n"
        "</head>\n"
        "<body>\n"
        f"<p><a href=\"{target}\">Continue to {absolute}</a></p>\n"
        "</body>\n"
        "</html>\n"
    )


def shortcut_problems(site: dict, slugs: list[str], rendered: dict[str, str]) -> list[str]:
    problems: list[str] = []
    for shortcut in shortcuts(site):
        source = shortcut["from"]
        page, _, section = shortcut["to"].partition("#")
        slug = page.strip("/") or "index"
        if source in slugs:
            problems.append(f"site.json's shortcut /{source}/ is also a page")
        if slug not in rendered:
            problems.append(f"site.json's shortcut /{source}/ goes to /{page}, which is not a page")
        elif section and f'id="{section}"' not in rendered[slug]:
            problems.append(f"site.json's shortcut /{source}/ goes to #{section}, which is not on /{page}")
    return problems


def write_shortcuts(site: dict, output: Path) -> None:
    for shortcut in shortcuts(site):
        folder = output / shortcut["from"]
        folder.mkdir(parents=True, exist_ok=True)
        (folder / "index.html").write_text(shortcut_page(site, shortcut["to"]), encoding="utf-8")


def moved_location(site: dict, path: str) -> str | None:
    """Where --serve sends a request for a moved page's old address — the
    same place plantoir.app's _redirects sends it — or None if it did not move."""
    for move in moved_pages(site):
        old_prefix = "/" + move["from"]
        if path == old_prefix or path.startswith(old_prefix + "/"):
            rest = path[len(old_prefix):].lstrip("/")
            return "/" + move["to"] + "/" + rest
    return None


class MovedPagesHandler(http.server.SimpleHTTPRequestHandler):
    """Serves site/ and answers a moved page's old address with the 301
    plantoir.app gives — to HEAD as well as GET, as Netlify does, so a
    `curl -I` against the preview tells the truth about the live site."""

    def answered_as_moved(self) -> bool:
        location = moved_location(read_json(WEBSITE / "site.json"), self.path)
        if location is None:
            return False
        self.send_response(301)
        self.send_header("Location", location)
        self.end_headers()
        return True

    def before_serving(self) -> None:
        """A hook for --serve's rebuild-on-refresh; nothing by default."""

    def do_GET(self) -> None:
        if self.answered_as_moved():
            return
        self.before_serving()
        super().do_GET()

    def do_HEAD(self) -> None:
        if self.answered_as_moved():
            return
        super().do_HEAD()


def remove_moved_output(site: dict, output: Path) -> None:
    """The old page's built copy, left from before the move: removed so the
    folder that is deployed holds only what the sources say."""
    for move in moved_pages(site):
        stale = output / move["from"]
        if stale.is_dir() and stale.parent == output:
            shutil.rmtree(stale)


def waiting_on_issue(shot: dict) -> str | None:
    """The GitHub issue a still-missing shot waits on (`waiting_on: "#367"`),
    or None. Only an issue reference counts: a bare word is not a promise
    anybody can close."""
    reference = str(shot.get("waiting_on", ""))
    return reference if re.fullmatch(r"#\d+", reference) else None


def release_readiness_refusal(site: dict, shots: dict) -> str | None:
    """Why the site must not go live yet, or None.

    A shot the pages name that is still `awaiting_capture` with no image
    would go out without its picture. `--check` lets it through, so the site
    can be built and reviewed before the release; deploying does not.
    """
    waiting: list[str] = []
    for shot in shots.get("shots", []):
        if not shot.get("awaiting_capture"):
            continue
        # A shot whose capture waits on a NAMED issue goes out without its
        # picture: the section's text stands on its own, and the issue is
        # where the obligation lives (#367 — Focus and Obsidian, not code).
        if waiting_on_issue(shot):
            continue
        light = IMAGE_DIR / f"{shot['id']}-light.png"
        dark = IMAGE_DIR / f"{shot['id']}-dark.png"
        if not (light.exists() and dark.exists()):
            waiting.append(shot["id"])
    if waiting:
        return ("Not deploying: these pictures have not been taken yet, so their sections would go out "
                f"without them: {', '.join(waiting)} (capture.py --scenes).")
    return None


# Plantoir Help on the site, at /help/ (#840's P6; help/README.md, "The web
# copy" and "The website's Mac and Windows switch"). help/build_help.py writes the
# whole folder: the Mac's pages at /help/<id>.html, addresses that never
# move, and the PC's at /help/windows/<id>.html, each with the switch to the
# other. Nothing here reads or rewrites a Help page.
HELP_BUILDER = REPO / "help" / "build_help.py"
HELP_FOLDER = "help"
# Addresses the released apps open (grep both apps for plantoir.app/help/):
# each must be a page of the web copy, or a teacher's Help link lands on
# nothing. The PC's two pages are kept here (#1189), though the Windows app
# has opened Help in its own window, never on the web, since #886.
HELP_PAGES_THE_APPS_OPEN: list[str] = [
    "publish-and-deploy", "deploy-tokens", "windows/publish-and-deploy", "windows/deploy-tokens",
]


def help_command(check_only: bool, deploying: bool, output: Path) -> list[str]:
    """The Help build this kind of site build runs. A deploy asks for the
    release form, which refuses a stub, a placeholder picture, and anything
    Windows' form of a page still owes. So does --check, into a scratch
    folder (`output`), so that it can say beforehand whether a deploy would
    be refused; a plain build asks for the developer's form."""
    command = [sys.executable, "-I", "-B", str(HELP_BUILDER)]
    if check_only or deploying:
        return command + ["--release-web", str(output / HELP_FOLDER)]
    return command + ["--web", str(output / HELP_FOLDER)]


HELP_NOT_READY = re.compile(r"^FAILED: the web copy is not ready to go live \((\d+) refusals\)", re.MULTILINE)


def help_problems(
    check_only: bool, deploying: bool, output: Path | None = None, run=None, notes: list[str] | None = None
) -> list[str]:
    """Builds /help/ (or, for --check, builds it in a scratch folder that is
    thrown away) and says what stopped it. Under --check, Help that is whole
    but not finished (stubs, placeholder pictures, names with no Windows
    words) is a NOTE with the count, put into `notes`, as an awaited picture
    is: the pages can be reviewed, and --deploy is what refuses. `run` is
    subprocess.run, replaced by the tests."""
    import tempfile

    output = OUTPUT if output is None else output
    runner = subprocess.run if run is None else run
    problems: list[str] = []
    with tempfile.TemporaryDirectory(prefix="plantoir-site-help-") as scratch:
        command = help_command(check_only, deploying, Path(scratch) if check_only else output)
        finished = runner(command, capture_output=True, text=True, encoding="utf-8")
        said = finished.stdout or ""
        if finished.returncode != 0:
            not_ready = HELP_NOT_READY.search(said)
            if check_only and not_ready is not None:
                if notes is not None:
                    notes.append(
                        f"Help is not finished: {not_ready.group(1)} things stop a deploy "
                        "(python3 help/build_help.py --release-web <a scratch folder> lists them; "
                        "RELEASING.md, step 4a)"
                    )
                return problems
            # A builder that crashed says why on its error output, not its output.
            shown = [line for line in (said + "\n" + (finished.stderr or "")).splitlines() if line.strip()][-12:]
            problems.append(
                "Help did not build for the site (" + " ".join(command[4:5]) + "):\n      " + "\n      ".join(shown)
            )
            return problems
    if not check_only:
        for page_id in HELP_PAGES_THE_APPS_OPEN:
            if not (output / HELP_FOLDER / (page_id + ".html")).is_file():
                problems.append(
                    f"/help/{page_id}.html is an address the apps open, and the Help build did not write it"
                )
    return problems


def site_slugs(pages: list[dict]) -> list[str]:
    slugs: list[str] = []
    for page in pages:
        slugs.append(page["slug"])
    return slugs


def substitute(template: str, values: dict) -> str:
    result = template
    for key, value in values.items():
        result = result.replace("{{" + key + "}}", str(value))
    return result


def output_path(slug: str) -> Path:
    if slug == "index":
        return OUTPUT / "index.html"
    return OUTPUT / slug / "index.html"


def build(check_only: bool, deploying: bool = False) -> int:
    site = read_json(WEBSITE / "site.json")
    shot_list = read_json(WEBSITE / "shots.json")["shots"]
    shots = {}
    for shot in shot_list:
        shots[shot["id"]] = shot

    pages = load_pages()
    template = (WEBSITE / "layout" / "base.html").read_text(encoding="utf-8")
    problems: list[str] = []

    counts = site_counts()
    site_values = {
        "site_name": site["name"],
        "headline": site["headline"],
        "tagline": site["tagline"],
        "base_url": site["base_url"],
        "repo_url": site["repo_url"],
        "support_email": site["support_email"],
        "version": site["version"],
        "released": site["released"],
        "demo_links": demo_links_html(site),
        "download_cards": download_cards_html(site),
    }
    site_values.update(counts)

    tone = tone_patterns()
    # Alt text and captions are read too (a screen reader reads alt aloud).
    for shot in shot_list:
        for key in ("alt", "caption"):
            words = [shot.get(key, ""), shot.get("retake", {}).get(key, "")]
            for text in words:
                if text:
                    problems.extend(typed_count_problems(f"shots.json {shot['id']} {key}", text))
                    problems.extend(machinery_problems(f"shots.json {shot['id']} {key}", text))
                    if key == "caption":
                        problems.extend(tone_problems(f"shots.json {shot['id']} caption", text, patterns=tone))
    for shot in shot_list:
        for key, text in shot_texts(shot):
            problems.extend(deploy_word_problems(f"shots.json {shot['id']} {key}", text, readable=False))
    for key, text in site_json_texts(site):
        problems.extend(deploy_word_problems(f"site.json {key}", text, readable=False))

    written: list[Path] = []
    rendered: dict[str, str] = {}
    for page in pages:
        # How far this page sits below the site root. Every reference is
        # written relative to it — stylesheet, images, icon, navigation — so
        # the site works wherever it is put: at a domain root, or in a folder
        # on somebody else's server. Root-absolute paths looked fine on
        # plantoir.app and broke the moment the site was tried in a
        # subdirectory, where /assets/style.css means the DOMAIN's /assets.
        up = "./" if page["slug"] == "index" else "../"

        page_name = page["slug"] + ".html"
        problems.extend(typed_count_problems(page_name, page["body"], page["body_line"]))
        problems.extend(machinery_problems(page_name, page["body"], page["body_line"]))
        problems.extend(tone_problems(page_name, page["body"], page["body_line"], patterns=tone))
        body = expand_shots(page["body"], shots, problems, page_name, up)
        body = expand_availability(body, site, problems, page_name)
        # Twice: the first pass puts in blocks (the download cards) that
        # carry placeholders of their own, like {{repo_url}}.
        body = substitute(body, dict(site_values, up=up))
        body = substitute(body, dict(site_values, up=up))

        canonical = site["base_url"]
        if page["slug"] != "index":
            canonical = f"{site['base_url']}/{page['slug']}"

        values = dict(site_values)
        values.update({
            "title": page["title"],
            "description": page["description"],
            "canonical": canonical,
            "up": up,
            "nav": navigation_html(pages, site["nav"], page["slug"], up),
            "nav_plain": plain_navigation_html(pages, site["nav"], up),
            "body": body,
            "body_class": page.get("body_class", ""),
        })

        html = substitute(template, values)
        leftover = re.findall(r"\{\{[a-z_:0-9-]+\}\}", html)
        if leftover:
            problems.append(f"{page['slug']}.html left placeholders unfilled: {', '.join(sorted(set(leftover)))}")

        # Read as BUILT, so the layout, the navigation and every block
        # build.py writes are read too, not only the page's own source; the
        # description goes into meta tags, which reading the text skips.
        problems.extend(deploy_word_problems(f"{page_name} (as built)", html))
        problems.extend(deploy_word_problems(f"{page_name} description", page["description"], readable=False))
        rendered[page["slug"]] = html
        destination = output_path(page["slug"])
        if not check_only:
            destination.parent.mkdir(parents=True, exist_ok=True)
            destination.write_text(html, encoding="utf-8")
        written.append(destination)

    # The update feeds (#204): checked in both modes, copied byte for byte —
    # never parsed and rewritten, which would break their signatures.
    feed_source = WEBSITE / "updates"
    # Each feed by its own checker: the mac's reads Sparkle's shape, and
    # NetSparkle's windows.xml (in the site since Windows 1.4.2) has one of its
    # own since #428 — real version order, and both of its signatures checked
    # against the key the app carries.
    mac_feed = feed_source / "macos.xml"
    if mac_feed.is_file():
        for problem in update_feeds.problems_with(mac_feed):
            problems.append(problem)
    windows_feed_file = feed_source / "windows.xml"
    if windows_feed_file.is_file():
        problems.extend(windows_feed.problems_with(windows_feed_file))
    if not check_only:
        update_feeds.copy_feeds(feed_source, OUTPUT / "updates")

    # The mirror the image build falls back to (#578): the list is checked in
    # both modes, the files are put into site/mirror/ only when writing - and
    # a missing one is downloaded with retries only for a deploy, which
    # refuses without it; any other build tries once (mirror.fill).
    problems.extend(mirror.entry_problems(site, read_json(REPO / "contracts" / "toolchain.json")["pins"]))
    if not check_only:
        attempts = mirror.ATTEMPTS if deploying else 1
        for line in mirror.fill(site, OUTPUT, attempts=attempts):
            print(line)

    if HELP_FOLDER in site_slugs(pages):
        problems.append(f"pages/{HELP_FOLDER}.html would be written over Plantoir Help, which the site serves at /{HELP_FOLDER}/")
    help_notes: list[str] = []
    problems.extend(help_problems(check_only, deploying, notes=help_notes))

    problems.extend(broken_fragment_problems(rendered))
    problems.extend(redirect_problems(site, site_slugs(pages), rendered))
    problems.extend(shortcut_problems(site, site_slugs(pages), rendered))

    if not check_only:
        remove_moved_output(site, OUTPUT)
        (OUTPUT / REDIRECTS_FILE).write_text(redirects_text(site), encoding="utf-8")
        write_shortcuts(site, OUTPUT)
        assets = OUTPUT / "assets"
        assets.mkdir(parents=True, exist_ok=True)
        for asset in sorted((WEBSITE / "assets").iterdir()):
            if asset.is_file():
                shutil.copy2(asset, assets / asset.name)

    for note in awaiting_capture_notes(shots):
        print(f"🕓 {note}")
    for note in help_notes:
        print(f"🕓 {note}")
    for problem in problems:
        print(f"⚠️  {problem}", file=sys.stderr)

    if check_only:
        if problems:
            print(f"\n{len(problems)} problem(s) found.", file=sys.stderr)
            return 1
        print(f"✅ {len(written)} page(s) check out.")
        return 0

    print(f"✅ Built {len(written)} page(s) into {OUTPUT.relative_to(REPO)}/")
    for path in written:
        print(f"   - {path.relative_to(REPO)}")
    if problems:
        print("\nThe site was written, but the warnings above still need attention.", file=sys.stderr)
        return 1
    return 0


def newest_source_time() -> float:
    """The most recent modification time anywhere in the website sources.

    Cheap enough to run per page request: the sources are a few dozen files.
    site/ itself is excluded — it is the OUTPUT, and rebuilding touches it.
    Help's sources count too, since /help/ is built from them (#840): its
    pages, its data files, its assets and its builder, not its tests.
    """
    newest = 0.0
    for file in WEBSITE.rglob("*"):
        if file.is_file() and not file.name.startswith("."):
            newest = max(newest, file.stat().st_mtime)
    help_dir = REPO / "help"
    watched = list(help_dir.glob("*.json")) + [HELP_BUILDER]
    for folder in ("pages", "assets", "helpbook", "pictures"):
        watched.extend((help_dir / folder).rglob("*"))
    for file in watched:
        if file.is_file() and not file.name.startswith(".") and file.suffix != ".pyc":
            newest = max(newest, file.stat().st_mtime)
    return newest


def serve(port: int) -> int:
    """Preview site/ locally, rebuilding whenever a source file has changed.

    Each request for a page checks the sources' modification times and
    rebuilds first if anything moved, so the loop is: edit, refresh the
    browser, see it. Stop with Ctrl+C.
    """
    import functools
    import socketserver

    built_from = newest_source_time()

    class PreviewHandler(MovedPagesHandler):
        # A moved page's old address answers as plantoir.app does
        # (MovedPagesHandler, for GET and HEAD alike).
        def before_serving(self) -> None:
            nonlocal built_from
            # Rebuild only ahead of page loads, not for every image the page
            # then pulls in — one check per refresh, not thirty.
            wants_page = self.path.endswith("/") or self.path.endswith(".html")
            if wants_page:
                current = newest_source_time()
                if current > built_from:
                    print("✏️  Sources changed — rebuilding…", flush=True)
                    build(check_only=False)
                    built_from = current

        def end_headers(self) -> None:
            # Without this the browser caches assets heuristically and an
            # edited stylesheet or screenshot can survive a refresh — the
            # copied images keep their original (old) timestamps, which
            # makes the heuristic window days long. A preview never caches.
            self.send_header("Cache-Control", "no-store")
            super().end_headers()

        def log_message(self, format: str, *args) -> None:
            pass  # one line per asset drowns the rebuild messages

    class PreviewServer(socketserver.ThreadingTCPServer):
        # Without this, a just-stopped preview leaves its socket in
        # TIME_WAIT and an immediate restart silently hops to the next
        # port — the browser tab from last time then shows stale pages.
        allow_reuse_address = True

    handler = functools.partial(PreviewHandler, directory=str(OUTPUT))
    last_error: OSError | None = None
    for candidate in range(port, port + 10):
        try:
            with PreviewServer(("127.0.0.1", candidate), handler) as server:
                address = f"http://localhost:{candidate}/"
                print(f"\n🔎 Previewing at {address} — edit a source,")
                print("   refresh the browser, and the page rebuilds. Ctrl+C stops it.")
                # Open the browser only for a person at a terminal: a piped or
                # scripted run (tests, agents) must not fling windows around.
                if sys.stdout.isatty():
                    import webbrowser
                    webbrowser.open(address)
                try:
                    server.serve_forever()
                except KeyboardInterrupt:
                    print("\nPreview stopped.")
                return 0
        except OSError as error:
            last_error = error  # port in use; try the next one
    print(f"Could not find a free port near {port}: {last_error}", file=sys.stderr)
    return 1


# Lives in windows_feed.py, which both feed checks can reach; named here too,
# because the deploy and the cut-release skill call it by this name (#861).
shipped_version = windows_feed.shipped_version


def feed_version_refusal(feed: Path, project_yml: Path, site: dict | None = None) -> str | None:
    """Why the mac feed must not be deployed with this site, or None (#204, #861).

    The feed's newest version must be the release site.json says the mac
    last shipped in: after a mac cut that is the new version line, and after
    a cut that attaches no DMG it is the mac card's pin. A disagreement means
    the feed was not rebuilt for the version being released, or was rebuilt
    for one that has not been. MARKETING_VERSION is no longer compared for
    equality, because since #861 it names the release being built and runs
    ahead of the feed between cuts. It is still refused when it is BELOW the
    feed, which only a number moved backwards can cause. ``site`` defaults to
    the committed ``website/site.json``: the deploy passes it explicitly, and
    the default is the seam that lets #861's must-fail tests call this with
    the arguments the old check took.
    """
    if not feed.is_file():
        return None
    if site is None:
        site = windows_feed.committed_site()
    newest = update_feeds.newest_version(feed)
    shipped = shipped_version(site, "macOS")
    if newest is None or shipped is None or windows_feed.version_key(newest) != windows_feed.version_key(shipped):
        return (f"Not deploying: updates/macos.xml offers {newest}, but site.json says the Mac "
                f"shipped in {shipped}. Rebuild the feed with website/update_feed.py at the cut "
                f"(RELEASING.md → \"The update feed (macOS)\").")
    marketing = update_feeds.marketing_version(project_yml)
    if marketing is None or windows_feed.version_key(marketing) < windows_feed.version_key(newest):
        return (f"Not deploying: updates/macos.xml offers {newest}, but mac-app/project.yml says "
                f"{marketing}, which is older. The number in project.yml is only ever raised "
                f"(RELEASING.md → \"When the number is raised\").")
    return None


def committed_feed_bytes_refusal(repo: Path = REPO, updates: Path | None = None, git_show=None) -> str | None:
    """Why the feeds must not be deployed from this working copy, or None (#428 item 7).

    Every ``website/updates/*.xml`` and ``*.signature`` must be byte for byte
    what ``git show HEAD:<path>`` gives. On 2026-10-03, after ``git checkout
    main`` on the Windows PC, ``macos.xml`` was CR LF again (SHA-256
    ``63026ebf…`` against the committed and live ``ecb57d48…``) even with the
    ``-text`` attribute merged: git does not rewrite a file whose content did
    not change between the two branches. The deploy's live check compares the
    live feed with ``site/``, which is copied from this working copy, so it
    would have passed the wrong bytes — and a wrong byte breaks the signature,
    silently, for every installed copy. Caught by hand that day; refused here
    on every machine since. A feed that is new and not yet committed is
    refused too: commit it first, so what goes live is what is in history.
    The fix it names is the one that worked: delete the file and check it out
    again.
    """
    updates = updates or (repo / "website" / "updates")
    if not updates.is_dir():
        return None
    if git_show is None:
        def git_show(relative: str) -> bytes | None:
            result = subprocess.run(["git", "-C", str(repo), "show", f"HEAD:{relative}"],
                                    capture_output=True)
            return result.stdout if result.returncode == 0 else None
    differing: list[str] = []
    for file in sorted(updates.iterdir()):
        if not file.is_file() or not (file.suffix == ".xml" or file.name.endswith(".signature")):
            continue
        relative = file.relative_to(repo).as_posix()
        committed = git_show(relative)
        if committed is None:
            differing.append(f"{relative} (not committed)")
        elif committed != file.read_bytes():
            differing.append(relative)
    if differing:
        listed = "\n  ".join(differing)
        return ("Not deploying: these update-feed files are not byte for byte what is committed, and a "
                "changed byte breaks their signature (line endings are the usual cause):\n  " + listed +
                "\nDelete each one and run `git checkout -- <path>`, or commit it if it is a new feed.")
    return None


def native_corners_refusal(website: Path = WEBSITE, image_dir: Path = IMAGE_DIR) -> str | None:
    """Why the pictures must not go live, or None (#375).

    Every picture the pages show a Mac visitor must keep its window's own
    corners (website/SCREENSHOTS.md → "The one rule"). The gate in
    `shots/test_native_corners.py` reads them, but it runs only inside
    `capture.py` or by hand, and the failure it exists for — drawn corners on
    the live site, 2026-09-27 — was a DEPLOY. So the deploy asks the same
    question (`shots/corners.py`, about 6 s, Pillow only) and refuses on any
    failing picture, whoever made it.

    Every `-windows-` picture a Windows visitor is shown is judged too, the
    same scope as the test: since #380 each is a whole native capture.
    """
    sys.path.insert(0, str(website / "shots"))
    try:
        import corners
    except ImportError as error:
        return (f"Not deploying: the corner check needs Pillow ({error}). "
                f"Install it (python3 -m pip install pillow) and deploy again.")
    pictures = corners.images_the_pages_show(website, image_dir, include_windows=True)
    if not pictures:
        return f"Not deploying: no pictures found in {image_dir} to check."
    problems: list[str] = []
    for picture in pictures:
        problems.extend(corners.corner_problems(picture))
    if problems:
        listed = "\n  ".join(problems)
        return ("Not deploying: these pictures do not keep their window's own corners "
                "(website/SCREENSHOTS.md → \"The one rule\"; python3 website/shots/test_native_corners.py):\n  "
                + listed)
    return None


def main() -> int:
    parser = argparse.ArgumentParser(description="Build plantoir.app into site/.")
    parser.add_argument(
        "--check",
        action="store_true",
        help="report problems without writing anything",
    )
    parser.add_argument(
        "--deploy",
        action="store_true",
        help="after a clean build, deploy site/ to plantoir.app on Netlify",
    )
    parser.add_argument(
        "--serve",
        action="store_true",
        help="after building, preview site/ locally, rebuilding on refresh",
    )
    parser.add_argument(
        "--port",
        type=int,
        default=8930,
        help="port for --serve (default 8930; the next free one is tried if busy)",
    )
    parser.add_argument(
        "--verify-deploy",
        action="store_true",
        help="build nothing; fetch https://plantoir.app and confirm it is serving "
             "the version in site.json, its update feeds and its mirror (exit 0 match, "
             "1 unknown/network problem, 2 confirmed mismatch)",
    )
    arguments = parser.parse_args()
    if arguments.verify_deploy:
        if arguments.check or arguments.deploy or arguments.serve:
            parser.error("--verify-deploy stands alone: it neither builds nor deploys")
        import netlify_deploy
        outcome = netlify_deploy.verify_live()
        feeds = netlify_deploy.verify_feeds_live()
        if feeds == "mismatch" or (feeds == "unknown" and outcome == "match"):
            outcome = feeds
        mirrored = netlify_deploy.verify_mirror_live()
        if mirrored == "mismatch" or (mirrored == "unknown" and outcome == "match"):
            outcome = mirrored
        return {"match": 0, "mismatch": 2, "unknown": 1}[outcome]
    if arguments.check and (arguments.deploy or arguments.serve):
        parser.error("--check writes nothing, so there is nothing to deploy or preview")
    if arguments.deploy and arguments.serve:
        parser.error("--serve is for looking before you deploy; run --deploy after")
    result = build(check_only=arguments.check, deploying=arguments.deploy)
    if arguments.serve:
        if result != 0:
            print("Serving anyway — fix the warnings above and refresh.", file=sys.stderr)
        return serve(arguments.port)
    if arguments.deploy:
        if result != 0:
            print("Not deploying: fix the build warnings above first.", file=sys.stderr)
            return result
        refusal = native_corners_refusal()
        if refusal:
            print(refusal, file=sys.stderr)
            return 1
        refusal = committed_feed_bytes_refusal()
        if refusal:
            print(refusal, file=sys.stderr)
            return 1
        refusal = feed_version_refusal(WEBSITE / "updates" / "macos.xml", REPO / "mac-app" / "project.yml",
                                       read_json(WEBSITE / "site.json"))
        if refusal:
            print(refusal, file=sys.stderr)
            return 1
        refusal = windows_feed.version_refusal(WEBSITE / "updates" / "windows.xml",
                                               shipped_version(read_json(WEBSITE / "site.json"), "Windows"))
        if refusal:
            print(refusal, file=sys.stderr)
            return 1
        refusal = release_readiness_refusal(read_json(WEBSITE / "site.json"),
                                            read_json(WEBSITE / "shots.json"))
        if refusal:
            print(refusal, file=sys.stderr)
            return 1
        refusal = mirror.deploy_refusal(read_json(WEBSITE / "site.json"), OUTPUT)
        if refusal:
            print(refusal, file=sys.stderr)
            return 1
        import netlify_deploy
        return netlify_deploy.deploy()
    return result


if __name__ == "__main__":
    raise SystemExit(main())
