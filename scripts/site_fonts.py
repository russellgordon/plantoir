"""
The fonts of a class website, served by the site itself (#566).

Until #566 every page linked fonts.googleapis.com. Now each build writes the
section's own stylesheet, static/fonts/fonts.css, with the faces of its three
fonts (header, body, code) beside it, and Head.tsx links that. Nothing on a
built site asks Google for anything (the owner's rulings of 2026-11-13 and
313.22; contracts/shared-rules.json -> siteFonts).

Where a font's faces come from, in order:
  - a stack ("Helvetica, Arial") or a font of the device's own: no faces;
  - a font Plantoir carries: support/webfonts/, made once by
    support/webfonts/make_webfonts.py;
  - any other name (typed by a teacher): downloaded from Google ONCE, by the
    build, into .font-cache beside the course's built sites, and put in the
    site from there. With no network and no kept copy the site uses each
    device's own font until the next build online, and the build says so.

A face is the block Google's own stylesheet gives for the exact request Quartz
made for that role, with only its address changed, so a page is set in the
same families, weights, styles and character ranges as before. The files are
the ones Google serves to Windows: the only set that keeps the hinting Windows
draws small text with, which a Mac ignores.
"""

import concurrent.futures
import hashlib
import json
import os
import re
import shutil
import threading
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

import contracts
import https_trust
import toolchain_paths

WEBFONTS_FOLDER = "webfonts"
CACHE_FOLDER = ".font-cache"
STATIC_FOLDER = "fonts"
STYLESHEET = "fonts.css"
MANIFEST = "webfonts.json"
ROLES = ("header", "body", "code")

# What Quartz 4.5.0 asked Google for in each role (util/theme.ts,
# formatFontSpecification).
ROLE_REQUESTS = {
    "header": "wght@400;700",
    "body": "ital,wght@0,400;0,600;1,400;1,600",
    "code": "wght@400;600",
}
STYLESHEET_ADDRESS = "https://fonts.googleapis.com/css2"
FACE_HOST = "fonts.gstatic.com"
BROWSER = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:132.0) Gecko/20100101 Firefox/132.0"
TIMEOUT_SECONDS = 15
MOST_BYTES_IN_ONE_FILE = 10_000_000
DOWNLOADS_AT_ONCE = 8

FACE_BLOCK = re.compile(r"@font-face\s*\{[^}]*\}")
FACE_ADDRESS = re.compile(r"url\(\s*['\"]?([^)'\"\s]+)['\"]?\s*\)")
FACE_FILE = re.compile(r"[0-9a-f]{20}\.woff2")


class NotReachable(Exception):
    """Google could not be asked, or did not answer properly."""


class NoSuchFont(Exception):
    """Google answered that it has no font of this name."""


def rules(*keys):
    return contracts.section("shared-rules", "siteFonts", *keys)


# ---- Which fonts need faces -------------------------------------------------

def is_the_devices_own(name: str) -> bool:
    """A stack, an empty name, or a family every device has for itself."""
    plain = name.strip()
    if plain == "" or "," in plain:
        return True
    return plain.strip("\"'").lower() in rules("deviceFamilies")


def shown_name(name: str) -> str:
    """The name on one line of the build's own words."""
    printable = ""
    for character in name.strip():
        if character.isprintable():
            printable += character
    if len(printable) > 60:
        printable = printable[:59] + "…"
    return printable


# ---- Reading and asking for faces -------------------------------------------

def file_name_of(data: bytes) -> str:
    """A face is named by its own SHA-256, so a changed file has another name."""
    return hashlib.sha256(data).hexdigest()[:20] + ".woff2"


def ask(address: str) -> bytes:
    request = urllib.request.Request(address, headers={"User-Agent": BROWSER})
    try:
        with https_trust.open_address(request, timeout=TIMEOUT_SECONDS) as answer:
            data = answer.read(MOST_BYTES_IN_ONE_FILE + 1)
    except urllib.error.HTTPError as error:
        if error.code in (400, 404):
            raise NoSuchFont(address) from error
        raise NotReachable(f"{address} answered {error.code}") from error
    except (OSError, ValueError) as error:
        raise NotReachable(str(error)) from error
    if len(data) > MOST_BYTES_IN_ONE_FILE:
        raise NotReachable(f"{address} is larger than expected")
    return data


def stylesheet_for(name: str, role: str, ask_for=ask) -> str:
    """Google's stylesheet for one font in one role. A font without the
    role's weights or italics is asked for with what it has."""
    family = urllib.parse.quote(name.strip())
    last_error = None
    for request in (":" + ROLE_REQUESTS[role], ":wght@400;700", ""):
        address = f"{STYLESHEET_ADDRESS}?family={family}{request}&display=swap"
        try:
            return ask_for(address).decode("utf-8")
        except NoSuchFont as error:
            last_error = error
    raise last_error


def faces_of(name: str, role: str, ask_for=ask) -> tuple:
    """(blocks, files): the @font-face blocks naming only files beside them,
    and those files' bytes by name."""
    sheet = stylesheet_for(name, role, ask_for)
    blocks = FACE_BLOCK.findall(sheet)
    addresses = []
    for block in blocks:
        found = FACE_ADDRESS.findall(block)
        if len(found) != 1 or urllib.parse.urlsplit(found[0]).scheme != "https" \
                or urllib.parse.urlsplit(found[0]).hostname != FACE_HOST:
            raise NotReachable("the font's stylesheet is not in the expected shape")
        if found[0] not in addresses:
            addresses.append(found[0])
    if not blocks:
        raise NotReachable("the font's stylesheet names no faces")
    names = {}
    files = {}
    with concurrent.futures.ThreadPoolExecutor(DOWNLOADS_AT_ONCE) as pool:
        for address, data in zip(addresses, pool.map(ask_for, addresses)):
            if not data.startswith(b"wOF2"):
                raise NotReachable(f"{address} is not a font file")
            names[address] = file_name_of(data)
            files[names[address]] = data
    local_blocks = []
    for block in blocks:
        address = FACE_ADDRESS.search(block).group(1)
        local_blocks.append(FACE_ADDRESS.sub(f"url({names[address]})", block, count=1))
    return local_blocks, files


def read_faces(folder: Path, role: str):
    """(blocks, files) from a folder holding <role>.css and its files, or None
    when it is not all there. Every file is checked against its own name."""
    try:
        blocks = FACE_BLOCK.findall((folder / f"{role}.css").read_text(encoding="utf-8"))
        files = {}
        for block in blocks:
            name = FACE_ADDRESS.search(block).group(1)
            if not FACE_FILE.fullmatch(name):
                return None
            if name not in files:
                data = (folder / name).read_bytes()
                if file_name_of(data) != name:
                    return None
                files[name] = data
    except (OSError, UnicodeError, AttributeError):
        return None
    return (blocks, files) if blocks else None


def write_faces(folder: Path, role: str, blocks: list, files: dict) -> None:
    """The files first and the stylesheet last, each moved into place whole:
    two sections of a course may build at once."""
    folder.mkdir(parents=True, exist_ok=True)
    contents = dict(files)
    contents[f"{role}.css"] = ("\n".join(blocks) + "\n").encode("utf-8")
    for name, data in contents.items():
        temporary = folder / f".{name}.{os.getpid()}.{threading.get_ident()}.tmp"
        try:
            temporary.write_bytes(data)
            os.replace(temporary, folder / name)
        finally:
            temporary.unlink(missing_ok=True)


# ---- The site's own stylesheet ----------------------------------------------

def slug_of(name: str) -> str:
    """A folder name for a font a teacher typed: letters and digits, and a
    piece of the name's hash, so no two names share one."""
    plain = re.sub(r"[^a-z0-9]+", "-", name.strip().lower()).strip("-")[:40]
    return f"{plain or 'font'}-{hashlib.sha256(name.strip().encode('utf-8')).hexdigest()[:8]}"


def _downloaded_faces(name: str, role: str, cache_root, ask_for, say):
    """The kept copy of a font Plantoir does not carry, downloading it the
    first time. None when there is no copy to be had."""
    folder = Path(cache_root) / slug_of(name)
    kept = read_faces(folder, role)
    if kept is not None:
        return kept
    try:
        blocks, files = faces_of(name, role, ask_for)
    except NoSuchFont:
        say("noSuchFont", name)
        return None
    except NotReachable:
        say("notDownloaded", name)
        return None
    try:
        write_faces(folder, role, blocks, files)
    except OSError:
        pass  # Not kept, so asked for again next time; this site has it.
    say("downloaded", name)
    return blocks, files


def install(output_dir, typography: dict, cache_root, support_dir=None, ask_for=ask, printer=print) -> dict:
    """
    Write quartz/static/fonts for a section whose fonts are `typography`
    ({"header", "body", "code"}): fonts.css and each font's faces and licence
    in a folder of its own. Always writes fonts.css, empty when every font is
    the device's own, because every page links it. Removes what an earlier
    choice left. Answers {font name: folder} for the fonts the site carries.
    """
    support = Path(support_dir) if support_dir is not None else toolchain_paths.SUPPORT_DIR
    webfonts = support / WEBFONTS_FOLDER
    try:
        carried = json.loads((webfonts / MANIFEST).read_text(encoding="utf-8"))["families"]
    except (OSError, ValueError, KeyError):
        carried = {}
    said = set()

    def say(word: str, name: str) -> None:
        if (word, name) not in said:
            said.add((word, name))
            printer(rules("words", word).replace("{font}", shown_name(name)))

    wanted = {}
    sheet = ["/* This site's own fonts (Plantoir). Each folder holds one font and its licence. */"]
    fonts_here = {}
    for role in ROLES:
        name = str(typography.get(role) or "").strip()
        if is_the_devices_own(name):
            continue
        if name in carried:
            folder = carried[name]["folder"]
            faces = read_faces(webfonts / folder, role)
            if faces is None:
                say("missing", name)
                continue
            licence = carried[name]["licence"]
            wanted[f"{folder}/{licence}"] = (webfonts / folder / licence).read_bytes()
        else:
            folder = slug_of(name)
            faces = _downloaded_faces(name, role, cache_root, ask_for, say)
            if faces is None:
                continue
            specimen = "https://fonts.google.com/specimen/" + urllib.parse.quote_plus(name)
            wanted[f"{folder}/README.txt"] = (
                f"{shown_name(name)}, downloaded unchanged from Google Fonts.\n"
                f"Its authors and its licence: {specimen}/license\n").encode("utf-8")
        blocks, files = faces
        fonts_here[name] = folder
        for file_name, data in files.items():
            wanted[f"{folder}/{file_name}"] = data
        for block in blocks:
            placed = FACE_ADDRESS.sub(lambda found: f"url({folder}/{found.group(1)})", block, count=1)
            if placed not in sheet:
                sheet.append(placed)
    wanted[STYLESHEET] = ("\n".join(sheet) + "\n").encode("utf-8")

    target = Path(output_dir) / "quartz" / "static" / STATIC_FOLDER
    for relative, data in wanted.items():
        destination = target / relative
        if destination.is_file() and destination.read_bytes() == data:
            continue
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_bytes(data)
    for existing in sorted(target.rglob("*"), reverse=True):
        if existing.is_file() and existing.relative_to(target).as_posix() not in wanted:
            existing.unlink()
        elif existing.is_dir() and not any(existing.iterdir()):
            shutil.rmtree(existing)
    return fonts_here
