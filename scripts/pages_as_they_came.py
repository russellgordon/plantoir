#!/usr/bin/env python3
"""
Which pages of a course are still as Plantoir wrote them (#1194, piece S).

A tip about something written on a page stays away once the teacher has used
it. A page Plantoir itself put there (a ready-made course's, the example
course's, a new course's starting pages) does not count as use until the
teacher or an assistant changes it (contracts/shared-rules.json ->
tips.subjectTips.usedInPages.asItCame). So each time setup writes a page it
adds a DIGEST of it to one small file in the course's own folder, and a page
is as it came while its digest is still in that file.

The file's place and shape, and the cases this module and both apps run, are
contracts/file-formats.json -> pagesAsTheyCame. The reasons, and what was
rejected, are in documentation/04-course-setup.md, "Which pages are still as
they came (#1194)".

Only digests are kept: no name, no title and no word of a page.

Stdlib only, so scripts/test_pages_as_they_came.py runs anywhere.
"""
import hashlib
import json
import os
import re
from pathlib import Path

import page_visibility

# Inside the course's own folder, beside timetable/ and planning/.
RECORD_PATH = ".internal/pages-as-they-came.json"

# The settings a tip can be about, in the order they are hashed. One that is
# off, or absent, adds nothing to what is hashed: a setting added here later
# leaves the digest of every page without it exactly as it was.
SETTINGS_THAT_COUNT = ("printable", "codeRunner")

_BYTE_ORDER_MARK = b"\xef\xbb\xbf"
_DIGEST = re.compile(r"[0-9a-f]{64}")
_FENCE = re.compile(r"-{3,}[ \t]*")


def digest_of(page: bytes) -> str | None:
    """A page's digest, or None for a page that is not UTF-8 text."""
    if page.startswith(_BYTE_ORDER_MARK):
        page = page[len(_BYTE_ORDER_MARK):]
    try:
        text = page.decode("utf-8")
    except UnicodeDecodeError:
        return None
    # Windows writes CRLF, and a page may hold either or both. These two are
    # the only line ends: str.splitlines() would also split at U+2028, a
    # form feed and others, which are part of the text.
    text = text.replace("\r\n", "\n").replace("\r", "\n")
    settings, body = _settings_and_body(text)
    hashed = ""
    for name in SETTINGS_THAT_COUNT:
        if _is_on(name, settings):
            hashed += name + ": true\n"
    # The empty line is always there and the body never starts with one, so a
    # setting and a body that spells one cannot be mistaken for each other.
    hashed += "\n" + body.strip("\n")
    return hashlib.sha256(hashed.encode("utf-8")).hexdigest()


def is_as_it_came(page: bytes, digests: set) -> bool:
    digest = digest_of(page)
    return digest is not None and digest in digests


def digests_in(record: bytes | None) -> set:
    """The digests a record holds. No record, or one that cannot be made
    sense of, holds none: no page is known to be as it came."""
    if record is None:
        return set()
    try:
        whole = json.loads(record.decode("utf-8"))
    except (UnicodeDecodeError, ValueError, RecursionError):
        return set()
    if not isinstance(whole, dict) or not isinstance(whole.get("digests"), list):
        return set()
    found = set()
    for entry in whole["digests"]:
        if isinstance(entry, str) and _DIGEST.fullmatch(entry):
            found.add(entry)
    return found


def record_text(digests: set) -> str:
    """The file, spelled the one way both apps spell it too."""
    lines = []
    for digest in sorted(digests):
        lines.append(f'    "{digest}"')
    return '{\n  "digests": [\n' + ",\n".join(lines) + "\n  ]\n}\n"


class Record:
    """
    What one run of setup wrote. Each page is noted as it is written, and
    `save` ADDS those digests to the course's record. Nothing is ever taken
    out: a page put back to what it was, by Undo, a backup or by hand, is as
    it came again.
    """

    def __init__(self, course_path):
        self.place = Path(course_path) / RECORD_PATH
        self.new_digests = set()

    def wrote(self, page_path) -> None:
        """A file Plantoir has just written; one that is not a page is passed over."""
        page_path = Path(page_path)
        if page_path.suffix.lower() != ".md":
            return
        try:
            page = page_path.read_bytes()
        except OSError:
            return
        self._note(page)

    def wrote_text(self, text: str) -> None:
        self._note(text.encode("utf-8"))

    def _note(self, page: bytes) -> None:
        digest = digest_of(page)
        if digest is not None:
            self.new_digests.add(digest)

    def save(self) -> None:
        """
        Add what was written to the record. A record that cannot be kept
        never stops setup and is not said: all it costs is a tip that stays
        away. One that is there but cannot be opened is left as it is, never
        replaced by a smaller one.
        """
        temporary = self.place.with_name(f".{self.place.name}.{os.getpid()}.tmp")
        try:
            try:
                before = self.place.read_bytes()
            except FileNotFoundError:
                before = None
            known = digests_in(before)
            if self.new_digests <= known:
                return
            self.place.parent.mkdir(parents=True, exist_ok=True)
            temporary.write_bytes(record_text(known | self.new_digests).encode("utf-8"))
            os.replace(temporary, self.place)
        except OSError:
            try:
                temporary.unlink()
            except OSError:
                pass


def _settings_and_body(text: str) -> tuple:
    """
    The lines of the page's settings, and the text below them. The same block
    both apps find (PageVisibilityReader.fenceIndices): blank lines may come
    before it, the opening dashes may be indented and the closing ones may
    not. A block that never closes is no block, and the whole page is text.
    """
    lines = text.split("\n")
    opening = 0
    while opening < len(lines) and lines[opening].strip(" \t") == "":
        opening += 1
    if opening == len(lines) or not _FENCE.fullmatch(lines[opening].strip(" \t")):
        return [], text
    for closing in range(opening + 1, len(lines)):
        if _FENCE.fullmatch(lines[closing]):
            return lines[opening + 1:closing], "\n".join(lines[closing + 1:])
    return [], text


def _is_on(name: str, settings: list) -> bool:
    """
    Whether a setting is true, as file-formats.json -> pageOptIns reads it:
    one of YAML 1.1's nine spellings of yes, without quotes. The last line
    that names the key wins, as it does in the build.
    """
    key = re.compile(rf"(?:{name}|\"{name}\"|'{name}')[ \t]*:(?=[ \t]|$)(.*)")
    on = False
    for index, line in enumerate(settings):
        match = key.fullmatch(line)
        if match is None:
            continue
        next_line = None
        for below in settings[index + 1:]:
            if page_visibility.trim(below) != "" and not page_visibility.is_comment_line(below):
                next_line = below
                break
        scalar = page_visibility.read_scalar(match.group(1), next_line)
        on = scalar is not None and not scalar[1] and scalar[0] in page_visibility.YAML_TRUE
    return on
