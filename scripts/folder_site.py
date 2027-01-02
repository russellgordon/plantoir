"""
The site as a folder deploy copies it (#849, ruling 355): every link names a
file that is in the folder, and no page's address ends in `.html`.

Quartz writes a page `Concepts/Functions` as `Concepts/Functions.html` and
links to it WITHOUT the `.html`. Cloudflare Pages, Netlify and GitHub Pages
add it back; a plain web host does not. Measured 2027-01-01 on the example
course: nginx as installed, Apache with MultiViews off, a bucket website and
Python's server each answered 404 for all 4,193 of its page links.

So a folder deploy copies a second form of the built site, made from
`public/` and never written into it:

  * each page `Concepts/Functions.html` becomes
    `Concepts/Functions/index.html`, which every one of those hosts serves at
    `Concepts/Functions/`, and every link to it is written with that slash;
  * a moved page is one folder deeper, so every relative address in it
    (links, pictures, styles, the url(...) in its own styles, the roots its
    figures and sketches keep in the `data-` attributes named below, the
    search list its own script fetches) is written again from there; an
    address written from the site's root (`/Key-Links`) becomes a relative
    one, so the site also works inside a folder of a host;
  * the addresses the page's scripts make (the sidebar, search, My Progress,
    and the site's root, which the quizzes, tasks, runnable code and drawings
    work out from the page's name) are made the same way: `postscript.js` is
    edited, in this copy only (`for_scripts`).

Three pages are not moved: a folder's `index.html`, `404.html` (hosts look for
it by that name), and one whose folder cannot be made because something else
is there already or its name ends with a dot. That last kind keeps its file,
and links to it say `.html`. A file that is not a page of the site (a
teacher's own .html) keeps its name.

Made by every build for deploying (build_site.py -> _check_mirror_and_mark)
and read by deploy.sh and deploy.ps1, so there is one implementation: the
Mac's folder deploy runs on the host, where there is no Python to call.
contracts/shared-rules.json -> folderPageAddresses holds the rule and its
cases; documentation/07-deployment.md says what was measured and rejected.
"""
from __future__ import annotations

import html
import json
import os
import re
import shutil
import sys
from pathlib import Path
from urllib.parse import unquote

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from netlify_paths import (  # noqa: E402  the same careful in-place page editing
    _REFRESH_URL, _SCHEME, _StartTags, _offsets_of_lines, _value_spans,
)

# Beside public/ in the section's build folder: the folder form, and the id
# of the build it was made from, written last. The launchers copy the first
# only when the second is the build's own (.build-id).
FOLDER_SITE_NAME = "folder-site"
FOLDER_SITE_ID_FILE = ".folder-site-build-id"

SCRIPT_MARKER = "PLANTOIR-FOLDER-PAGES"
SCRIPT_FILES = ("prescript.js", "postscript.js")

_ADDRESS_ATTRIBUTES = {
    "href", "src", "poster", "data", "action", "formaction", "xlink:href",
}
_ADDRESS_LISTS = {"srcset", "imagesrcset"}
# One choice of a srcset: an address (which may hold a comma), then its size.
_A_CHOICE = re.compile(r"([\s,]*)(\S+)([^,]*)")
# The only data- attributes, and the only keys of the JSON in them, that hold
# addresses (folderPageAddresses.addressesInData). Any other may hold a
# teacher's own words - a quiz's answers, a program - and is never read.
ADDRESS_DATA = {"data-figure-root", "data-root"}
ADDRESS_KEYS = {
    "data-circuit": ("circuit", "url"),
    "data-geogebra": ("root",),
    "data-model": ("root",),
    "data-music": ("engine", "sounds"),
    "data-phet": ("url",),
}
# A key and its text, as JSON writes them. Inside a string the quotes are
# escaped, so a teacher's own text is never taken for a key.
_KEY_AND_TEXT = re.compile(r'("([^"\\]+)"\s*:\s*")((?:[^"\\]|\\.)*)(")|"(?:[^"\\]|\\.)*"')
# The <meta> names whose content is an address.
ADDRESS_METAS = {"og:image", "og:image:url", "og:url", "twitter:image", "msapplication-tileimage"}
# A relative address inside a page's own script: a whole quoted string that
# starts with a dot.
_QUOTED_RELATIVE = re.compile(r'"(\.\.?(?:/[^"\\\s]*)?)"')
_INLINE_SCRIPT = re.compile(r"(?is)(<script\b(?![^>]*\ssrc\s*=)[^>]*>)(.*?)(</script>)")
# url(...) in a page's own style, as CSS writes it: in double quotes, in single
# quotes, or in none. One with a backslash in it is left alone.
_STYLE_ADDRESS = re.compile(
    r"""(?i)(\burl\(\s*)("[^"\\\n]*"|'[^'\\\n]*'|[^\s"'()\\]+)(\s*\))""")
_STYLE_END = re.compile(r"(?i)</style\b")
_FEED_ADDRESS = re.compile(r"(<(loc|link)>)([^<]*)(</\2>)")


class ScriptsHaveChangedShape(Exception):
    """A script works out an address in a way this file does not know."""


# ---------------------------------------------------------------- the pages

def _is_a_page(text: str, slug: str) -> bool:
    """A page Quartz made: its <body> names it, or it is an alias page (the
    small page that sends an old address on to the new one)."""
    named = re.search(r'<body\b[^>]*\sdata-slug="([^"]*)"', text)
    if named is not None:
        return html.unescape(named.group(1)) == slug
    return ('<meta http-equiv="refresh"' in text and '<link rel="canonical"' in text
            and '<meta name="robots" content="noindex">' in text and "<body" not in text)


class Site:
    """Which files the built site has, and where each page goes."""

    def __init__(self, files: list[str], page_files: list[str]):
        self.files = set(files)
        self.folders = {""}
        for name in files:
            parts = name.split("/")[:-1]
            for count in range(1, len(parts) + 1):
                self.folders.add("/".join(parts[:count]))
        self.pages = set(page_files)
        self.moved: dict[str, str] = {}
        self.kept: list[str] = []
        taken = {name.lower() for name in files}
        for name in sorted(page_files):
            slug = name[:-len(".html")]
            if name == "404.html" or slug.rsplit("/", 1)[-1] == "index":
                continue
            wanted = slug + "/index.html"
            if wanted.lower() in taken or slug.lower() in taken or slug.endswith("."):
                self.kept.append(slug)
                continue
            taken.add(wanted.lower())
            self.moved[name] = wanted

    def new_name(self, name: str) -> str:
        return self.moved.get(name, name)

    def file_for(self, path: str, has_slash: bool) -> str | None:
        """The file an address means today, asked as the hosts that add
        `.html` are asked: the file, the page, the folder's own page."""
        if path == "":
            return "index.html" if "index.html" in self.files else None
        order = [path, path + ".html", path + "/index.html"]
        if has_slash:
            order = [path + "/index.html", path + ".html"]
        for name in order:
            if name in self.files:
                return name
        return None


# ------------------------------------------------------------- one address

def _steps(path: str, start: list[str]) -> list[str]:
    """`path`'s names from `start`, with . and .. walked as a browser walks
    them (.. at the top stays at the top). Names are left as written."""
    names = [] if path.startswith("/") else list(start)
    for part in path.split("/"):
        if part == "" or part == ".":
            continue
        if part == "..":
            if names:
                names.pop()
            continue
        names.append(part)
    return names


def _from_folder(here: list[str], names: list[str], ends_with_slash: bool) -> str:
    """The relative address of `names` from the folder `here`."""
    shared = 0
    while (shared < len(here) and shared < len(names)
           and here[shared] == unquote(names[shared])):
        shared += 1
    ups = [".."] * (len(here) - shared)
    parts = (ups if ups else ["."]) + names[shared:]
    return "/".join(parts) + ("/" if ends_with_slash else "")


def served_address(raw: str, page: str, site: Site, is_link: bool = True) -> str:
    """One address as written in the built page `page` (its file name in the
    site), written again for the folder form. Anything that leads to another
    site, or only to a place on the same page, comes back as it went in.
    `is_link` False is for the site's own roots and files: an address that
    leads nowhere in the site stays as it is, and a page is not looked for."""
    address = raw.strip()
    if address == "" or address[0] in "#?\\" or address.startswith("//") or _SCHEME.match(address):
        return raw
    cut = len(address)
    for mark in "?#":
        at = address.find(mark)
        if at != -1:
            cut = min(cut, at)
    path, rest = address[:cut], address[cut:]
    new_page = site.new_name(page)
    old_folder = page.split("/")[:-1]
    new_folder = new_page.split("/")[:-1]

    names = _steps(path, old_folder)
    has_slash = path.endswith("/") or path.rsplit("/", 1)[-1] in (".", "..")
    decoded = "/".join(unquote(name) for name in names)
    found = site.file_for(decoded, has_slash)
    is_folder = decoded in site.folders
    from_root = path.startswith("/")
    if found is None and not is_folder and (from_root or not is_link):
        return raw

    ends_with_slash = path.endswith("/")
    if found is not None and is_link:
        names_the_file = found == decoded
        if found in site.moved:
            if names_the_file:
                names[-1] = names[-1][:-len(".html")]
            ends_with_slash = True
        elif found.rsplit("/", 1)[-1] == "index.html" and (not names_the_file or found in site.pages):
            if names_the_file or (names and decoded + ".html" == found):
                names.pop()
            ends_with_slash = True
        elif not names_the_file:
            # A page that kept its file.
            names[-1] += ".html"
            ends_with_slash = False
    if from_root and page == "404.html":
        # Shown at any address at all, so only an address from the root works.
        return "/" + "/".join(names) + ("/" if ends_with_slash and names else "") + rest
    return _from_folder(new_folder, names, ends_with_slash) + rest


# ---------------------------------------------------------------- one page

def _escaped(value: str, raw_value: str) -> str:
    """`value` as attribute text; the raw text itself when nothing changed."""
    if value == html.unescape(raw_value):
        return raw_value
    return html.escape(value, quote=True).replace("&#x27;", "&#39;")


def _quoted_files(text: str, page: str, site: Site) -> str:
    """A script of the page's own, with each quoted address of a file of the
    site written again."""
    def served(match: re.Match) -> str:
        value = match.group(1)
        names = _steps(value, page.split("/")[:-1])
        if "/".join(unquote(name) for name in names) not in site.files:
            return match.group(0)
        return '"' + served_address(value, page, site, is_link=False) + '"'
    return _QUOTED_RELATIVE.sub(served, text)


def _named_addresses(text: str, keys: tuple, page: str, site: Site) -> str:
    """JSON with the addresses under `keys` written again, and no other byte."""
    def served(match: re.Match) -> str:
        if match.group(2) not in keys or "\\" in match.group(3):
            return match.group(0)
        return match.group(1) + served_address(match.group(3), page, site, is_link=False) + match.group(4)
    return _KEY_AND_TEXT.sub(served, text)


def served_styles(css: str, page: str, site: Site) -> str:
    """A page's own style with each url(...) of a file of the site written
    again (#1276), and no other byte."""
    def served(match: re.Match) -> str:
        written = match.group(2)
        quote = written[0] if written[0] in "\"'" else ""
        address = written[1:-1] if quote else written
        return (match.group(1) + quote + served_address(address, page, site, is_link=False)
                + quote + match.group(3))
    return _STYLE_ADDRESS.sub(served, css)


def _choices(value: str, page: str, site: Site) -> str:
    """A srcset: each choice is an address up to a space, and its size up to
    a comma. A comma inside an address belongs to it; one at its end does not."""
    def served(match: re.Match) -> str:
        address = match.group(2)
        bare = address.rstrip(",")
        if bare != address:
            # No size was given, so what follows is the next choice.
            return (match.group(1) + served_address(bare, page, site) + address[len(bare):]
                    + _choices(match.group(3), page, site))
        return match.group(1) + served_address(address, page, site) + match.group(3)
    return _A_CHOICE.sub(served, value)


def _served_attribute(tag: str, name: str, decoded: dict, page: str, site: Site) -> str | None:
    """The new decoded value of one attribute, or None to leave it."""
    value = decoded.get(name) or ""
    if name in _ADDRESS_ATTRIBUTES:
        return served_address(value, page, site)
    if name in _ADDRESS_LISTS:
        return _choices(value, page, site)
    if name == "style":
        return served_styles(value, page, site)
    if tag == "meta" and name == "content":
        if (decoded.get("http-equiv") or "").strip().lower() == "refresh":
            parts = _REFRESH_URL.match(value)
            if parts is None:
                return None
            address, tail = parts.group(3), ""
            if parts.group(2) and address.endswith(parts.group(2)):
                address, tail = address[:-1], parts.group(2)
            return parts.group(1) + parts.group(2) + served_address(address, page, site) + tail
        named = (decoded.get("property") or decoded.get("name") or "").strip().lower()
        if named in ADDRESS_METAS:
            return served_address(value, page, site, is_link=False)
        return None
    if name in ADDRESS_DATA:
        return served_address(value, page, site, is_link=False)
    if name in ADDRESS_KEYS:
        return _named_addresses(value, ADDRESS_KEYS[name], page, site)
    return None


def served_page(text: str, page: str, site: Site) -> str:
    """A page's text as the folder form has it. Only the addresses move:
    every other byte is the build's."""
    parser = _StartTags()
    parser.feed(text)
    parser.close()
    line_starts = _offsets_of_lines(text)
    edits: list[tuple[int, int, str]] = []
    for (line, column), raw_tag, tag, attributes in parser.tags:
        offset = line_starts[line - 1] + column
        if not raw_tag or text[offset:offset + len(raw_tag)] != raw_tag:
            continue
        decoded: dict[str, str] = {}
        for name, value in attributes:
            decoded.setdefault(name.lower(), value if value is not None else "")
        if tag == "base" and "href" in decoded:
            return text
        for name, start, end in _value_spans(raw_tag):
            served = _served_attribute(tag, name, decoded, page, site)
            if served is None:
                continue
            raw_value = raw_tag[start:end]
            written = _escaped(served, raw_value)
            if written != raw_value:
                edits.append((offset + start, offset + end, written))
        if tag == "style":
            # From the tag itself, so a <style> in a program's text is not read.
            start = offset + len(raw_tag)
            closing = _STYLE_END.search(text, start)
            end = closing.start() if closing is not None else len(text)
            sheet = text[start:end]
            served_sheet = served_styles(sheet, page, site)
            if served_sheet != sheet:
                edits.append((start, end, served_sheet))
    for script in _INLINE_SCRIPT.finditer(text):
        body = script.group(2)
        served_body = _quoted_files(body, page, site)
        # Quartz's own script for a diagram is written into every page, and
        # finds the site's root as the others do. A teacher's own script never
        # reads the page's slug, and is left alone.
        if "dataset.slug" in body:
            served_body = for_scripts(served_body, site)
        if served_body != body:
            edits.append((script.start(2), script.end(2), served_body))
    pieces: list[str] = []
    position = 0
    for start, end, replacement in sorted(edits):
        pieces.append(text[position:start])
        pieces.append(replacement)
        position = end
    pieces.append(text[position:])
    return "".join(pieces)


def served_feed(text: str, site: Site) -> str:
    """sitemap.xml's <loc> and the feed's <link>: whole addresses, so the
    page is looked for at their end. Never <guid>, which readers remember."""
    kept = set(site.kept)

    def served(match: re.Match) -> str:
        address = match.group(3)
        names = html.unescape(address).split("://", 1)[-1].split("/")
        for start in range(len(names)):
            slug = unquote("/".join(names[start:]))
            if slug + ".html" in site.moved:
                return match.group(1) + address + "/" + match.group(4)
            if slug in kept:
                return match.group(1) + address + ".html" + match.group(4)
        return match.group(0)
    return _FEED_ADDRESS.sub(served, text)


# -------------------------------------------------------------- the scripts

# How every one of the site's scripts works out the way up to the site's root
# from the page's name: Quartz's pathToRoot, and the same rule written out in
# the quizzes' and tasks' own scripts. As esbuild writes it, minified.
_WAY_UP = re.compile(r'\b([\w$]+)\.split\("/"\)\.filter\(([\w$]+)=>\2!==""\)')
# Quartz's resolveRelative: join(pathToRoot(current), simplifySlug(target)).
_TO_A_PAGE = re.compile(
    r"(function [\w$]+\(([\w$]+),([\w$]+)\)\{return [\w$]+\([\w$]+\(\2\),)([\w$]+\(\3\))(\)\})")
# My Progress: root + row.page.slug (and an anchor).
_PROGRESS_LINK = re.compile(r"(\.href=[\w$]+\+)([\w$]+\.page\.slug)")
_A_SLUG_AS_AN_ADDRESS = re.compile(r"\.href=[\w$]+\+[\w$.]+\.slug\b")

_SCRIPT_HEAD = """/* %(marker)s (#849, folderPageAddresses): in a folder deploy each page is its folder's index page. */
function plantoirPagePlace(slug) {
  return slug === "" || slug === "404" || /(^|\\/)index$/.test(slug) || %(kept)s.includes(slug) ? slug : slug + "/index"
}
function plantoirPageAddress(slug) {
  const page = slug.replace(/(^|\\/)index$/, "$1")
  if (page === "" || page.endsWith("/")) return page
  return %(kept)s.includes(page) ? page + ".html" : page + "/"
}
"""


def for_scripts(text: str, site: Site) -> str:
    """A script file of the site with the addresses it makes written for the
    folder form. A script that finds the root in a way not known here stops
    the folder form rather than sending students to a page that is not there."""
    ways_up = len(_WAY_UP.findall(text))
    if text.count('".."') != ways_up:
        raise ScriptsHaveChangedShape("a way up to the site's root")
    edited = _WAY_UP.sub(r'plantoirPagePlace(\1).split("/").filter(\2=>\2!=="")', text)
    edited, links = _TO_A_PAGE.subn(r"\1plantoirPageAddress(\4)\5", edited)
    edited = _PROGRESS_LINK.sub(r"\1plantoirPageAddress(\2)", edited)
    if _A_SLUG_AS_AN_ADDRESS.search(edited):
        raise ScriptsHaveChangedShape("a link made from a page's name")
    if edited == text:
        return text
    if "explorer" in text and links == 0:
        raise ScriptsHaveChangedShape("no script makes a link to a page")
    # Also written inside a page, where "</" could end the script.
    kept = json.dumps(sorted(site.kept), ensure_ascii=False).replace("</", "<\\/")
    return _SCRIPT_HEAD % {"marker": SCRIPT_MARKER, "kept": kept} + edited


# ----------------------------------------------------------------- the tree

def _all_files(root: Path) -> list[str]:
    found: list[str] = []
    for folder, _, names in os.walk(root):
        for name in names:
            found.append(os.path.relpath(os.path.join(folder, name), root).replace(os.sep, "/"))
    return sorted(found)


def _put_unchanged(source: Path, same_file: Path | None, target: Path) -> None:
    """The same file without a second copy on the disk: a hard link to the
    one in `public/` beside it, and a copy where a link cannot be made."""
    wanted = source.stat()
    if same_file is not None:
        try:
            there = same_file.stat()
            if there.st_size == wanted.st_size and int(there.st_mtime) == int(wanted.st_mtime):
                if target.exists():
                    if os.path.samefile(target, same_file):
                        return
                    target.unlink()
                os.link(same_file, target)
                return
        except OSError:
            pass
    if target.exists():
        target.unlink()
    shutil.copy2(source, target)


def make(public: Path, target: Path, linked_from: Path | None = None) -> Site:
    """Make `target` the folder form of the built site `public`. Files that
    do not change are linked to their twins in `linked_from` (a mirror of
    `public` on the same disk as `target`) when there is one. `public` and
    `linked_from` are never written."""
    files = _all_files(public)
    texts: dict[str, str] = {}
    page_files: list[str] = []
    for name in files:
        if not name.endswith(".html"):
            continue
        try:
            text = (public / name).read_bytes().decode("utf-8")
        except UnicodeDecodeError:
            continue
        if _is_a_page(text, name[:-len(".html")]):
            page_files.append(name)
            texts[name] = text
    site = Site(files, page_files)

    wanted: set[str] = set()
    for name in files:
        served: str | None = None
        if name in texts:
            served = served_page(texts[name], name, site)
        elif name in SCRIPT_FILES:
            served = for_scripts((public / name).read_bytes().decode("utf-8"), site)
        elif name in ("sitemap.xml", "index.xml"):
            served = served_feed((public / name).read_bytes().decode("utf-8"), site)
        new_name = site.new_name(name)
        wanted.add(new_name)
        place = target / new_name
        if place.parent.exists() and not place.parent.is_dir():
            place.parent.unlink()
        place.parent.mkdir(parents=True, exist_ok=True)
        if place.is_dir():
            shutil.rmtree(place)
        if served is None:
            _put_unchanged(public / name, linked_from / name if linked_from else None, place)
            continue
        # Never written through a link an earlier build left: public/ has it too.
        if place.exists():
            place.unlink()
        place.write_bytes(served.encode("utf-8"))
        shutil.copystat(public / name, place)

    for folder, _, names in os.walk(target, topdown=False):
        for name in names:
            path = Path(folder) / name
            if path.relative_to(target).as_posix() not in wanted:
                path.unlink()
        if Path(folder) != target and not os.listdir(folder):
            os.rmdir(folder)
    return site


def is_a_destination(config) -> bool:
    """Whether a course deploys to a folder, first or as well (file-formats.json:
    deploy_target, additional_deploy_targets). True when the settings cannot
    be read, so a failure is never kept quiet on a guess."""
    if not isinstance(config, dict):
        return True
    if config.get("deploy_target") == "local_folder":
        return True
    for extra in config.get("additional_deploy_targets") or []:
        if isinstance(extra, dict) and extra.get("type") == "local_folder":
            return True
    return False


def remove(section_folder: Path) -> None:
    """Take a section's folder form away, its id first."""
    try:
        (section_folder / FOLDER_SITE_ID_FILE).unlink()
    except FileNotFoundError:
        pass
    shutil.rmtree(section_folder / FOLDER_SITE_NAME, ignore_errors=True)


def make_for_section(public: Path, section_folder: Path, build_id: str) -> Site:
    """The folder form beside a section's `public/`, and last of all the id
    of the build it was made from."""
    id_file = section_folder / FOLDER_SITE_ID_FILE
    if id_file.exists():
        id_file.unlink()
    site = make(public, section_folder / FOLDER_SITE_NAME, section_folder / "public")
    id_file.write_text(build_id + "\n", encoding="utf-8")
    return site
