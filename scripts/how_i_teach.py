#!/usr/bin/env python3
"""
The teacher's "How I Teach" page, and the rule that keeps it off the website.

GitHub #209, decided by Russell on 2026-09-26: each course may have ONE page,
`How I Teach.md` at the top of the course folder, that says how the course is
taught. The teacher writes it in Obsidian, or an outside assistant drafts it
from the course's own pages and saves it once the teacher agrees; both outside
doors ask the session to read it. It is NEVER on the website. The whole rule,
with what was measured and what was rejected, is
`contracts/shared-rules.json` -> `howITeachPage`.

**The location is the guarantee, not `publish: false`.** Measured before this
module existed: a page with this name at the top of a course, and at the top of
a section folder, was discovered, copied to the top of the site's content and
published — a page typed in Obsidian carries no frontmatter, and a later
`publishForSection<N>: true` beats `publish: false` anyway
(`file-formats.json` -> `pageVisibility`). So `build_site.py` asks here at four
points, every build: discovery, the preflight write-back, the lists the copy
loops read, and a final sweep of the merged content.

Deliberately stdlib only, so `test_how_i_teach.py` runs on Windows' Python
suite, which has no python-frontmatter.

**The copies Undo keeps, too** (`shared-rules.json` -> `keptByUndoOffTheWebsite`,
#1068, rulings 211.11 and 218.1). When another program holds a page's place, Undo
keeps the other version beside it as "index (kept by Undo).md", and a folder as
"Unit 1 (kept by Undo)". Such a file is never on the website, whatever page it is
a version of and whichever folder it is in; nor is such a folder, with everything
in it. The rule is in this module because the build asks both questions at the
same points.
"""
import json
import re
import unicodedata
from pathlib import Path

import contracts
import machine_line

# The fallback is only for a contract that cannot be read at all — the build
# would already have stopped for other reasons by then — and a test pins it to
# the contract's own value, so the two cannot drift apart quietly.
_FALLBACK_FILE_NAME = "How I Teach.md"
_FALLBACK_KEPT_OFF_LINE = (
    "🔒 Kept your How I Teach page off the website — it is for you and your "
    "assistant. If you meant students to see it, give it another name."
)
_FALLBACK_LOOK_ALIKE_LINE = (
    "📝 “{name}” will be on the website like any other page. Only a page named "
    "exactly “How I Teach”, at the top of the course folder, is kept off it."
)
_FALLBACK_MARKER_PREFIX = "PLANTOIR_KEPT_OFF:"
_FALLBACK_KEPT_BY_UNDO_LINE = (
    "🔒 A page or folder whose name ends in “(kept by Undo)” is never put on a class "
    "website. It stays in your folder."
)
_FALLBACK_KEPT_BY_UNDO_PREFIX = "PLANTOIR_KEPT_BY_UNDO:"

# The names UndoSwap.visibleName gives: `<name> (kept by Undo)`, then
# `<name> (kept by Undo) 2` and on, the words before the file's extension.
# Matched against a FOLDED name.
_KEPT_BY_UNDO = re.compile(r".+ \(kept by undo\)(?: (?:[2-9]|[1-9][0-9]+))?(?:\.[^. ]+)?", re.DOTALL)
# A folder has no extension: its words are at the very end of its name.
_FOLDER_KEPT_BY_UNDO = re.compile(r".+ \(kept by undo\)(?: (?:[2-9]|[1-9][0-9]+))?", re.DOTALL)


def _rule(*keys, fallback):
    """One value out of `shared-rules.json` -> `howITeachPage`."""
    try:
        value = contracts.section("shared-rules", "howITeachPage", *keys)
    except Exception:
        return fallback
    if isinstance(fallback, str) and not isinstance(value, str):
        return fallback
    return value


def file_name() -> str:
    """The page's name, as the contract spells it."""
    return _rule("fileName", fallback=_FALLBACK_FILE_NAME)


def folded(name: str) -> str:
    """
    A name as the rule compares it: NFC, then ONLY A-Z folded to a-z.

    Not `str.casefold()`. Python's case folding and Swift's `lowercased()`
    disagree on a handful of letters, and this rule has two implementations
    that must never disagree about a name. The page's name is ASCII, so
    folding only ASCII costs nothing and makes the two provably the same
    (`howITeachPage.matching`).
    """
    normalised = unicodedata.normalize("NFC", name)
    letters = []
    for character in normalised:
        if "A" <= character <= "Z":
            letters.append(chr(ord(character) + 32))
        else:
            letters.append(character)
    return "".join(letters)


def is_the_how_i_teach_page(name: str) -> bool:
    """Whether one file NAME (not a path) is the page. Nothing is trimmed."""
    return folded(name) == folded(file_name())


def is_a_version_kept_by_undo(name: str) -> bool:
    """
    Whether one file NAME is another program's version of the page, kept
    beside it when both saved at once: "How I Teach (kept by Undo).md", then
    "How I Teach (kept by Undo) 2.md" and on (`howITeachPage.keptByUndo`,
    #1068). The same private page, so it is kept off the website too.
    """
    stem = folded(file_name())
    if stem.endswith(".md"):
        stem = stem[:-3]
    start = stem + " (kept by undo)"
    lowered = folded(name)
    if not lowered.startswith(start) or not lowered.endswith(".md"):
        return False
    rest = lowered[len(start):-3]
    if rest == "":
        return True
    digits = rest[1:]
    if not rest.startswith(" ") or digits == "" or digits == "1" or digits.startswith("0"):
        return False
    return all("0" <= character <= "9" for character in digits)


def is_a_copy_kept_by_undo(name: str) -> bool:
    """
    Whether one file NAME is any copy Undo keeps under a visible name:
    "index (kept by Undo).md", "Unit 1, Day 3 (kept by Undo) 2.md"
    (`keptByUndoOffTheWebsite`, #1068, ruling 211.11). For files only:
    `is_a_folder_kept_by_undo` is the question about a folder.
    """
    return _KEPT_BY_UNDO.fullmatch(folded(name)) is not None


def is_a_folder_kept_by_undo(name: str) -> bool:
    """
    Whether one folder NAME is a folder Undo keeps under a visible name:
    "Unit 1 (kept by Undo)", "Unit 1 (kept by Undo) 2" (ruling 218.1). Off
    the website with everything in it, so nobody looks at the names inside.
    """
    return _FOLDER_KEPT_BY_UNDO.fullmatch(folded(name)) is not None


def is_in_what_undo_keeps(relative_path: str) -> bool:
    """
    Whether a FILE's path relative to the course folder is a copy Undo keeps,
    or is anywhere inside a folder Undo keeps. The "— Edited" fingerprint's
    rule 3 asks it (`section_fingerprint.py`, ruling 218.4).
    """
    parts = relative_path.replace("\\", "/").split("/")
    for folder_name in parts[:-1]:
        if is_a_folder_kept_by_undo(folder_name):
            return True
    return is_a_copy_kept_by_undo(parts[-1])


def is_how_i_teach_or_its_version(name: str) -> bool:
    """The page itself, or a version of it kept by Undo: what the build's
    How I Teach sentence and marker speak of."""
    return is_the_how_i_teach_page(name) or is_a_version_kept_by_undo(name)


def is_kept_off_the_website(name: str) -> bool:
    """Whether a file at the TOP of the course or of a section is kept off:
    the How I Teach page, or any copy kept by Undo. Inside a folder only the
    second is asked (`is_a_copy_kept_by_undo`)."""
    return is_the_how_i_teach_page(name) or is_a_copy_kept_by_undo(name)


def looks_like_the_page(name: str) -> bool:
    """
    A `.md` name that starts like the page and is NOT it — "How I Teach 1.md",
    "How I teach ICS4U.md". Such a page is published like any other, and the
    build says so, because a teacher who meant it to be private is otherwise
    told nothing.
    """
    if is_kept_off_the_website(name):
        return False
    lowered = folded(name)
    if not lowered.endswith(".md"):
        return False
    stem = folded(file_name())
    if stem.endswith(".md"):
        stem = stem[:-3]
    return lowered.startswith(stem)


def is_reserved_place(relative_path: str) -> bool:
    """
    Whether a path relative to the COURSE folder is one the build keeps off
    the site: the page at the top of the course, or at the top of a section
    folder (`section<N>/`), which the build copies to the same place.
    """
    parts = relative_path.replace("\\", "/").split("/")
    if len(parts) == 1:
        return is_the_how_i_teach_page(parts[0])
    if len(parts) == 2:
        folder = parts[0]
        # ASCII digits only, as the app checks — `str.isdigit` would also
        # accept other scripts' digits, which Swift's check does not.
        digits = folder[len("section"):]
        is_a_section = (folder.startswith("section") and len(digits) > 0
                        and all("0" <= character <= "9" for character in digits))
        return is_a_section and is_the_how_i_teach_page(parts[1])
    return False


def keep_off_the_site(names) -> tuple:
    """(kept, dropped): a copy list with the page taken out, and what was."""
    kept = []
    dropped = []
    for name in names or []:
        if is_kept_off_the_website(str(name)):
            dropped.append(name)
        else:
            kept.append(name)
    return kept, dropped


def without_folders_kept_by_undo(names) -> list:
    """A list of folders without the ones kept by Undo."""
    kept = []
    for name in names or []:
        if not is_a_folder_kept_by_undo(str(name)):
            kept.append(name)
    return kept


def how_i_teach_at_the_top(folder: Path) -> bool:
    """Whether the page, or a version of it, is directly inside one folder."""
    for name in pages_at_the_top(folder):
        if is_how_i_teach_or_its_version(name):
            return True
    return False


def copies_kept_by_undo_at_the_top(folder: Path) -> int:
    """How many files and folders kept by Undo are directly inside one
    folder, without the How I Teach page's own, which has a sentence of its
    own. A folder is one, whatever is in it."""
    count = 0
    for name in pages_at_the_top(folder):
        if not is_how_i_teach_or_its_version(name):
            count += 1
    try:
        for entry in folder.iterdir():
            # A hidden folder is never part of a site, kept by Undo or not.
            if entry.is_dir() and not entry.name.startswith(".") and is_a_folder_kept_by_undo(entry.name):
                count += 1
    except OSError:
        pass
    return count


def leaving_out_copies_kept_by_undo(folder: str, names: list) -> list:
    """`shutil.copytree`'s `ignore`: the files and folders kept by Undo in one
    folder. A folder left out is never gone into."""
    left_out = []
    for name in names:
        if (Path(folder) / name).is_dir():
            is_kept = is_a_folder_kept_by_undo(name)
        else:
            is_kept = is_a_copy_kept_by_undo(name)
        if is_kept:
            left_out.append(name)
    return left_out


def pages_at_the_top(folder: Path) -> list:
    """The files directly inside one folder that are kept off the website
    (`is_kept_off_the_website`), by their real names."""
    found = []
    try:
        for entry in sorted(folder.iterdir()):
            if entry.is_file() and is_kept_off_the_website(entry.name):
                found.append(entry.name)
    except OSError:
        pass
    return found


def look_alikes_at_the_top(folder: Path) -> list:
    """Pages directly inside one folder whose names look like the page."""
    found = []
    try:
        for entry in sorted(folder.iterdir()):
            if entry.is_file() and looks_like_the_page(entry.name):
                found.append(entry.name)
    except OSError:
        pass
    return found


def remove_from_content_root(content_root: Path) -> list:
    """
    The final sweep: delete any file kept off the website from the TOP of the
    merged content, and return the names removed.

    The top level only, never recursively — a How I Teach page inside a
    folder is an ordinary page (`nameCases`), a copy kept by Undo inside one
    was never copied (`leaving_out_copies_kept_by_undo`), and `Media` in here
    is the teacher's own folder, linked. The merged content is the
    build's own copy, rebuilt from scratch seconds earlier, never the
    teacher's folder.
    """
    removed = []
    for name in pages_at_the_top(content_root):
        try:
            (content_root / name).unlink()
            removed.append(name)
        except OSError:
            pass
    return removed


def kept_off_the_website_line() -> str:
    return _rule("keptOffTheWebsiteLine", fallback=_FALLBACK_KEPT_OFF_LINE)


def look_alike_line(name: str) -> str:
    stem = name[:-3] if folded(name).endswith(".md") else name
    return _rule("lookAlikeLine", fallback=_FALLBACK_LOOK_ALIKE_LINE).replace("{name}", stem)


def marker_prefix() -> str:
    return _rule("keptOffMarker", "prefix", fallback=_FALLBACK_MARKER_PREFIX)


def announce(course: str, section_number: int, found_here: bool, look_alikes: list,
             dropped_places: list, printer=print) -> None:
    """
    What the build says about the page: one line when a page with the name is
    at the top of the course or of this section; one line per look-alike;
    and the machine-readable `PLANTOIR_KEPT_OFF:` line only when a page the
    course's settings had LISTED was dropped — the case where a page earlier
    builds published is now kept off (`howITeachPage.keptOffMarker`).
    """
    if found_here or dropped_places:
        printer(kept_off_the_website_line())
    for name in look_alikes:
        printer(look_alike_line(name))
    if not dropped_places:
        return
    # At most machineLineLength.maxCharacters (#666), as PLANTOIR_DATED: is.
    printer(machine_line.listed(marker_prefix(), {"course": course, "section": section_number},
                                "pages", dropped_places))


def announce_copies_kept_by_undo(course: str, section_number: int, count: int, printer=print) -> None:
    """
    What the build says when it left files or folders kept by Undo off the website: one
    sentence, and one machine line carrying only how many there were, for the
    activity trail. Neither names one (`keptByUndoOffTheWebsite`).
    """
    if count <= 0:
        return
    printer(kept_by_undo_line())
    printer(_kept_by_undo_rule("marker", "prefix", fallback=_FALLBACK_KEPT_BY_UNDO_PREFIX) + " "
            + json.dumps({"course": course, "section": section_number, "count": count}, ensure_ascii=False))


def kept_by_undo_line() -> str:
    return _kept_by_undo_rule("line", fallback=_FALLBACK_KEPT_BY_UNDO_LINE)


def _kept_by_undo_rule(*keys, fallback):
    """One value out of `shared-rules.json` -> `keptByUndoOffTheWebsite`."""
    try:
        value = contracts.section("shared-rules", "keptByUndoOffTheWebsite", *keys)
    except Exception:
        return fallback
    if not isinstance(value, str):
        return fallback
    return value


def place_in_the_course(name: str, section_folder: str = "") -> str:
    """A dropped page's place in the course folder, without `.md`."""
    stem = name[:-3] if folded(name).endswith(".md") else name
    if section_folder:
        return f"{section_folder}/{stem}"
    return stem
