#!/usr/bin/env python3
"""
A course's name, cleaned where it is read (GitHub #780).

`course_config.json` -> `course_name` is a JSON string, and JSON can carry any
code point as `\\uXXXX`: a NUL, a line break, an escape, a right-to-left
override. No such character is ever meant in a course's name, and each one
does harm somewhere it is shown: a NUL cuts a label short, a line break splits
one line into two, ESC starts a terminal escape sequence, and U+202E makes the
name read differently from what is stored.

The rule is `contracts/shared-rules.json` -> `courseNameCharacters`, and the
macOS app (`OneLineText` and `CourseName` in Swift) and the Windows app apply
the same one. It works on code points, which is what a Python `str` holds, so
an emoji or an accented letter is never split:

  * C0 controls U+0000 to U+001F (tab and line breaks included), DEL U+007F,
    the C1 controls U+0080 to U+009F and the line and paragraph separators
    U+2028 and U+2029 each become ONE space;
  * the bidirectional embeddings, overrides and isolates, U+202A to U+202E and
    U+2066 to U+2069, are removed;
  * everything else is kept on purpose: the zero-width joiner and non-joiner,
    the left-to-right, right-to-left and Arabic letter marks, the zero-width
    space, the soft hyphen, combining marks, every non-breaking space.

Nothing is trimmed and nothing is collapsed here; a caller that wants the ends
trimmed (`computed_landing_title`, below) trims after cleaning.

The ranges are written out in code rather than read from the contract at run
time, the same as in Swift, and `scripts/test_course_names.py` pins them to
the contract, so a change to one without the other fails a test.
"""
import json

import class_pages
import toolchain_paths

# The two lists the apps read (`CourseNameCatalog` on both platforms). No code
# is in both.
LOOKUP_FILES = ("ontario_secondary_courses.json", "british_columbia_secondary_courses.json")


def is_spaced_out(code_point: int) -> bool:
    """Whether the character at `code_point` becomes one space."""
    if code_point <= 0x1F:
        return True
    if code_point == 0x7F:
        return True
    if 0x80 <= code_point <= 0x9F:
        return True
    if code_point == 0x2028 or code_point == 0x2029:
        return True
    return False


def is_removed(code_point: int) -> bool:
    """Whether the character at `code_point` is taken out altogether."""
    if 0x202A <= code_point <= 0x202E:
        return True
    if 0x2066 <= code_point <= 0x2069:
        return True
    return False


def cleaned(name: str) -> str:
    """`name` with the rule applied: no trimming, no collapsing."""
    kept = []
    for character in name:
        code_point = ord(character)
        if is_removed(code_point):
            continue
        if is_spaced_out(code_point):
            kept.append(" ")
        else:
            kept.append(character)
    return "".join(kept)


def short_title_for_code(code):
    """The short title a known course code has, or None for a code in no list.

    The apps' own lookup (`CourseNameCatalog.defaultName`;
    `contracts/course-management.json` -> `defaultCourseName`): the code
    trimmed and in capitals, and only an entry holding both of its names. A
    list that is missing or cannot be read knows no code, so a build goes on.
    """
    normalized = str(code or "").strip().upper()
    if not normalized:
        return None
    for file_name in LOOKUP_FILES:
        try:
            with open(toolchain_paths.SUPPORT_DIR / file_name, encoding="utf-8") as handle:
                entries = json.load(handle)
        except (OSError, ValueError):
            continue
        entry = entries.get(normalized) if isinstance(entries, dict) else None
        if not isinstance(entry, dict):
            continue
        short = entry.get("short_name")
        if isinstance(short, str) and isinstance(entry.get("formal_name"), str):
            return short
    return None


def name_shown(name, code):
    """What a course is called wherever its name is shown: its name, or while
    it has none the short title looked up for a known code, else the code
    (`contracts/course-management.json` -> `defaultCourseName.whenEmptied`)."""
    kept = cleaned(str(name or "")).strip()
    if kept:
        return kept
    code_alone = str(code or "").strip()
    return short_title_for_code(code_alone) or code_alone


GRADE_LABELS = {"1": "Grade 9", "2": "Grade 10", "3": "Grade 11", "4": "Grade 12"}


def get_grade_label(course_code: str) -> str:
    """
    Derive the grade label from a course code across jurisdictions.
    Supports Ontario (4th char 1-4) and BC (trailing 09, 10, 11, 12).
    """
    trimmed = (course_code or "").strip()
    if not trimmed:
        return ""
    if trimmed.endswith("09") or trimmed.endswith("-09"):
        return "Grade 9"
    if trimmed.endswith("10") or trimmed.endswith("-10"):
        return "Grade 10"
    if trimmed.endswith("11") or trimmed.endswith("-11"):
        return "Grade 11"
    if trimmed.endswith("12") or trimmed.endswith("-12"):
        return "Grade 12"
    if len(trimmed) >= 4 and trimmed[3].isdigit():
        return GRADE_LABELS.get(trimmed[3], "Grade ?")
    return ""


def is_a_club(cfg: dict, course_code: str) -> bool:
    """Whether a course is a club, as both apps tell one
    (`contracts/shared-rules.json` -> `clubShortLabel.shownWhen.isAClub`):
    recorded as one, by "This is a club", or by its code
    (`contracts/course-management.json` -> `courseCode.clubDetection`): in no
    list of courses, four characters or more, and the fourth no digit."""
    if class_pages.scheme_from_config(cfg) == class_pages.NUMBERED_SCHEME:
        return True
    trimmed = (course_code or "").strip()
    if len(trimmed) < 4 or trimmed[3].isdigit():
        return False
    return short_title_for_code(trimmed) is None


def resolve_show_grade_in_title(cfg, section_number):
    """Per-section, like the section marker; defaults on. An older config
    that stored one course-wide boolean is honoured."""
    raw = cfg.get("show_grade_in_title", True)
    if isinstance(raw, dict):
        return bool((raw.get("sections") or {}).get(f"section{section_number}", True))
    return bool(raw)


def grade_switch_for_an_added_section(cfg: dict, adding: int) -> bool | None:
    """What to save about the grade for a section added to the course `cfg`
    describes: False when every section it has is saved as off, as a new
    club's are, and otherwise None, for nothing
    (`contracts/shared-rules.json` -> `wizard.clubToggle.gradeInTitle.addingASection`)."""
    switches = cfg.get("show_grade_in_title")
    saved = switches.get("sections") if isinstance(switches, dict) else None
    sections = cfg.get("section_numbers")
    if not isinstance(saved, dict) or not isinstance(sections, list) or not sections:
        return None
    if adding in sections or f"section{adding}" in saved:
        return None
    for number in sections:
        if saved.get(f"section{number}") is not False:
            return None
    return False


def computed_landing_title(cfg, section_number, show_marker):
    """
    The landing page's title, computed from the CURRENT settings at build
    time — never baked in at scaffold time. This is what makes a course
    rename reach the site, makes the grade a switch (show_grade_in_title,
    default on), and keeps the grade from doubling when the course name
    already carries one ("Computer Science, Grade 12, U").
    """
    # Cleaned before it is trimmed (#780): a NUL, a line break or a
    # right-to-left override in the name never reaches the site title, the
    # front page heading or a printed page's footer. A course with no name
    # has the name `name_shown` gives, as Course Settings and its previews
    # show (#986). The sharing card has this same title (social_card.py).
    name = name_shown(cfg.get("course_name"), cfg.get("course_code"))
    code = str(cfg.get("course_code") or "")
    # Deliberately literal: the switch alone decides. The app warns when
    # the name already carries the grade; what to do about it — edit the
    # name or turn the switch off — is the teacher's call, never guessed.
    prefix = ""
    grade_label = get_grade_label(code)
    if resolve_show_grade_in_title(cfg, section_number) and grade_label:
        prefix = f"{grade_label} "
    title = f"{prefix}{name}"
    if show_marker:
        title = f"{title}, Section {section_number}"
    return title
