import os
import json
import subprocess
from pathlib import Path

# The embeddable Python used by the native Windows runtime replaces
# sys.path wholesale (python311._pth), so the script's own folder must
# be added by hand before sibling imports. Harmless everywhere else.
import sys as _sys
_sys.path.insert(0, str(Path(__file__).resolve().parent))
import class_pages
import course_names
import machine_line
import markdown_code
import page_visibility
import pages_as_they_came
import toolchain_paths
import re
import sys
# The wizard's single-keypress reader. termios/tty are POSIX-only; running
# natively on Windows the same keys arrive through msvcrt instead, and the
# import must not sink the whole module (everything non-interactive in here
# is imported by the build machinery too).
try:
    import tty
    import termios
except ImportError:
    tty = None
    termios = None
    import msvcrt
from datetime import datetime, timezone, timedelta
import textwrap
import zipfile  # NEW: for backups
import argparse  # NEW: for --no-backup flag
import shutil   # NEW: needed for copying example course
import random   # NEW: for generating alternate example course code
import string   # NEW: for generating alternate example course code


# ---- Host OS signaling (injected) -------------------------------------------
_HOST_OS = "unknown"  # set from --host-os at runtime

def _is_windows(host_os: str) -> bool:
    return (host_os or "").lower() == "windows"

def graded_folders_for(manifest: dict, shared_folders: list, per_section_folders: list) -> list:
    """
    Which of this course's folders hold work that counts for marks.

    A payload or skeleton says so itself; anything else is worked out from the
    folders the course actually has, using the same rule the build has always
    applied — a folder whose name mentions tasks. So a brand-new course starts
    with exactly the marks it would have had before this key existed, written
    down explicitly instead of inferred every build.

    Writing it explicitly is safe HERE and only here: a new course has no marks
    to lose. Existing courses are deliberately left with no key at all, which is
    what tells the build to keep applying the historical rule — see
    contracts/shared-rules.json -> gradedFolders.absentIsNotEmpty.

    This reconciles a NEW course's pool only. A pool already saved in
    course_config.json is never passed through here: a re-run writes it back
    as it was (gradedFolders.rerunningSetup, #192).

    Whatever the source, the result is RECONCILED against the folder lists the
    course actually ends with: a declared name the teacher removed in the
    wizard is dropped, and a pool left with nothing is returned as `[]` — the
    honest "asked, and nothing counts" state, which the build then warns about
    (site_health `noGradedFolders`) rather than the absent key, which would
    read as "never asked" and match nothing just as silently.
    """
    actual_list = list(shared_folders or []) + list(per_section_folders or [])
    actual_folders = {str(name) for name in actual_list if name}
    actual_lookup = {str(name).lower(): str(name) for name in actual_list if name}
    if manifest and "graded_folders" in manifest:
        declared = manifest.get("graded_folders") or []
        reconciled = []
        for name in declared:
            if not name:
                continue
            target_name = None
            if str(name) in actual_folders:
                target_name = str(name)
            elif str(name).lower() in actual_lookup:
                target_name = actual_lookup[str(name).lower()]
            if target_name and target_name not in reconciled:
                reconciled.append(target_name)
        return reconciled
    found = []
    for name in actual_list:
        if name and "task" in str(name).lower() and str(name) not in found:
            found.append(str(name))
    return found


def saved_pool_without_malformed_entries(saved_pool: list) -> list:
    """
    A saved `graded_folders` list as a re-run writes it back (#192): every
    real folder name kept exactly as written — same spelling, same order,
    whether or not a folder of that name exists — with only the entries that
    cannot name a folder removed: null, an empty or blank string, anything
    that is not a string, and an exact repeat of a name already kept.

    Those only arise from a hand edit, and the re-run's old path (through
    graded_folders_for) cleaned them, so it still does. See
    contracts/shared-rules.json -> gradedFolders.rerunningSetup.
    """
    kept_names: list = []
    for entry in saved_pool:
        if not isinstance(entry, str):
            continue
        if entry.strip() == "":
            continue
        if entry in kept_names:
            continue
        kept_names.append(entry)
    return kept_names


def _cmd_example(script_base: str, course, section, host_os: str) -> str:
    """
    Returns OS-appropriate example command for preview/deploy.
    script_base: 'preview' or 'deploy'
    """
    if _is_windows(host_os):
        # Windows example: .\preview.bat ICS3U 1
        return f".\\{script_base}.bat {course} {section}"
    else:
        # mac/Linux example: ./preview.sh ICS3U 1
        return f"./{script_base}.sh {course} {section}"
# ----------------------------------------------------------------------------

# The factory defaults are deliberately school-neutral. One question
# (#891, "Grove-specific terminology") offers the names one school uses
# instead: Grove Time, SIC Drop-In Sessions and the College Board folder for
# AP courses. These four lists are the whole difference; the setting it
# writes keeps its older name, `use_lcs_terminology`.
TERMINOLOGY_QUESTION = "Use Grove-specific terminology?"

DEFAULT_SHARED_FOLDERS = [
    "Concepts", "Discussions", "Examples", "Exercises", "Media",
    "Ontario Curriculum", "Portfolios",
    "Recaps", "Setup", "Style", "Tasks", "Tutorials"
]

LCS_SHARED_FOLDERS = [
    "Concepts", "Discussions", "Examples", "Exercises", "Media",
    "Ontario Curriculum", "College Board Curriculum", "Portfolios",
    "Recaps", "Setup", "Style", "Tasks", "Tutorials"
]

DEFAULT_SHARED_FILES = [
    "Extra Help.md", "Learning Goals.md"
]

LCS_SHARED_FILES = [
    "SIC Drop-In Sessions.md", "Grove Time.md", "Learning Goals.md"
]

DEFAULT_PER_SECTION_FOLDERS = ["All Classes"]

DEFAULT_PER_SECTION_FILES = [
    "Private Notes.md", "Scratch Page.md", "Key Links.md"
]

# Pages that exist for the teacher's own eyes: they ship as drafts so they
# are never published, and stay that way unless the teacher flips them.
UNPUBLISHED_PER_SECTION_FILES = {"Private Notes.md", "Scratch Page.md"}


# The words YAML 1.1 reads as something other than text when written plain
# (`title: Yes` is a boolean), compared in lower case.
YAML_PLAIN_NON_TEXT_WORDS = {"true", "false", "yes", "no", "on", "off", "y", "n", "null", "~"}


def title_needs_quoting(name: str) -> bool:
    """
    Whether a folder's (or file's) name, written plain after `title: `, would
    read back as something other than that name — or not read at all (#506).

    Measured: a folder called `Unit: One`, `'Tis the Season` or `& Friends`
    gave an index page the build could not read, so the folder stayed out of
    the sidebar and the teacher was told to fix a page Plantoir had written.
    The rule is deliberately generous, because a quoted title is still the
    same title, and simple enough to mirror exactly in each app
    (`FolderScaffold.titleNeedsQuoting` on the mac):

    * empty;
    * a first character that is not an ASCII letter and not beyond ASCII —
      every YAML indicator (`' " & * ! | > % @ [ { # - ? , :` and the
      backtick), a space, and a digit (a number, a date, `1:20`) is caught here;
    * a last character that is a space, a tab or a colon;
    * `: `, ` #`, a tab, or any control character anywhere;
    * one of YAML 1.1's plain words for true, false and null, in any case.

    `contracts/course-management.json` -> `foldersAddedLater.titleQuoting`.
    """
    if name == "":
        return True
    first = name[0]
    if not (("A" <= first <= "Z") or ("a" <= first <= "z") or ord(first) > 127):
        return True
    if name[-1] in (" ", "\t", ":"):
        return True
    if ": " in name or " #" in name:
        return True
    for character in name:
        if ord(character) < 0x20 or ord(character) == 0x7F:
            return True
    return name.lower() in YAML_PLAIN_NON_TEXT_WORDS


def frontmatter_title(name: str) -> str:
    """
    What follows `title: ` for a name: the name itself, or — when written plain
    it would not read back as the name — the name double-quoted with JSON's
    escapes, which YAML reads as the same text (`title_needs_quoting`).
    """
    if title_needs_quoting(name):
        return json.dumps(name, ensure_ascii=False)
    return name

# Two jurisdictions, both resolved through toolchain_paths rather than by
# hard-coded prefix: a native Windows run has no /opt, and SUPPORT_DIR is
# what already knows where the bundled support/ tree landed. Order matters
# only in that the first file holding the code wins, and no code appears in
# both.
COURSE_LOOKUP_PATHS = [
    toolchain_paths.SUPPORT_DIR / "ontario_secondary_courses.json",
    toolchain_paths.SUPPORT_DIR / "british_columbia_secondary_courses.json",
]

# ---------- NEW: Backup exclusion set ---------------------------------------
BACKUP_DEFAULT_EXCLUDES = {
    "node_modules",
    ".git",
    ".quartz-cache",
    ".cache",
    "dist",
    "build",
    "out",
    ".DS_Store",
    "__pycache__",
    ".merged_output",  # constructed output – exclude from backups
}

def _iter_nonempty(p: Path) -> bool:
    """Return True if directory exists and has at least one entry."""
    if not p.exists() or not p.is_dir():
        return False
    try:
        next(p.iterdir())
        return True
    except StopIteration:
        return False

# Plantoir's own Obsidian add-ons for diagrams and graphs (#495) carry this
# marker in their folder under .obsidian/plugins. They are left out of a backup
# by MARKER, never by name - the teacher's own add-ons are theirs and are kept -
# as the mac's CourseArchiver does (shared-rules.json ->
# obsidianAddOnsForFigures.backups). The app puts them back at its next pass.
PLANTOIR_ADDON_MARKER = ".plantoir"


def _plantoir_addon_folders(plugins_dir: str, names: list) -> set:
    """The names among `names` (folders in .obsidian/plugins) that carry
    Plantoir's marker, as a regular file."""
    found = set()
    for name in names:
        marker = os.path.join(plugins_dir, name, PLANTOIR_ADDON_MARKER)
        if os.path.isfile(marker) and not os.path.islink(marker):
            found.add(name)
    return found


def backup_existing_course_dir(course_dir: Path, backup_root: Path, excludes: set[str] | None = None) -> Path | None:
    """
    If course_dir exists and is non-empty, create a zip backup at:
      backup_root / course_dir.name / YYYY-MM-DD_HHMMSS.zip
    Skips folders/files listed in `excludes` (merged_output, caches, etc.),
    and Plantoir's own Obsidian add-ons (#495, `_plantoir_addon_folders`).
    Returns the created zip path, or None if nothing was backed up.
    """
    excludes = (excludes or set()) | BACKUP_DEFAULT_EXCLUDES

    if not _iter_nonempty(course_dir):
        return None

    backup_base = backup_root / course_dir.name
    backup_base.mkdir(parents=True, exist_ok=True)
    ts = datetime.now(timezone.utc).astimezone().strftime("%Y-%m-%d_%H%M%S")
    zip_path = backup_base / f"{ts}.zip"

    print(f"🛟 Backing up existing course folder: {course_dir}")
    print(f"    → Excluding: {', '.join(sorted(excludes)) or '(none)'}")
    print(f"    → Writing:   {zip_path}")

    with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        for root, dirs, files in os.walk(course_dir):
            # Prune excluded directories in-place
            dirs[:] = [d for d in dirs if d not in excludes]
            rel_root = os.path.relpath(root, course_dir)
            if rel_root == ".":
                rel_root = ""
            if Path(rel_root).parts == (".obsidian", "plugins"):
                plantoirs = _plantoir_addon_folders(root, dirs)
                dirs[:] = [d for d in dirs if d not in plantoirs]
            for name in files:
                if name in excludes:
                    continue
                src = Path(root) / name
                rel = Path(rel_root) / name
                try:
                    if src.is_file():
                        zf.write(src, rel.as_posix())
                except FileNotFoundError:
                    # Ignore broken symlinks / races
                    pass

    print("✅ Backup complete.\n")
    return zip_path

# ---------- Colour scheme support (added) -----------------------------------

CANDIDATE_COLOUR_JSON_PATHS = [
    Path("support/colour_schemes.json"),
    toolchain_paths.SUPPORT_DIR / "colour_schemes.json",
    Path(__file__).resolve().parent.parent / "support" / "colour_schemes.json",
    Path(__file__).resolve().parent / "support" / "colour_schemes.json",
]

def load_colour_schemes():
    for p in CANDIDATE_COLOUR_JSON_PATHS:
        if p.exists():
            with open(p, "r", encoding="utf-8") as f:
                data = json.load(f)
            # Accept either list or {"schemes":[...]}
            if isinstance(data, dict) and "schemes" in data:
                data = data["schemes"]
            return data
    print("⚠️  colour_schemes.json not found. Skipping scheme selection.")
    return []

def hex_to_rgb(s):
    s = s.strip()
    if s.startswith("#") and len(s) == 7:
        return int(s[1:3], 16), int(s[3:5], 16), int(s[5:7], 16)
    if s.startswith("#") and len(s) == 4:
        r = int(s[1]*2, 16)
        g = int(s[2]*2, 16)
        b = int(s[3]*2, 16)
        return r, g, b
    if s.lower().startswith("rgba"):
        try:
            nums = s[s.find("(")+1:s.find(")")].split(",")
            r, g, b = [int(float(x.strip())) for x in nums[:3]]
            return r, g, b
        except Exception:
            pass
    return (128, 128, 128)

def bg_rgb(r, g, b): 
    return f"\x1b[48;2;{r};{g};{b}m"

RESET = "\033[0m"
BOLD  = "\x1b[1m"

def block(color_hex, width=10):
    r, g, b = hex_to_rgb(color_hex)
    return f"{bg_rgb(r,g,b)}{' ' * width}{RESET}"

def clear_screen():
    sys.stdout.write("\x1b[2J\x1b[H")
    sys.stdout.flush()

def getch():
    """Read single keypress (supports arrow left/right) without Enter."""
    machine_line.name_the_question("newCourseSettings", asks="a key")
    if termios is None:
        # Windows console: a locally-typed arrow arrives as a two-character
        # sequence with a \x00 or \xe0 prefix ('M' right, 'K' left). Under
        # ConPTY (the app driving the wizard), the same key can arrive as
        # the raw VT sequence ESC [ C / ESC [ D instead - handle both, and
        # only call a lone ESC an ESC when nothing follows it.
        ch1 = msvcrt.getwch()
        if ch1 in ("\x00", "\xe0"):
            ch2 = msvcrt.getwch()
            if ch2 == "M":
                return "RIGHT"
            if ch2 == "K":
                return "LEFT"
            return "ESC"
        if ch1 == "\x1b":
            if msvcrt.kbhit():
                ch2 = msvcrt.getwch()
                if ch2 == "[" and msvcrt.kbhit():
                    ch3 = msvcrt.getwch()
                    if ch3 == "C":
                        return "RIGHT"
                    if ch3 == "D":
                        return "LEFT"
            return "ESC"
        if ch1 in ("\r", "\n"):
            return "ENTER"
        return ch1
    fd = sys.stdin.fileno()
    old = termios.tcgetattr(fd)
    try:
        tty.setraw(fd)
        ch1 = sys.stdin.read(1)
        if ch1 == '\x1b':  # escape
            ch2 = sys.stdin.read(1)
            if ch2 == '[':
                ch3 = sys.stdin.read(1)
                if ch3 == 'C': return 'RIGHT'
                if ch3 == 'D': return 'LEFT'
            return 'ESC'
        if ch1 in ('\r', '\n'):
            return 'ENTER'
        return ch1
    finally:
        termios.tcsetattr(fd, termios.TCSADRAIN, old)

def render_scheme_preview_for_section(scheme, idx, total, section_number):
    name = scheme.get("name", scheme.get("id", f"Scheme {idx+1}"))
    colors = scheme.get("colors", {})
    lm = colors.get("lightMode", {})
    dm = colors.get("darkMode", {})

    clear_screen()
    print(f"{BOLD}Colour Scheme for Section {section_number}{RESET}")
    print(f"{BOLD}({idx+1}/{total}) {name}{RESET}\n")

    keys = ["light", "lightgray", "gray", "darkgray", "dark", "secondary", "tertiary", "textHighlight"]

    def column(mode_dict, title):
        print(f"{BOLD}{title}:{RESET}")
        for k in keys:
            sw = block(mode_dict.get(k, "#888888"))
            # Plain text key name with a simple color block beside it
            print(f"  {k:<13} {sw}")
        print()

    column(lm, "Light Mode")
    column(dm, "Dark Mode")

    print("Use ← / → (or 'p' / 'n') to browse, Enter to select. Press 'q' to keep previous choice.")

def schemes_to_list(schemes, section_scheme_id):
    """The schemes the picker offers a section whose stored scheme id is
    `section_scheme_id`, in the file's order (shared-rules.json ->
    colourSchemePicker, #891). Every listed scheme is offered. An entry
    marked "listed": false is offered only when it is the section's own
    scheme, and then it takes the place of the scheme its "sameAs" names, so
    the name is shown once and Enter keeps the id the course already has."""
    own_unlisted = None
    for scheme in schemes:
        if scheme.get("id") == section_scheme_id and scheme.get("listed", True) is False:
            own_unlisted = scheme
    result = []
    for scheme in schemes:
        if scheme.get("listed", True) is False:
            if scheme.get("id") == section_scheme_id:
                result.append(scheme)
            continue
        if own_unlisted is not None and own_unlisted.get("sameAs") == scheme.get("id"):
            continue
        result.append(scheme)
    return result

def interactive_pick_scheme_for_section(schemes, section_number, default_id=None):
    if not schemes:
        return default_id
    schemes = schemes_to_list(schemes, default_id)
    if not schemes:
        return default_id
    start = 0
    if default_id:
        for i, s in enumerate(schemes):
            if s.get("id") == default_id:
                start = i
                break

    i = start
    total = len(schemes)
    while True:
        render_scheme_preview_for_section(schemes[i], i, total, section_number)
        key = getch()
        if key in ('RIGHT', 'n'):
            i = (i + 1) % total
        elif key in ('LEFT', 'p'):
            i = (i - 1 + total) % total
        elif key in ('q', 'Q', 'ESC'):
            return default_id
        elif key == 'ENTER':
            return schemes[i].get("id")

# ---------- Original helpers (preserved) ------------------------------------

def answer_to(words):
    """Every question of this wizard, asked in one place (#1019). Under the
    app they are all one question, `newCourseSettings`: the app answers each
    from the settings the teacher already chose."""
    return machine_line.ask("newCourseSettings", words, asks=course_names.cleaned(words).strip())

def prompt_with_default(prompt_text, default_value):
    # The default is SHOWN cleaned of control characters (#780), because it
    # is often a saved value from course_config.json (a font, a short label,
    # a folder count) and an ESC or a line break in it would reach the
    # terminal. What is returned is the value itself: cleaning a stored
    # value is each reader's decision, not this prompt's.
    shown_default = course_names.cleaned(str(default_value))
    response = answer_to(f"{prompt_text} [Default: {shown_default}]: ").strip()
    return response if response else default_value

# ---------- Course codes (GitHub #402) ----------------------------------------
#
# What a course code may be: the SAME rule both apps ask of a typed code. Its
# home is the mac's `CourseCodeRule` (mac-app/QuartzTeachers/Models/
# CourseCodeRule.swift), and its gate is contracts/course-management.json →
# courseCode: scripts/test_course_code_rule.py runs every `problems` and
# `normalized` case through the functions below, sentence for sentence, the
# way both apps' suites do. Change the rule there first.
#
# Until #402 this wizard refused only a leading dot, so `./setup.sh` could
# make "CAFÉ", "C++" or "A;B" — codes neither app can make, and which the
# launchers' check of who owns a running job can misread as gone (#388's
# known limits). The words are ported rather than read from the contract at
# run time: reading them would stop this wizard starting whenever the
# contract could not be read, and the cases already pin every sentence.

COURSE_CODE_MOST_CHARACTERS = 12
COURSE_CODE_NAMES_KEPT_FOR_PLANTOIR = ("WORK",)

COURSE_CODE_PROMPT = "Enter the course code (e.g. ICS3U)"
COURSE_CODE_CANNOT_BEGIN_WITH_A_DOT = "❌ A course code cannot begin with a dot."

# Said when an EXISTING course's code is outside the rule — a course made at
# the command line before #402, or one the app created a moment ago on a
# computer whose own rule differs at an edge (Windows has no WORK yet). Worded
# to be true in both cases: it names the rule's own sentence and where to
# rename, never how the course came to have the code. It must not end in ":",
# ">" or "?", because both apps' answer pumps read a line ending that way as a
# question (test_course_code_rule.py pins it).
COURSE_CODE_KEPT_AS_IT_IS = (
    "⚠️ {code} is kept as it is, because a course with this code is already here. "
    "{rule} To change this course's code, rename the course in Plantoir."
)


def normalized_course_code(raw):
    """A code as it will be stored: trimmed, then upper-cased — in that order,
    and BEFORE the characters are checked, as the mac does. Upper-casing first
    matters at ten characters (ß ı ſ ﬀ ﬁ ﬂ ﬃ ﬄ ﬅ ﬆ), which become plain ASCII."""
    return raw.strip().upper()


def _course_code_character_is_allowed(character):
    if character == " " or character == "-":
        return True
    return character.isascii() and character.isalnum()


def course_code_trouble(text, existing_codes=(), current_code=None):
    """What is wrong with a code, as (full sentence, short form), or None.

    Checked in `CourseCodeRule.trouble`'s order: two spaces in a row, the
    characters, the length, the course's own code, a kept name, a clash. The
    wizard never passes `existing_codes` — re-running over an existing course
    is its ordinary job — but the clash is ported too, so every contract case
    runs here verbatim.
    """
    code = normalized_course_code(text)
    if code == "":
        return None
    if "  " in code:
        return ("A course code can’t have two spaces in a row.", "No double spaces")
    for character in code:
        if not _course_code_character_is_allowed(character):
            return (
                "A course code can only use letters, numbers, spaces and dashes.",
                "Letters, numbers, dashes",
            )
    if len(code) > COURSE_CODE_MOST_CHARACTERS:
        return (
            f"A course code can be at most {COURSE_CODE_MOST_CHARACTERS} characters.",
            f"{COURSE_CODE_MOST_CHARACTERS} characters at most",
        )
    if current_code is not None and normalized_course_code(current_code) == code:
        return None
    for kept_name in COURSE_CODE_NAMES_KEPT_FOR_PLANTOIR:
        if kept_name == code:
            return (
                f"{code} is a name Plantoir keeps for its own use. Choose a different course code.",
                "Kept for Plantoir’s use",
            )
    for existing_code in existing_codes:
        if normalized_course_code(existing_code) == code:
            return (
                f"A course with the code {code} already exists. "
                "If that’s last year’s, keep a copy of it for reference and then remove it.",
                f"{code} already exists",
            )
    return None


def _is_a_bare_folder_name(code):
    """True when `code` can only name a folder directly inside courses/.

    Asked before the existing-course exemption, because pathlib JOINS rather
    than appends: `courses / "ICS4U/"` is `courses/ICS4U`, and
    `courses / "/tmp/x"` is `/tmp/x` (on Windows `C:\\x` replaces the base the
    same way; a driveless "C:X" is drive-RELATIVE there, and the colon is the
    only thing that stops it). Writing outside courses/ is the damaging
    direction, so anything that is not plainly one name is refused by the rule
    instead.
    """
    if code in ("", ".", ".."):
        return False
    # A trailing dot or space is dropped by Windows when it reads a path, so
    # "ICS4U." would find ICS4U's course_config.json and then write
    # "ICS4U." into it — the folder and its settings disagreeing (#402
    # implementation review N3). Such a name is never a bare folder name.
    if code != code.rstrip(". "):
        return False
    if "/" in code or "\\" in code or ":" in code:
        return False
    if Path(code).is_absolute():
        return False
    return Path(code).name == code


def ask_for_course_code(base_path, ask=None, say=print):
    """Ask for a course code until one is acceptable, and return it.

    1. A leading dot is refused FIRST, whatever is on disk: a dotted name is
       one of Plantoir's own (a reference course is built under a hidden
       `.plantoir-importing-<CODE>` folder, WITH a course_config.json, and
       renamed into place last), and a course created with one would be
       invisible in the app. The launchers refuse the same shape.
    2. A course that is already here — a bare name whose folder holds a
       course_config.json — is let through, with a note when its code is
       outside the rule. Both apps write that file BEFORE they answer this
       prompt, so a refusal here can never catch an app's New Course run on
       some edge where the app's rule and this one differ; and refusing a
       command-line teacher's own course would only lock them out of
       maintaining it. (`CourseCodeRule`'s own precedent: a course never
       clashes with itself.) A folder with no course_config.json is not a
       course, and is asked of the rule like any new code.
    3. Anything else must pass the rule, and hears the app wizard's sentence.
    """
    if ask is None:
        ask = prompt_with_default
    default_code = "ICS3U"
    while True:
        course_code = ask(COURSE_CODE_PROMPT, default_code).upper()
        if course_code.startswith("."):
            say(COURSE_CODE_CANNOT_BEGIN_WITH_A_DOT)
            continue
        trouble = course_code_trouble(course_code)
        if _is_a_bare_folder_name(course_code):
            if (Path(base_path) / course_code / "course_config.json").is_file():
                if trouble is not None:
                    say(COURSE_CODE_KEPT_AS_IT_IS.format(code=course_code, rule=trouble[0]))
                return course_code
        if trouble is not None:
            say("❌ " + trouble[0])
            continue
        return course_code

def prompt_select_multiple(prompt_text, options, default_selection=None):
    BLUE = "\033[34m"
    RESET_LOCAL = "\033[0m"

    # Highlight "HIDE" or "EXPANDABLE" in blue if present in prompt_text
    prompt_text = prompt_text.replace("HIDE", f"{BLUE}HIDE{RESET_LOCAL}")
    prompt_text = prompt_text.replace("EXPANDABLE", f"{BLUE}EXPANDABLE{RESET_LOCAL}")

    print(f"\n{prompt_text}")
    for idx, option in enumerate(options):
        # A folder or file name from the saved settings, shown cleaned of
        # control characters (#780) so it cannot write to the terminal.
        shown_option = course_names.cleaned(str(option))
        if default_selection and option in default_selection:
            print(f"{BLUE}{idx + 1}. {shown_option}{RESET_LOCAL}")
        else:
            print(f"{idx + 1}. {shown_option}")

    if default_selection:
        default_indices = [str(options.index(item) + 1) for item in default_selection if item in options]
        print(f"Enter comma-separated numbers (e.g., 1,3,5) or leave blank to accept default: {','.join(default_indices)}")
    else:
        print("Enter comma-separated numbers (e.g., 1,3,5) or leave blank for none:")

    selection = answer_to("> ").strip()
    if not selection and default_selection is not None:
        return default_selection
    if not selection:
        return []

    try:
        indices = [int(i) - 1 for i in selection.split(",")]
        return [options[i] for i in indices if 0 <= i < len(options)]
    except Exception:
        print("Invalid input. Please try again.")
        return prompt_select_multiple(prompt_text, options, default_selection)

def prompt_type_list(prompt_text, default_list=None, add_md_extension=False, forbidden_names=None):
    """
    Prompt the user for a comma-separated list of items.
    - If forbidden_names is provided, any matches are removed and a warning is printed.
    - If add_md_extension is True, ensure items end with .md.
    """
    forbidden_names = set((forbidden_names or []))
    print(f"\n{prompt_text}")
    if default_list:
        for item in default_list:
            print(f" - {item}")
    print("Enter comma-separated names or leave blank to accept default:")
    entry = answer_to("> ").strip()
    if not entry:
        # Remove forbidden names from defaults silently but warn if they were present
        defaults = default_list if default_list else []
        filtered = [x for x in defaults if x not in forbidden_names]
        removed = [x for x in defaults if x in forbidden_names]
        if removed:
            print(f"ℹ️  Skipping reserved name(s): {', '.join(removed)}")
        return filtered

    raw = [name.strip() for name in entry.split(",") if name.strip()]
    # Remove forbidden names from provided list and warn
    cleaned = []
    removed = []
    lowered_forbidden = {str(item).strip().lower() for item in forbidden_names}
    for name in raw:
        # Case-insensitively: the filesystem is, so "media" typed here used to
        # be accepted and then collided with the folder Plantoir manages.
        if name.strip().lower() in lowered_forbidden:
            removed.append(name)
            continue
        cleaned.append(name + ".md" if add_md_extension and not name.endswith(".md") else name)

    if removed:
        print(f"⚠️  The following name(s) are reserved and will be skipped: {', '.join(removed)}. A course-level 'Media' folder is created automatically for storing images/videos and is hidden from the site sidebar.")

    return cleaned

def get_course_name_from_json(course_code):
    course_info = None
    for path in COURSE_LOOKUP_PATHS:
        if not path.exists():
            continue
        try:
            with open(path, "r", encoding="utf-8") as f:
                course_data = json.load(f)
            info = course_data.get(course_code.upper())
            if info:
                course_info = info
                break
        except Exception:
            continue

    if not course_info:
        return None

    try:
        print(f"\n🔎 Found course info for {course_code}:")
        formal = course_info["formal_name"]
        short = course_info["short_name"]

        # The SHORT name is offered first, because it is the one a teacher
        # usually keeps. The formal name is the ministry's string, correct
        # and rarely wanted on a website — offering it first only means it
        # gets deleted. Same order as the app's New Course wizard.
        if answer_to(f"Use short name \"{short}\"? (y/n): ").strip().lower() == "y":
            return short
        if answer_to(f"Use formal name \"{formal}\"? (y/n): ").strip().lower() == "y":
            return formal
        return answer_to("Enter a custom course name: ").strip()
    except Exception:
        return None

# ---------- New helpers: stateful footer prompt -----------------------------

def capture_multiline() -> str:
    """Capture multi-line input until a single line 'EOF' is entered."""
    print("\nPaste your footer HTML below.")
    print("When finished, type a single line: EOF")
    lines = []
    while True:
        try:
            line = answer_to("")
        except EOFError:
            break
        if line.strip() == "EOF":
            break
        lines.append(line)
    return "\n".join(lines).strip()

def prompt_footer_html_stateful(saved_config: dict) -> str:
    current = (saved_config.get("footer_html") or "").strip()
    if current:
        preview = current
        print(f"\n🦶 A custom footer is already set (blank lines added above and below for clarity within this series of prompts):\n\n{preview}\n")
        choice = answer_to("Press ENTER to keep it, 'e' to edit, or 'c' to clear: ").strip().lower()
        if choice == "":
            print("✅ Keeping existing footer.")
            return current
        if choice == "c":
            print("🧹 Footer cleared.")
            return ""
        if choice != "e":
            print("↪️ Unrecognized choice; keeping existing footer.")
            return current

        # Edit path
        print("\nEnter the full HTML content you want to display in the footer (example shown):")
        print('The resources on this site by Russell Gordon are licensed under '
              '<a href="http://creativecommons.org/licenses/by/4.0/?ref=chooser-v1" '
              'target="_blank" rel="license noopener noreferrer" style="display:inline-block;">'
              'CC BY 4.0</a> unless otherwise noted.')
        new_html = capture_multiline()
        if not new_html:
            print("↪️ No changes entered; keeping existing footer.")
            return current
        print("✅ Footer updated.")
        return new_html

    # No footer set yet — original y/n flow
    yn = answer_to("\nWould you like to add custom footer HTML? (y/n) [Default: n]: ").strip().lower()
    if yn == "y":
        print("\nEnter the full HTML content you want to display in the footer (example shown):")
        print('The resources on this site by Russell Gordon are licensed under '
              '<a href="http://creativecommons.org/licenses/by/4.0/?ref=chooser-v1" '
              'target="_blank" rel="license noopener noreferrer" style="display:inline-block;">'
              'CC BY 4.0</a> unless otherwise noted.')
        return capture_multiline()
    return ""

# ---------- New helper: yes/no boolean with default -------------------------

def prompt_curriculum_coverage(curriculum_included: bool, saved_config: dict) -> bool:
    """
    Offer the Curriculum Coverage heat map.

    The map reads the site's own links to the curriculum pages, so it can
    only exist when those pages do: with the curriculum declined there is
    nothing to colour, and the question is not asked. The reverse is not
    true — a teacher can keep the curriculum pages and still not want a
    coverage map, which is why this is its own question rather than a
    consequence of the previous one.

    Defaults to ON when the curriculum is present.
    """
    if not curriculum_included:
        return False
    print("\n🗺️  A Curriculum Coverage page can be added: a heat map of every")
    print("expectation, coloured by how many pages address it, rebuilt every time")
    print("the site is built. It starts red in September and greens as the year")
    print("goes on. It is linked from Key Links, and stays out of the sidebar.")
    return prompt_yes_no_default(
        "Include the Curriculum Coverage page?",
        bool(saved_config.get("include_curriculum_coverage", True))
    )


def prompt_coverage_notes(coverage_included: bool, saved_config: dict) -> bool:
    """
    Offer the coverage page's two explanatory sections.

    "What counts" and "Reading it honestly" explain what the map counts and
    how to read a wall of red in September. They are written for a teacher
    meeting the map for the first time — a department that has already had
    that conversation, or a teacher publishing the map to students, may want
    the page to be the map and nothing else.

    They cannot exist without the map, so declining the map answers this
    question too. Defaults to ON.
    """
    if not coverage_included:
        return False
    print("\n📝 The coverage page ends with two short sections: what counts as")
    print("addressing an expectation, and how to read the map honestly — red in")
    print("September is normal, red in May is not. They can be left off, leaving")
    print("the map, the legend, and the summary table.")
    return prompt_yes_no_default(
        "Include those explanatory sections on the coverage page?",
        bool(saved_config.get("include_coverage_notes", True))
    )


def prompt_yes_no_default(prompt_text: str, default: bool) -> bool:
    """
    Ask a yes/no question with a boolean default.
    Example prompt: 'Show page read time estimates to students?'
    Displays [Default: y] or [Default: n] accordingly.
    """
    default_label = "y" if default else "n"
    resp = answer_to(f"\n{prompt_text} (y/n) [Default: {default_label}]: ").strip().lower()
    if resp == "":
        return default
    if resp in ("y", "yes"):
        return True
    if resp in ("n", "no"):
        return False
    print("↪️ Unrecognized input; keeping default.")
    return default

# ---------- New helper: Explorer expansion behaviour (stateful) -------------

def prompt_explorer_expansion_behavior(saved_config: dict) -> bool:
    """
    Returns True if folder should expand when name OR chevron is clicked.
    Returns False if folder should expand ONLY when chevron is clicked.
    Default: False (expand only on chevron).
    """
    last = saved_config.get("expandOnFolderClick")
    default = bool(last) if last is not None else False  # default to chevron-only
    default_idx = 1 if default else 2

    print("\n🧭 Explorer item expansion behaviour")
    print("When clicking folders in the sidebar, choose what should happen:")
    print(f"  1. Expand when chevron or name is clicked{'  ← default' if default_idx == 1 else ''}")
    print(f"  2. Expand only when chevron is clicked{'  ← default' if default_idx == 2 else ''}")

    choice = answer_to(f"Select 1-2 [Default: {default_idx}]: ").strip()
    if choice == "":
        return default
    if choice == "1":
        return True
    if choice == "2":
        return False

    print("↪️ Unrecognized input; keeping default.")
    return default

# ---------- New: Font selection helpers -------------------------------------

FONT_PAIRINGS = [
    # (Header, Body)
    ("Playfair Display", "Source Sans 3"),
    ("Source Serif 4", "Inter"),
    ("Montserrat", "Lora"),
    ("Raleway", "Roboto"),
    ("Poppins", "Merriweather"),
    ("Archivo", "Noto Sans"),
]

CODE_FONTS = [
    "JetBrains Mono",
    "Fira Code",
    "IBM Plex Mono",
    "Source Code Pro",
    "Inconsolata",
    "Ubuntu Mono",
]

# --- snip (all your existing imports and code stay the same) ---

# ---------- NEW: Locale selection (restricted list, saved to config) --------
# Note: 'definition.ts' is not an actual locale file, so it is intentionally excluded.
_LOCALE_FILES = [
    "nb-NO.ts",
    "ar-SA.ts",
    "ca-ES.ts",
    "cs-CZ.ts",
    "de-DE.ts",
    "en-GB.ts",
    "en-US.ts",
    "es-ES.ts",
    "fa-IR.ts",
    "fi-FI.ts",
    "fr-FR.ts",
    "hu-HU.ts",
    "it-IT.ts",
    "ja-JP.ts",
    "ko-KR.ts",
    "lt-LT.ts",
    "nl-NL.ts",
    "pl-PL.ts",
    "pt-BR.ts",
    "ro-RO.ts",
    "ru-RU.ts",
    "th-TH.ts",
    "tr-TR.ts",
    "uk-UA.ts",
    "vi-VN.ts",
    "zh-CN.ts",
    "zh-TW.ts",
]
LOCALE_CODES = [f[:-3] for f in _LOCALE_FILES]  # strip '.ts' → 'en-US', etc.

# --- ADD: Human-friendly labels for the supported locale codes ---------------
# (Mapped only for the LOCALE_CODES above to avoid any behavioral changes.)
LOCALE_LABELS = {
    "nb-NO": "Norwegian Bokmål (Norway)",
    "ar-SA": "Arabic (Saudi Arabia)",
    "ca-ES": "Catalan (Spain)",
    "cs-CZ": "Czech (Czechia)",
    "de-DE": "German (Germany)",
    "en-GB": "English (United Kingdom)",
    "en-US": "English (United States)",
    "es-ES": "Spanish (Spain)",
    "fa-IR": "Persian (Iran)",
    "fi-FI": "Finnish (Finland)",
    "fr-FR": "French (France)",
    "hu-HU": "Hungarian (Hungary)",
    "it-IT": "Italian (Italy)",
    "ja-JP": "Japanese (Japan)",
    "ko-KR": "Korean (South Korea)",
    "lt-LT": "Lithuanian (Lithuania)",
    "nl-NL": "Dutch (Netherlands)",
    "pl-PL": "Polish (Poland)",
    "pt-BR": "Portuguese (Brazil)",
    "ro-RO": "Romanian (Romania)",
    "ru-RU": "Russian (Russia)",
    "th-TH": "Thai (Thailand)",
    "tr-TR": "Turkish (Türkiye)",
    "uk-UA": "Ukrainian (Ukraine)",
    "vi-VN": "Vietnamese (Vietnam)",
    "zh-CN": "Chinese, Simplified (China)",
    "zh-TW": "Chinese, Traditional (Taiwan)",
}

# Optional nice-to-have flag icons for the country/region part
LOCALE_FLAGS = {
    "NO": "🇳🇴",
    "SA": "🇸🇦",
    "ES": "🇪🇸",
    "CZ": "🇨🇿",
    "DE": "🇩🇪",
    "GB": "🇬🇧",
    "US": "🇺🇸",
    "IR": "🇮🇷",
    "FI": "🇫🇮",
    "FR": "🇫🇷",
    "HU": "🇭🇺",
    "IT": "🇮🇹",
    "JP": "🇯🇵",
    "KR": "🇰🇷",
    "LT": "🇱🇹",
    "NL": "🇳🇱",
    "PL": "🇵🇱",
    "BR": "🇧🇷",
    "RO": "🇷🇴",
    "RU": "🇷🇺",
    "TH": "🇹🇭",
    "TR": "🇹🇷",
    "UA": "🇺🇦",
    "VN": "🇻🇳",
    "CN": "🇨🇳",
    "TW": "🇹🇼",
}

def _print_locale_menu(default_code: str | None):
    print("\n🌐 Quartz Locale")
    print("Choose the language/region for Quartz UI (dates, labels, etc.).")
    for i, code in enumerate(LOCALE_CODES, start=1):
        label = LOCALE_LABELS.get(code, "")
        # Pull region part (after '-') for flag lookup, if present
        parts = code.split("-")
        flag = LOCALE_FLAGS.get(parts[1], "") if len(parts) == 2 else ""
        marker = "  ← default" if default_code == code else ""
        # Show: "  1. fr-FR — French (France) 🇫🇷"
        if label:
            print(f"  {i:>2}. {code} — {label} {flag}{marker}")
        else:
            print(f"  {i:>2}. {code}{marker}")

def prompt_quartz_locale(saved_config: dict) -> str:
    """
    Prompt for a locale code restricted to LOCALE_CODES.
    Returns the selected code (e.g., 'en-US'). Default is saved_config['locale'] or 'en-US'.
    """
    saved = (saved_config.get("locale") or "").strip()
    default_code = saved if saved in LOCALE_CODES else ("en-US" if "en-US" in LOCALE_CODES else LOCALE_CODES[0])
    _print_locale_menu(default_code)
    prompt_label = f"Select 1-{len(LOCALE_CODES)} or type a code [Default: {default_code}]: "

    while True:
        choice = answer_to(prompt_label).strip()
        if choice == "":
            return default_code
        if choice.isdigit():
            n = int(choice)
            if 1 <= n <= len(LOCALE_CODES):
                return LOCALE_CODES[n - 1]
        # Allow typing the code directly
        if choice in LOCALE_CODES:
            return choice
        print("Please choose a valid number or locale code from the list.")

def _print_font_pair_menu(default_idx: int | None = None):
    print("\n🅰️  Choose a header/body font pairing (Google Fonts):")
    for i, (hdr, body) in enumerate(FONT_PAIRINGS, start=1):
        marker = "  ← default" if default_idx == i else ""
        print(f"  {i}. {hdr}  —  {body}{marker}")
    marker7 = "  ← default" if default_idx == 7 else ""
    marker8 = "  ← default" if default_idx == 8 else ""
    print(f"  7. System fonts (each device's own){marker7}")
    print(f"  8. Enter a custom pair (e.g., 'DM Sans, Inter'){marker8}")

def _print_code_font_menu(default_idx: int | None = None):
    print("\n👨‍💻 Choose a code font (monospaced, Google Fonts):")
    for i, name in enumerate(CODE_FONTS, start=1):
        marker = "  ← default" if default_idx == i else ""
        print(f"  {i}. {name}{marker}")
    marker7 = "  ← default" if default_idx == 7 else ""
    print(f"  7. Enter a custom code font (e.g., 'Cascadia Code'){marker7}")

def prompt_font_pairing(previous_default: dict | None) -> tuple[str, str]:
    """
    Returns (header, body). If a previous default exists, it becomes the real default:
      - If it matches one of the 1–6 pairings, that index is default.
      - If it's Helvetica/Arial, option 7 is default.
      - Otherwise, option 8 (custom) is default, pressing ENTER keeps the prior values.
    """
    # Compute which option should be the default based on previous_default
    def find_pair_index(h: str, b: str) -> int | None:
        for i, (hdr, body) in enumerate(FONT_PAIRINGS, start=1):
            if hdr == h and body == b:
                return i
        return None

    prev_header = (previous_default or {}).get("header")
    prev_body   = (previous_default or {}).get("body")

    default_idx: int
    if prev_header and prev_body:
        if prev_header.strip() == "Helvetica, Arial" and prev_body.strip() == "Helvetica, Arial":
            default_idx = 7
        else:
            idx = find_pair_index(prev_header.strip(), prev_body.strip())
            default_idx = idx if idx is not None else 8
    else:
        default_idx = 7  # first run: show system default as recommended pairing

    _print_font_pair_menu(default_idx=default_idx)
    if previous_default:
        print(f"\nLast used fonts: header='{prev_header}', body='{prev_body}'")

    prompt_label = f"Select 1-8 [Default: {default_idx}]: "
    while True:
        choice = answer_to(prompt_label).strip()
        if choice == "":
            # User accepts the default
            if 1 <= default_idx <= 6:
                return FONT_PAIRINGS[default_idx - 1]
            if default_idx == 7:
                return "Helvetica, Arial", "Helvetica, Arial"
            # default_idx == 8 → keep the previous custom values if available
            if prev_header and prev_body:
                return prev_header, prev_body
            # fallback if somehow no previous custom
            return "Schibsted Grotesk", "Source Sans Pro"

        if choice in [str(i) for i in range(1, 9)]:
            n = int(choice)
            if 1 <= n <= 6:
                hdr, body = FONT_PAIRINGS[n - 1]
                print(f"✅ Selected: Header '{hdr}' with Body '{body}'")
                return hdr, body
            if n == 7:
                print("Using system-safe fonts. (Quartz will use CSS fallbacks.)")
                return "Helvetica, Arial", "Helvetica, Arial"
            if n == 8:
                # Let the user easily keep prior custom values via defaults
                hdr = prompt_with_default("Enter header font family", prev_header or "Schibsted Grotesk")
                body = prompt_with_default("Enter body font family",   prev_body   or "Source Sans Pro")
                print(f"✅ Selected: Header '{hdr}' with Body '{body}'")
                # The website can carry any Google font by name (#566); the social sharing
                # card can draw only the bundled ones (#766), so say it once here
                # rather than leave the build's warning as the first word.
                print("ℹ️  Your website carries its own copy of these fonts. The social sharing card")
                print("   can draw only the fonts numbered above, so it uses Inter for any other.")
                return hdr, body

        print("Please choose a number between 1 and 8.")

def prompt_code_font(previous_default: str | None) -> str:
    # Determine default index from previous_default
    if previous_default and previous_default in CODE_FONTS:
        default_idx = CODE_FONTS.index(previous_default) + 1
    elif previous_default:
        default_idx = 7  # custom previously used
    else:
        default_idx = 3  # IBM Plex Mono

    _print_code_font_menu(default_idx=default_idx)
    if previous_default:
        print(f"\nLast used code font: '{previous_default}'")

    prompt_label = f"Select 1-7 [Default: {default_idx}]: "
    while True:
        choice = answer_to(prompt_label).strip()
        if choice == "":
            # Accept default
            if 1 <= default_idx <= 6:
                return CODE_FONTS[default_idx - 1]
            if default_idx == 7:
                return previous_default or "IBM Plex Mono"
            # Fallback
            return "IBM Plex Mono"

        if choice in [str(i) for i in range(1, 8)]:
            n = int(choice)
            if 1 <= n <= 6:
                print(f"✅ Selected code font: '{CODE_FONTS[n - 1]}'")
                return CODE_FONTS[n - 1]
            if n == 7:
                custom = prompt_with_default("Enter code font family", previous_default or "IBM Plex Mono")
                print(f"✅ Selected code font: '{custom}'")
                return custom

        print("Please choose a number between 1 and 7.")

def select_fonts_for_sections(section_numbers: list[int], saved_config: dict) -> dict:
    """
    Prompts for per-section font choices, suggesting consistency across sections.
    Returns a dict like:
    {
      "default": {"header": "...", "body": "...", "code": "..."},
      "sections": {"section3": {...}, "section4": {...}}
    }
    """
    print("\n🔤 Typography")
    print("You'll now choose fonts. We strongly recommend keeping font choices consistent across sections.\n")

    prev = (saved_config.get("fonts") or {}).get("default") or {}
    header, body = prompt_font_pairing(prev)
    code_font = prompt_code_font(prev.get("code") if prev else None)

    fonts = {
        "default": {"header": header, "body": body, "code": code_font},
        "sections": {}
    }

    prev_sections = ((saved_config.get("fonts") or {}).get("sections") or {})

    for sec in section_numbers:
        section_key = f"section{sec}"
        prior = prev_sections.get(section_key, {})
        print(f"\nSection {sec}:")
        print(f"Press ENTER to use default → header='{header}', body='{body}', code='{code_font}'")
        if prior:
            print(f"(Last time you used: header='{prior.get('header')}', body='{prior.get('body')}', code='{prior.get('code')}')")

        use_default = answer_to("Keep defaults for this section? (y/ENTER to keep, 'n' to customize): ").strip().lower()
        if use_default in ("", "y", "yes"):
            fonts["sections"][section_key] = {"header": header, "body": body, "code": code_font}
        else:
            sh, sb = prompt_font_pairing(prior or fonts["default"])
            sc = prompt_code_font((prior or fonts["default"]).get("code"))
            fonts["sections"][section_key] = {"header": sh, "body": sb, "code": sc}

    return fonts
    
# ---------- Header emoji selection helpers (per-section only) ----------------

PRESET_HEADER_EMOJIS = [
    "📚", "🎓", "🏫", "✏️", "📝", "📐",
    "📊", "🧪", "🔬", "🔭", "🧬", "🖥️",
]

def _looks_like_single_emoji(s: str) -> bool:
    """
    Heuristic to accept a single emoji (optionally with variation selectors/skin tone).
    Rejects spaces/alphanumerics; allows one primary symbol plus modifiers.
    Note: complex ZWJ sequences (e.g., family emojis) are intentionally rejected.
    """
    s = (s or "").strip()
    if not s or any(ch.isspace() for ch in s):
        return False
    for ch in s:
        if ch.isalnum():
            return False
    SKIN_TONES = {0x1F3FB, 0x1F3FC, 0x1F3FD, 0x1F3FE, 0x1F3FF}
    ZWJ = 0x200D
    VARIATION_SELECTORS = {0xFE0E, 0xFE0F}
    base_count = 0
    for ch in s:
        cp = ord(ch)
        if cp in VARIATION_SELECTORS or cp == ZWJ or cp in SKIN_TONES:
            continue
        base_count += 1
        if base_count > 1:
            return False
    return base_count == 1

def prompt_single_emoji(prompt_text: str, default_emoji: str) -> str:
    """Prompt for one emoji with a menu of presets or custom entry; stateful default supported."""
    print(f"\n{prompt_text}")
    print("Choose one of the presets, or enter your own single emoji.")
    for i, emo in enumerate(PRESET_HEADER_EMOJIS, start=1):
        print(f"  {i:>2}. {emo}")
    print("  13. Enter a custom emoji")
    choice = answer_to(f"Select 1-13 [Default: {default_emoji}]: ").strip()

    if choice == "":
        return default_emoji
    if choice.isdigit():
        n = int(choice)
        if 1 <= n <= 12:
            return PRESET_HEADER_EMOJIS[n - 1]
        if n == 13:
            custom = answer_to("Enter a single emoji: ").strip()
            if _looks_like_single_emoji(custom):
                return custom
            print("⚠️ That doesn't look like a single emoji. Keeping default.")
            return default_emoji
    if _looks_like_single_emoji(choice):
        return choice
    print("⚠️ Invalid selection. Keeping default.")
    return default_emoji

def select_header_emojis_for_sections(section_numbers: list[int], saved_config: dict) -> dict:
    """
    Returns:
    {
      "sections": { "section1": "📚", "section3": "🔬", ... }
    }
    (No course-level default is stored.)
    """
    print("\n🔣 Section Header Emojis")
    print("Pick a single emoji for each section. (e.g., 📚)")
    print("Tip: Press ENTER to keep the shown default from a previous run.\n")

    prev_emojis = (saved_config.get("emojis") or {})
    # Back-compat: if an older config had a course-level default, we only use it as a suggestion
    prev_default = prev_emojis.get("default")
    prev_sections = prev_emojis.get("sections") if isinstance(prev_emojis.get("sections"), dict) else {}

    result_sections = {}
    for sec in section_numbers:
        section_key = f"section{sec}"
        # A saved label is cleaned by the course name's rule before it is
        # offered again (#822).
        prior_for_section = course_names.cleaned(str(prev_sections.get(section_key) or "")).strip()
        legacy_default = course_names.cleaned(str(prev_default or "")).strip()
        suggested = prior_for_section or legacy_default or PRESET_HEADER_EMOJIS[0]
        chosen = prompt_single_emoji(
            f"Choose header emoji for Section {sec}:", suggested
        )
        result_sections[section_key] = chosen

    return {"sections": result_sections}

# ---------- NEW: Per-section SECTION MARKER visibility ----------------------

def select_section_marker_visibility_for_sections(section_numbers: list[int], saved_config: dict) -> dict:
    """
    Ask for each section whether the title should include the section marker (e.g., 'S1').
    Default: True (show marker). Saves per-section booleans.
    Returns:
    {
      "sections": { "section1": true, "section3": false, ... }
    }
    """
    print("\n🔖 Section Title Marker")
    print("Decide whether to show the section indicator (e.g., 'S1') in the site title for each section.")
    prev_map = {}
    raw_prev = (saved_config.get("show_section_marker") or {})
    if isinstance(raw_prev, dict):
        prev_map = raw_prev.get("sections") or {}
        if not isinstance(prev_map, dict):
            prev_map = {}

    result = {}
    for sec in section_numbers:
        key = f"section{sec}"
        prev_val = prev_map.get(key, True)
        # Coerce previous to bool if it was stored as a string in older configs
        if isinstance(prev_val, str):
            prev_val_bool = prev_val.strip().lower() in ("1", "true", "yes", "y")
        else:
            prev_val_bool = bool(prev_val)
        choice = prompt_yes_no_default(
            f"Show section marker in the site title for Section {sec}? (example: 'S{sec}')",
            prev_val_bool
        )
        result[key] = bool(choice)

    return {"sections": result}

# ---------- Hardened Explorer patch helpers ---------------------------------

# The sidebar's hide rule (issue #265, version 2). `hidden` holds the STORED
# names of TOP-LEVEL items — a file by its name with `.md`, a folder by its
# name — which is what Course Settings offers and writes. Version 1 matched a
# file on its page TITLE and a folder on its name at ANY depth, so a page whose
# title was not its file name was never hidden, and a nested folder or page
# that shared a ticked name was hidden by accident. Matching ignores case and
# Unicode normalisation (the Mac's disk does too), which errs toward hiding.
# A stored name without `.md` still hides the top-level file `<name>.md`, so
# no older hand-typed entry is un-hidden by the change. The whole rule, with
# its cases, is `contracts/file-formats.json` → `sidebarHiding`.
#
# Three things in this text are load-bearing:
# - the CQ4T-OMIT-ANCHOR line directly above `const omit = new Set` (the
#   build rewrites that Set, and verify.sh and the Windows runtime check the
#   pairing);
# - HIDE_RULE_MARKER, which is how `build_site.ensure_sidebar_hide_rule_current`
#   knows an existing section already has this version;
# - NO `}` followed by `)` before the block's own end: the patchers find a
#   block with the non-greedy `Component\.Explorer\(\s*\{[\s\S]*?\}\s*\)`,
#   which would stop early. Hence `if` statements, not callbacks. `filterFn` is
#   serialised with `.toString()` and run in the browser, so every helper it
#   uses must be inside it — and NOT as a named inner function or arrow:
#   Quartz bundles with esbuild's `keepNames`, which wraps one in a `__name`
#   helper that does not exist in the browser, and the whole sidebar then
#   fails to draw (caught by `check_sidebar_hiding_against_the_site.py`,
#   which rebuilds the function from its text the same way). And no
#   backslash: the patchers pass this text to `re.subn` as a REPLACEMENT,
#   where a backslash is an escape.
HIDE_RULE_MARKER = "CQ4T-HIDE-RULE: v2"

EXPLORER_BLOCK = """Component.Explorer({
    folderClickBehavior: "link",
    filterFn: (node) => {
      // CQ4T-OMIT-ANCHOR: do not remove this line; build script overwrites this Set
      const omit = new Set<string>([""]);
      // CQ4T-HIDE-RULE: v2 - stored names, top level only
      const hiddenNames = new Set<string>();
      for (const name of omit) {
        hiddenNames.add(String(name || "").normalize("NFC").toLowerCase());
      }
      const depth = node.slug.split("/").length;
      if (node.isFolder) {
        if (depth !== 2) {
          return true;
        }
        return !hiddenNames.has(String(node.fileSegmentHint || "").normalize("NFC").toLowerCase());
      }
      if (depth !== 1) {
        return true;
      }
      const filePath = node.data ? String(node.data.filePath || "").normalize("NFC").toLowerCase() : "";
      if (hiddenNames.has(filePath)) {
        return false;
      }
      const stem = filePath.endsWith(".md") ? filePath.slice(0, -3) : filePath;
      return !hiddenNames.has(stem);
    },
  })"""

def _patch_explorer_with_anchor(layout_src: str) -> tuple[str, bool]:
    """
    Replace the Explorer component (simple or configured) with our anchored version.
    Returns (new_src, changed).
    """
    changed = False

    # 1) Replace the simplest call: Component.Explorer()
    new_src, n1 = re.subn(r'Component\.Explorer\(\s*\)', EXPLORER_BLOCK, layout_src)
    if n1 > 0:
        return new_src, True

    # 2) Replace any configured Explorer: Component.Explorer({ ... })
    new_src, n2 = re.subn(r'Component\.Explorer\(\s*\{[\s\S]*?\}\s*\)', EXPLORER_BLOCK, new_src)
    if n2 > 0:
        return new_src, True

    # 3) If there's an Explorer somewhere *without* our anchor but our regex failed, try a lighter touch:
    #    Ensure an omit Set line with anchor exists inside any existing filterFn.
    def ensure_anchor_in_filterfn(m: re.Match) -> str:
        block = m.group(0)
        if "CQ4T-OMIT-ANCHOR" in block:
            return block  # already anchored

        # Try to insert our omit line after the opening brace of filterFn
        block2, n = re.subn(
            r'(filterFn\s*:\s*\(\s*node\s*\)\s*=>\s*\{\s*)',
            r'\1\n      // CQ4T-OMIT-ANCHOR: do not remove this line; build script overwrites this Set\n'
            r'      const omit = new Set<string>([""]);\n',
            block,
            count=1
        )
        return block2 if n > 0 else block

    new_src2, n3 = re.subn(r'Component\.Explorer\(\s*\{[\s\S]*?\}\s*\)', ensure_anchor_in_filterfn, layout_src)
    if n3 > 0 and new_src2 != layout_src:
        return new_src2, True

    return layout_src, changed

def _scaffold_is_bundled_runtime() -> bool:
    """
    True when the Quartz scaffold is the app's bundled native runtime — a
    folder shared by every working folder and pre-baked with these patches
    by fetch-runtime.ps1. The wizard must never write there: a write races
    concurrent builds, and an installed copy may not be writable at all.
    """
    runtime = os.environ.get("PLANTOIR_RUNTIME", "").strip()
    if not runtime:
        return False
    try:
        toolchain_paths.QUARTZ_DIR.resolve().relative_to(Path(runtime).resolve())
        return True
    except (ValueError, OSError):
        return False




def ensure_quartz_explorer_anchor():
    """Idempotently ensure quartz.layout.ts includes the omit anchor block."""
    if _scaffold_is_bundled_runtime():
        print("ℹ️ The bundled website builder already carries the Explorer anchor (no change).")
        return
    quartz_layout_path = toolchain_paths.QUARTZ_DIR / "quartz.layout.ts"
    if quartz_layout_path.exists():
        with open(quartz_layout_path, "r", encoding="utf-8") as f:
            content = f.read()

        new_content, changed = _patch_explorer_with_anchor(content)

        if changed:
            result = toolchain_paths.write_file(quartz_layout_path, new_content.encode("utf-8"))
            if result.returncode == 0:
                print(f"✅ Ensured Explorer has omit anchor in {quartz_layout_path}")
            else:
                print(f"❌ Failed to write updated layout. Error:\n{result.stderr.decode()}")
        else:
            if "CQ4T-OMIT-ANCHOR" in content:
                print("ℹ️ Explorer already contains omit anchor (no change).")
            else:
                print("⚠️ Could not locate Component.Explorer() to patch. You may need to update quartz.layout.ts manually.")
    else:
        print(f"⚠️ quartz.layout.ts not found at: {quartz_layout_path}")

# ---------- NEW: Example Course installer -----------------------------------

EXAMPLE_COURSE_CODE = "EXC2O"

CANDIDATE_EXAMPLE_SOURCE_PATHS = [
    Path("support/example_course") / EXAMPLE_COURSE_CODE,
    toolchain_paths.SUPPORT_DIR / "example_course" / EXAMPLE_COURSE_CODE,
    Path(__file__).resolve().parent.parent / "support" / "example_course" / EXAMPLE_COURSE_CODE,
    Path(__file__).resolve().parent / "support" / "example_course" / EXAMPLE_COURSE_CODE,
]

def _find_example_source_dir() -> Path | None:
    for p in CANDIDATE_EXAMPLE_SOURCE_PATHS:
        if p.exists() and p.is_dir():
            return p
    return None

def _generate_alt_example_code(dest_root: Path) -> str:
    """
    Generate a 5-char alternative course code ending with '2O' that does not collide.
    Uses three random uppercase letters for the prefix.
    """
    letters = string.ascii_uppercase
    for _ in range(100):
        prefix = "".join(random.choice(letters) for _ in range(3))
        candidate = f"{prefix}2O"
        if not (dest_root / candidate).exists():
            return candidate
    # Fallback deterministic slug if somehow everything collides
    i = 1
    while (dest_root / f"EX{i:02d}2O").exists():
        i += 1
    return f"EX{i:02d}2O"

def _copy_contents_into_empty_folder(src: Path, dest: Path) -> None:
    """Copy everything inside src into dest, a folder that already exists
    and is empty (the staging folder the app claimed, #899)."""
    for entry in sorted(src.iterdir()):
        target = dest / entry.name
        if entry.is_dir():
            shutil.copytree(entry, target, dirs_exist_ok=False)
        else:
            shutil.copy2(entry, target)


def _copy_example_course(src: Path, dest: Path, dest_code: str,
                         into_existing_empty_folder: bool = False,
                         shown_dest=None) -> bool:
    """
    Copy the example course, then make its configuration agree with the folder
    it now lives in. Without the rewrite, a course installed under an alternate
    code still calls itself EXC2O everywhere the config is read.

    With into_existing_empty_folder, dest is the app's empty staging folder
    and the course's contents are copied into it (#899, U4c); shown_dest is
    then the place it will land, which the lines a teacher reads name.
    """
    if shown_dest is None:
        shown_dest = dest
    try:
        if into_existing_empty_folder:
            _copy_contents_into_empty_folder(src, dest)
        else:
            shutil.copytree(src, dest, dirs_exist_ok=False)
    except FileExistsError:
        print(f"⚠️ Destination {dest} already exists; skipping copy.")
        return False
    except Exception as e:
        print(f"❌ Failed to install Example Course: {e}")
        return False

    # The interactive wizard seeds .obsidian into every course it builds;
    # the example course must arrive equally ready to open as a vault.
    try:
        copy_obsidian_defaults(dest, shown_course_dir=shown_dest)
    except Exception as e:
        print(f"⚠️  Unable to install Obsidian defaults: {e}")

    config_path = dest / "course_config.json"
    if config_path.exists() and dest_code != EXAMPLE_COURSE_CODE:
        try:
            with open(config_path, "r", encoding="utf-8") as handle:
                config = json.load(handle)
            config["course_code"] = dest_code
            with open(config_path, "w", encoding="utf-8") as handle:
                json.dump(config, handle, indent=2)
                handle.write("\n")
            print(f"✅ Course code in course_config.json set to {dest_code}")
        except Exception as e:
            print(f"⚠️ Could not update course_config.json with the new code: {e}")

    # Every page of it is as Plantoir wrote it (#1194).
    record = pages_as_they_came.Record(dest)
    for page in dest.rglob("*"):
        record.wrote(page)
    record.save()

    print(f"✅ Example Course installed to: {shown_dest}")
    return True


def install_example_course_noninteractive(courses_root: Path, staging_folder=None) -> bool:
    """
    Install the example course without asking anything. Used when the app
    offers the example course to a teacher who has never made one.

    With staging_folder (#899, U4c) the course is copied into that empty
    hidden folder the app made, which the app then takes in by one rename;
    its code is still chosen against what is in courses/, exactly as without.
    """
    staged_folder = None
    if staging_folder is not None:
        staged_folder = empty_staging_folder_for_the_example(courses_root, staging_folder)
        if staged_folder is None:
            print(REFERENCE_STAGING_REFUSED)
            return False

    source = _find_example_source_dir()
    if not source:
        print("❌ Could not find the example course content.")
        return False

    # The code is chosen against courses/, never the staging folder (empty).
    code_taken_in = courses_root
    dest_code = EXAMPLE_COURSE_CODE
    if (code_taken_in / dest_code).exists():
        dest_code = _generate_alt_example_code(code_taken_in)
        print(f"ℹ️ A course named {EXAMPLE_COURSE_CODE} already exists. Using {dest_code} instead.")

    if staged_folder is not None:
        copied = _copy_example_course(source, staged_folder, dest_code,
                                      into_existing_empty_folder=True,
                                      shown_dest=courses_root / dest_code)
    else:
        copied = _copy_example_course(source, courses_root / dest_code, dest_code)
    if not copied:
        return False

    # This patches the working folder's own Quartz copy, never the course:
    # outside courses/, idempotent, and part of no Undo step (#899).
    ensure_quartz_explorer_anchor()
    # The app reads this line to learn which course was created.
    print(f"EXAMPLE_COURSE_CODE={dest_code}")
    return True


def maybe_install_example_course(courses_root: Path) -> bool:
    """
    Offer to install the Example Course (EXC2O) for new users.
    Copies support/example_course/EXC2O → /teaching/courses/EXC2O (or alt code if taken).
    If installed, ensure the Quartz Explorer omit anchor is present, show hint, and exit.
    Returns True if installed, False otherwise.
    """
    print("\n📦 Optional: Install an Example Course")
    print("The 'EXC2O' course (stands for 'Example Course') demonstrates how content is organized in Obsidian and how Quartz renders it into a site.")
    print("Recommended if you're NEW to this workflow — you can remove it later.")
    install = prompt_yes_no_default("Install the Example Course now?", default=False)
    if not install:
        return False

    src = _find_example_source_dir()
    if not src:
        print("⚠️ Could not find example course content at expected locations. Skipping installation.")
        return False

    dest_code = EXAMPLE_COURSE_CODE
    dest = courses_root / dest_code
    if dest.exists():
        # Generate an alternate code preserving '2O' as the final two characters
        alt = _generate_alt_example_code(courses_root)
        print(f"ℹ️ A course named '{dest_code}' already exists. Using alternate code: {alt}")
        dest_code = alt
        dest = courses_root / dest_code

    if not _copy_example_course(src, dest, dest_code):
        return False

    # Ensure the Quartz patch so hidden items work in preview
    ensure_quartz_explorer_anchor()

    # Print final hint and exit early (as requested)
    print(f"✅ Example Course installed: {dest_code}")
    print("ℹ️ To preview this site, run:")
    print("   " + _cmd_example("preview", dest_code, 1, _HOST_OS))
    print("   (Then open http://localhost:8081 in your browser.)")
    sys.exit(0)
    return True  # not reached

# ---------- Per-course-code example content ---------------------------------
#
# Unlike the standalone Example Course (EXC2O) above, which is copied whole
# under its own code, example CONTENT is poured into a course the teacher is
# creating under their real course code. Each payload lives at
# support/example_content/<CODE>/ and is shaped like this:
#
#   <CODE>/
#     manifest.json      — which folders/files the payload provides, plus
#                          which of them to hide or make expandable, and the
#                          name of the curriculum folder (if any)
#     shared/            — copied into the course root
#     per_section/       — copied into every sectionN/ folder
#
# Two rules keep the install safe to re-run: nothing ever overwrites a file
# that already exists, and only items the teacher kept in the structure
# lists are installed.

EXAMPLE_CONTENT_ROOTS = [
    Path("support/example_content"),
    toolchain_paths.SUPPORT_DIR / "example_content",
    Path(__file__).resolve().parent.parent / "support" / "example_content",
]

# Replaced with the course's real creation timestamp at install time, so
# payload pages need no hardcoded dates.
EXAMPLE_CONTENT_CREATED_SENTINEL = "__CREATED__"

# Class pages instead carry `__CREATED_CLASS_K__`, where K is the class's
# position in the course (1 = the first class of the year). The installer
# turns these into REAL, DISTINCT dates spread across the semester, because
# the All Classes listing sorts by date — with identical dates the most
# recent class cannot float to the top.
EXAMPLE_CONTENT_CLASS_SENTINEL = re.compile(r"__CREATED_CLASS_(\d+)__")


# How many school days pass between one class page and the next. A payload
# sets this in its manifest as `class_weekday_step`: 1 for a course that
# meets every school day — the shape of a 110-hour semestered credit, about
# 86 periods from September to January — and 2 for one that meets every
# other day. Payloads that say nothing keep the every-other-day spacing
# their arcs were written for.
DEFAULT_CLASS_WEEKDAY_STEP = 2


def is_school_day(date) -> bool:
    """
    Weekends and the two fixed holidays a September-to-January course runs
    into: the winter break, and Thanksgiving Monday. A daily arc of about
    86 periods crosses both, and a class page dated December 25 would be
    the first thing a teacher noticed. PA days and board-specific closures
    are NOT modelled — they differ by board, and a date that is a day or
    two out reads as a timetable difference rather than an error.
    """
    if date.weekday() >= 5:
        return False
    if (date.month, date.day) >= (12, 22) or (date.month, date.day) <= (1, 2):
        return False
    if date.month == 10 and date.weekday() == 0 and 8 <= date.day <= 14:
        return False                          # Thanksgiving Monday
    return True


def semester_class_timestamp(class_ordinal: int, reference,
                             weekday_step: int = DEFAULT_CLASS_WEEKDAY_STEP,
                             start_school_day: int = 1) -> str:
    """
    The `created:` timestamp for the K-th class of the semester: at 07:00,
    `weekday_step` school days apart, anchored at September 8 of the current
    school year (the year whose September has most recently begun, or is
    about to). Matches the semestered September-to-January shape of the
    example content, and the 07:00 convention real courses here use.

    `start_school_day` moves the anchor later, counted in school days. It
    exists for HALF CREDITS, which are commonly timetabled back to back:
    Career Studies runs from September and Civics picks up the same period
    when it ends. The second course declares where it starts rather than
    both courses claiming September, which would date two different
    courses onto the same mornings.

    The walk is done on a NAIVE date, and the offset attached only at the
    end. A semester crosses the change off daylight time in November, so
    borrowing the offset that happened to be in force when setup ran would
    stamp every class after it an hour out.
    """
    year = reference.year if reference.month >= 8 else reference.year - 1
    date = datetime(year, 9, 8, 7, 0, 0)
    while not is_school_day(date):
        date += timedelta(days=1)
    remaining_steps = ((class_ordinal - 1) * max(1, weekday_step)
                       + max(0, start_school_day - 1))
    while remaining_steps > 0:
        date += timedelta(days=1)
        if is_school_day(date):
            remaining_steps -= 1
    return date.astimezone().strftime("%Y-%m-%dT%H:%M:%S.000%z")


def replacing_class_sentinels(text: str, reference,
                              weekday_step: int = DEFAULT_CLASS_WEEKDAY_STEP,
                              start_school_day: int = 1) -> str:
    def replace(match):
        return semester_class_timestamp(int(match.group(1)), reference,
                                        weekday_step, start_school_day)
    return EXAMPLE_CONTENT_CLASS_SENTINEL.sub(replace, text)


def first_use_dates(payload_dir: Path, reference,
                    weekday_step: int = DEFAULT_CLASS_WEEKDAY_STEP,
                    start_school_day: int = 1) -> dict:
    """
    Page name -> the date of the FIRST class that links to it. A concept
    taught on Unit 3, Day 5 should carry Unit 3, Day 5's date — that is
    what lets each category page (Conventions, Discussions, ...) list its
    pages in the order the course actually met them, which has meaning
    for students. Pages no class links to are absent from the map and
    inherit the first class date (Unit 1, Day 1) or the install-time date.
    """
    per_section_root = payload_dir / "per_section"
    class_pages = []
    class_date_by_stem = {}
    if per_section_root.is_dir():
        for page in per_section_root.rglob("*.md"):
            with open(page, "r", encoding="utf-8") as handle:
                text = handle.read()
            match = EXAMPLE_CONTENT_CLASS_SENTINEL.search(text)
            if match:
                ordinal = int(match.group(1))
                class_pages.append((ordinal, text))
                class_date = semester_class_timestamp(ordinal, reference, weekday_step,
                                                      start_school_day)
                class_date_by_stem[page.stem] = class_date
    class_pages.sort()

    # The name stops before ], | or #, and before a backslash sitting right
    # in front of one: [[Worksheet\|w]] (the escaped pipe Obsidian writes for
    # an alias inside a table) names Worksheet, not "Worksheet\". Shared
    # contract: contracts/shared-rules.json -> readingALink (#294, #314).
    # A link inside code is an example, not a link, and dates nothing
    # (#313, readingALink.whatIsCode; markdown_code is the one mask).
    link_target_pattern = re.compile(r"!?\[\[([^\]#|]+?)(?=\\?[\]|#])")
    dates = {}
    for ordinal, text in class_pages:
        class_date = semester_class_timestamp(ordinal, reference, weekday_step,
                                              start_school_day)
        for match in markdown_code.matches_outside_code(link_target_pattern, text):
            target = match.group(1).strip().split("/")[-1]
            if target and target != "index" and target not in dates:
                dates[target] = class_date

    # The section landing page (index.md) carries the date of the class it
    # transcludes (e.g. Unit 4, Day 20 or Unit 1, Day 1).
    index_file = per_section_root / "index.md"
    if index_file.is_file():
        with open(index_file, "r", encoding="utf-8") as handle:
            index_text = handle.read()
        for match in markdown_code.matches_outside_code(link_target_pattern, index_text):
            target = match.group(1).strip().split("/")[-1]
            if target in class_date_by_stem:
                dates["index"] = class_date_by_stem[target]
                break

    return dates

# Content that only makes sense alongside the curriculum pages sits between
# these markers (Obsidian comments, so they are invisible on the site even
# if something goes wrong). With curriculum pages excluded, the whole block
# goes; with them included, only the marker lines go.
CURRICULUM_BLOCK_START = "%%curriculum-start%%"
CURRICULUM_BLOCK_END = "%%curriculum-end%%"


def find_example_content_dir(course_code: str) -> Path | None:
    """The payload folder for this course code, or None when there is none."""
    for root in EXAMPLE_CONTENT_ROOTS:
        candidate = root / course_code
        if candidate.is_dir() and (candidate / "manifest.json").exists():
            return candidate
    return None


def load_example_content_manifest(payload_dir: Path) -> dict:
    with open(payload_dir / "manifest.json", "r", encoding="utf-8") as handle:
        return json.load(handle)


SKELETON_ROOTS = [
    Path("support/skeletons"),
    toolchain_paths.SUPPORT_DIR / "skeletons",
    Path(__file__).resolve().parent.parent / "support" / "skeletons",
]


def find_skeleton_dir(course_code: str) -> Path | None:
    """
    The starting skeleton for this course code.

    Every Ontario code has one, shaped for its SUBJECT — a drama course
    opens with Conventions and Warm-Ups, a chemistry course with
    Investigations and Safety in the Lab. The mapping is by three-letter
    prefix (ADA, SCH, MCV…), falling back to the generic skeleton for club
    and custom codes.

    This deliberately knows nothing about example content: a code with
    ready-made pages has a skeleton too, and gets it whenever the teacher
    turns the pages down. The caller decides which of the two is being
    offered.
    """
    prefix = (course_code or "")[:3].upper()
    for root in SKELETON_ROOTS:
        families_file = root / "families.json"
        if not families_file.exists():
            continue
        try:
            with open(families_file, "r", encoding="utf-8") as handle:
                families = json.load(handle)
        except Exception:
            continue
        name = families.get("prefixes", {}).get(prefix) or families.get("default")
        if not name:
            continue
        candidate = root / name
        if candidate.is_dir() and (candidate / "manifest.json").exists():
            return candidate
    return None


def starting_point_intro(course_code: str, label: str, has_payload: bool) -> str:
    """
    What is printed above "Start this course from that skeleton?".

    Two openings, because two different things are true. For a code with no
    ready-made course, saying so is the point — it is why a skeleton is
    being offered at all. For a code that HAS one, the teacher has just
    been asked about it and said no, and telling them there is none would
    be plainly untrue. The app shows this console output to the teacher, so
    it is a sentence they read (GitHub issue #248).

    The rest of the paragraph is identical either way, and is the same
    description the app's own caption gives.
    """
    subject = (label or "this subject").lower()
    if has_payload:
        opening = f"\n🧱 There is also a starting point shaped for {subject}:"
    else:
        opening = (
            f"\n🧱 There is no ready-made course for {course_code}, but there is a"
            f"\nstarting point shaped for {subject}:"
        )
    return (
        opening
        + "\nfolders that suit the subject, four units of class pages to rename,"
        + "\na page explaining what the site can do, and placeholders saying"
        + "\nwhat belongs where."
    )


# What a specific expectation's page is called: "A1.1", "D2.3" — the
# letter-first shape only, the one every payload and skeleton ships (measured:
# 2,214 of them, and no other shape). Deliberately NOT the wider rule
# `build_site.is_expectation_code` has read since #128: this picks "the first
# expectation" by a LEXICAL sort for an install-time rename, and `1.A` sorts
# before `A1.1`, so widening it here would change which page a skeleton's
# placeholder becomes the day a payload carried both.
SPECIFIC_EXPECTATION_STEM = re.compile(r"^([A-Z])(\d+)\.(\d+)$")

# A wiki link or embed, up to the target's own name: "[[A1.1]]",
# "![[A1.1]]", "[[A1.1|the first one]]", "[[Curriculum/A1.1#Examples]]",
# "[[A1.1\|words]]". The last is the escaped pipe Obsidian writes for an
# alias inside a table: the name stops before a backslash sitting right in
# front of ], | or #, and the lookahead is not consumed, so a rename leaves
# the backslash where it was (dropping it would split the table cell).
# Shared contract: contracts/shared-rules.json -> readingALink (#294, #314).
WIKI_LINK_TARGET = re.compile(r"(!?\[\[)([^\]\[|#]+?)(?=\\?[\]|#])")


def primary_curriculum_folder(folders):
    """The first usable name in a `curriculum_folders` list, or None."""
    if not isinstance(folders, list):
        return None
    for name in folders:
        if isinstance(name, str) and name:
            return name
    return None


def curriculum_folders_to_record(saved_config: dict, manifest_folder):
    """
    What `curriculum_folders` this run writes, or None to leave it out (#128).

    * A saved list is kept exactly as it is — the app, or a rename, wrote it.
    * A saved legacy `curriculum_folder` with no list: nothing is written, and
      the legacy key survives untouched through the saved-keys merge below.
      This run used to write `curriculum_folder` from the MANIFEST
      unconditionally, and because that merge only restores keys the fresh
      dict lacks, re-running setup on a course whose folder a rename had
      recorded as "Expectations" put the manifest's "Curriculum" (or null)
      back over it — the rename's whole point undone.
    * Otherwise the folder the payload or skeleton manifest declares, as a
      list of one; nothing when it declares none (a course made from
      scratch), which leaves the build to find its folder by name.

    Whenever the list is written, the legacy `curriculum_folder` is written
    too, naming the list's FIRST (primary) folder, so an older Plantoir reading
    only that key still finds the folder its map comes from. A course with only
    a legacy key keeps it exactly as it is.
    `contracts/file-formats.json` -> `courseConfigKeys`.
    """
    saved_config = saved_config or {}
    saved_list = saved_config.get("curriculum_folders")
    if isinstance(saved_list, list):
        return saved_list
    legacy = saved_config.get("curriculum_folder")
    if isinstance(legacy, str) and legacy:
        return None
    if isinstance(manifest_folder, str) and manifest_folder:
        return [manifest_folder]
    return None


def specific_expectation_stems(curriculum_dir: Path) -> list:
    """
    Every specific expectation page in a curriculum folder, in the order
    the coverage map reads them.
    """
    stems = []
    if not curriculum_dir.is_dir():
        return stems
    for page in sorted(curriculum_dir.glob("*.md")):
        if SPECIFIC_EXPECTATION_STEM.match(page.stem):
            stems.append(page.stem)
    return stems


def expectation_renames_for_skeleton(skeleton_dir: Path, skeleton_manifest: dict,
                                     payload_dir: Path, payload_manifest: dict) -> dict:
    """
    Which expectations the SKELETON's pages point at that the payload's
    curriculum does not have — each mapped to the payload's first specific
    expectation.

    Every skeleton family's `_DUPLICATE ME.md` templates carry a
    "Curriculum connection" block embedding `![[A1.1]]`, the placeholder
    expectation the skeleton ships. When the payload's real expectations
    are installed instead (GitHub issue #251) that embed usually starts
    resolving to something better — ICS4U's own A1.1. But TWO payloads
    have no A1.1 at all: MCMPR11's British Columbia codes begin at D1.1
    and MTH1W's at B1.1. Their templates would embed a page that does not
    exist, and a teacher who duplicates one — which is what the page tells
    them to do — would publish a broken transclusion. Measured on the
    prototype: six such pages in an MCMPR11 course.

    The replacement is the FIRST specific expectation, by the coverage
    map's own ordering, because the block is an illustration of how to
    link rather than a claim about this page: any real expectation reads
    correctly there, and the first is the one a teacher meets first.
    """
    skeleton_folder = skeleton_manifest.get("curriculum_folder")
    payload_folder = payload_manifest.get("curriculum_folder")
    if not skeleton_folder or not payload_folder:
        return {}
    payload_stems = specific_expectation_stems(payload_dir / "shared" / payload_folder)
    if not payload_stems:
        return {}
    first_payload_stem = payload_stems[0]
    renames = {}
    for stem in specific_expectation_stems(skeleton_dir / "shared" / skeleton_folder):
        if stem not in payload_stems:
            renames[stem] = first_payload_stem
    return renames


def retargeted_expectation_references(text: str, renames: dict) -> str:
    """
    Point every link and embed at the expectation that will actually be
    there. Only the TARGET changes; an alias or a heading after it is left
    exactly as written. A link shown inside code is an example and is left
    exactly as written too (#313, readingALink.whenRewritten).
    """
    if not renames:
        return text

    def replacement(match):
        opening = match.group(1)
        target = match.group(2)
        stripped = target.strip()
        name = stripped.split("/")[-1]
        if name not in renames:
            return match.group(0)
        # Whatever folder the link named is kept; only the page changes.
        replaced = stripped[:len(stripped) - len(name)] + renames[name]
        return opening + target.replace(stripped, replaced, 1)

    pieces = []
    carried_to = 0
    for match in markdown_code.matches_outside_code(WIKI_LINK_TARGET, text):
        pieces.append(text[carried_to:match.start()])
        pieces.append(replacement(match))
        carried_to = match.end()
    pieces.append(text[carried_to:])
    return "".join(pieces)


def jurisdiction_name(manifest: dict) -> str:
    """
    What to CALL the curriculum a payload carries — "Ontario", "British
    Columbia", or whatever else a manifest declares.

    The same rule the macOS wizard's own toggle already uses
    (`ExampleContentCatalog.jurisdictionName`), which is why a mac teacher
    reads "Include British Columbia curriculum pages" for MCMPR11 while
    this console told them, in the very next breath, that they were being
    offered "the official Ontario curriculum". Ontario is the fallback
    because every payload written before the key existed is Ontario's.
    """
    explicit = manifest.get("jurisdiction_name")
    if explicit:
        return str(explicit)
    declared = manifest.get("jurisdiction")
    if declared:
        if str(declared).upper() == "BC":
            return "British Columbia"
        if str(declared).upper() == "ON":
            return "Ontario"
        return str(declared)
    return "Ontario"


def starting_point_curriculum_intro(course_code: str, jurisdiction: str,
                                    has_payload_curriculum: bool) -> str:
    """
    What is printed above the skeleton's "Include the … curriculum pages?"
    question.

    Two forms, because two different things are true. For the ~1,900 codes
    with no ready-made course, the skeleton's Curriculum folder really is
    a placeholder waiting for expectations the teacher will add. For one of
    the 38 codes that HAS a payload, the expectations exist — the teacher
    declined the pages, not the curriculum — so they can still come along,
    and saying the folder is empty would be untrue twice over (GitHub issue
    #251).

    The jurisdiction is the payload's own, so a British Columbia teacher is
    not told about Ontario's curriculum.
    """
    if has_payload_curriculum:
        return (
            f"\n🏛️  The {jurisdiction} curriculum for {course_code} can still come"
            "\nalong — every expectation as its own page, so your lessons and tasks"
            "\ncan link to exactly the expectations they address, and the curriculum"
            "\ncoverage map has something to map."
        )
    return (
        "\n🏛️  The skeleton includes an empty Curriculum folder, ready for"
        f"\nthe expectations for {course_code} when you add them."
    )


def curriculum_page_names(payload_dir: Path, manifest: dict) -> set:
    """The page names (file stems) of every curriculum page in the payload."""
    folder_name = manifest.get("curriculum_folder")
    if not folder_name:
        return set()
    curriculum_dir = payload_dir / "shared" / folder_name
    names = set()
    if curriculum_dir.is_dir():
        for page in curriculum_dir.rglob("*.md"):
            if page.stem != "index":
                names.add(page.stem)
    return names


# How a course's pages write their Curriculum connection (#1070): the key in
# course_config.json and its two values. Absent means listed in full. The rule
# and its cases: contracts/shared-rules.json -> curriculumRules.connectionForms.
CONNECTIONS_KEY = "curriculum_connections"
CONNECTIONS_LISTED = "listed"
CONNECTIONS_FOLDED = "folded"
CONNECTION_HEADING = "## Curriculum connection"
CONNECTION_BOX = "> [!INFO]- Curriculum connection"


def connections_form_to_record(course_path: Path, saved_config: dict) -> str | None:
    """
    Which form this course's connections take, or None to record nothing,
    which is listed in full.

    A NEW course starts folded and an existing one stays as it is (ruling
    138). The settings file cannot say which this is, because both apps write
    it before setup runs, so a course is new when it has no page of its own
    yet. Must be asked before setup writes any page.
    """
    saved = saved_config.get(CONNECTIONS_KEY)
    if saved is not None:
        return saved
    for page in course_path.rglob("*.md"):
        # Obsidian's own folder can hold a plugin's README; it is no page.
        if not any(part.startswith(".") for part in page.relative_to(course_path).parts):
            return None
    return CONNECTIONS_FOLDED


def fold_curriculum_connections(text: str) -> str:
    """
    A shipped page with each marked Curriculum connection folded into a box.

    The ready-made and starting pages are kept listed in full, and this turns
    them as a folded course is installed, while the markers still say where
    each connection ends. A marked block that opens with anything else ("In
    the Ministry's words") has one form only and is left alone. A block shown
    as an example in a code fence is turned too, so the example a teacher
    copies is in the form the course uses.
    """
    lines = text.split("\n")
    result = []
    index = 0
    while index < len(lines):
        result.append(lines[index])
        index += 1
        if result[-1].strip() != CURRICULUM_BLOCK_START:
            continue
        end = index
        while end < len(lines) and lines[end].strip() != CURRICULUM_BLOCK_END:
            end += 1
        if end == len(lines) or lines[index].strip() != CONNECTION_HEADING:
            continue
        held = lines[index + 1:end]
        while held and held[0].strip() == "":
            held.pop(0)
        while held and held[-1].strip() == "":
            held.pop()
        result.append(CONNECTION_BOX)
        result.append(">")
        for line in held:
            result.append(("> " + line).rstrip())
        index = end
    return "\n".join(result)


def strip_curriculum_blocks(text: str, keep_content: bool) -> str:
    """
    With keep_content True, only the marker lines are removed. With it
    False, everything between the markers goes too.

    A connection folded into a box (#1070) needs one thing more: a marker line
    was also what kept the box apart from the words beside it. So where the
    line kept before a marker is in a box and the next is not empty, an empty
    line takes the marker's place; otherwise Markdown would read those words
    as the box going on, or two boxes as one. A code fence line ends a box by
    itself, and in the skeletons' own example of a block it is the example's
    closing line, so nothing is added before one. Cases:
    contracts/shared-rules.json -> curriculumRules.connectionForms.
    """
    result_lines = []
    inside_block = False
    marker_just_removed = False
    for line in text.split("\n"):
        stripped = line.strip()
        if stripped == CURRICULUM_BLOCK_START:
            inside_block = True
            marker_just_removed = True
            continue
        if stripped == CURRICULUM_BLOCK_END:
            inside_block = False
            marker_just_removed = True
            continue
        if inside_block and not keep_content:
            continue
        ends_a_box_itself = stripped == "" or stripped.startswith(("```", "~~~"))
        if keep_content and marker_just_removed and not ends_a_box_itself:
            if result_lines and result_lines[-1].lstrip().startswith(">"):
                result_lines.append("")
        marker_just_removed = False
        result_lines.append(line)
    return "\n".join(result_lines)


def unlink_curriculum_references(text: str, page_names: set) -> str:
    """
    With the curriculum pages absent, links to them must not dangle. A
    transclusion line (`![[A1.1]]`) disappears entirely; an inline link
    becomes its visible words (`[[A1.1|the expectation]]` -> the words,
    `[[A1.1]]` -> A1.1).

    The escaped pipe Obsidian writes for an alias inside a table,
    `[[A1.1\\|the expectation]]`, is the same link (#314): the backslash goes
    with it, so the cell keeps its words and stays one cell. A link is
    compared by the page it NAMES, its last path component, so
    `[[Curriculum/A1.1|words]]` is unlinked too (#326) and an unaliased one
    reads as the page name, A1.1 — the folder is one the course does not have.
    Shared contract: contracts/shared-rules.json -> readingALink.
    """
    if not page_names:
        return text

    def replace_link(match):
        is_transclusion = match.group(1) == "!"
        page_name = match.group(2).strip().split("/")[-1].strip()
        alias = match.group(4)
        if page_name not in page_names:
            return match.group(0)
        if is_transclusion:
            return ""
        if alias is not None:
            return alias
        return page_name

    # Name, then an optional heading, then an optional alias whose pipe may
    # be escaped. The heading stops at "[" as Quartz's own pattern does, so
    # a stray "[[" followed by a heading cannot swallow the link after it.
    # (The name still crosses "[", so a stray "[[" with no "#" before the
    # next link still can; not widened here, #314's review F1.)
    link_pattern = re.compile(
        r"(!?)\[\[([^\]#|]+?)(?=\\?[\]|#])\\?(#[^\[\]|]*)?(?:\\?\|([^\]]*))?\]\]")

    # A link inside code is an example of one, and stays as written (#313,
    # readingALink.whatIsCode): the mask is taken over the whole page, since
    # a fence or a span can cross lines, and applied line by line by offset.
    # A link inside a %% comment is not one either (#331), so it is masked too.
    code = markdown_code.not_a_link_ranges(text)
    result_lines = []
    line_start = 0
    for line in text.split("\n"):
        pieces = []
        carried_to = 0
        for match in markdown_code.matches_outside_code(link_pattern, line, code, line_start):
            pieces.append(line[carried_to:match.start()])
            pieces.append(replace_link(match))
            carried_to = match.end()
        pieces.append(line[carried_to:])
        replaced = "".join(pieces)
        line_start += len(line) + 1
        # A line that held only a transclusion (possibly inside a callout)
        # would otherwise linger as an empty shell.
        if replaced != line and replaced.strip() in ("", ">"):
            continue
        result_lines.append(replaced)
    return "\n".join(result_lines)


def per_section_frontmatter(text: str, section_numbers: list) -> str:
    """
    Give a course-level page one `created`/`publish` pair PER SECTION.

    A page at the course root is shared by every section, but the sections
    are not in step: one class may have covered the material a day later,
    or not yet at all. Quartz reads `createdSectionN` / `publishForSectionN`
    at build time (see `process_frontmatter` in build_site.py) and resolves
    them to the plain keys for the section being built, so splitting them
    here is what lets a teacher publish a page to one section and hold it
    back from another.

    Visibility is read from either key and always written as
    `publishForSectionN`. `draft:` is the older spelling with the opposite
    polarity, so it is inverted on the way through; a page carrying only
    `draft:` that came out unsplit would silently share one publish state
    across every section, which is the bug this function exists to prevent.

    A `publish:` value is COPIED, character for character, comment and quotes
    and all: whatever the build makes of `publish: oN`, it makes the same
    thing of `publishForSection1: oN`, so no reader standing between the two
    can invert it. A `draft:` value cannot be copied — it has to be turned
    round — so it is read with the build's own rule (`page_visibility`), which
    until 2026-09-18 was `value.strip().lower() == "true"` here and so
    PUBLISHED a `draft: yes` or `draft: On` page into every section while the
    build went on hiding the unsplit original.

    A value this cannot read — one that runs onto the NEXT line, or a draft
    flag written as a tag or an alias — is written as HELD BACK, and the
    continuation lines go with it rather than being orphaned under whatever
    key follows. A page wrongly held back is one a teacher notices and fixes;
    a page wrongly published is one nobody notices at all.

    Only the frontmatter block is touched — a `draft: true` shown inside a
    fenced code block on a tutorial page is documentation, not metadata.
    """
    if not section_numbers or not text.startswith("---\n"):
        return text
    end = text.find("\n---", 4)
    if end < 0:
        return text
    head = text[4:end]
    rest = text[end:]

    head_lines = head.split("\n")

    def trim(line):
        return page_visibility.trim(line)

    def is_comment(line):
        return page_visibility.is_comment_line(line)

    # The reader's own key shapes: `publish :` and `"publish":` are the same
    # key to YAML, and `publish:x` is NOT a key at all — it is one plain
    # scalar. The LAST line naming a key wins, because that is the one PyYAML
    # keeps when a page carries the same key twice; taking the first carried
    # the value the build throws away.
    key_line = re.compile(r"^[\"']?(created|draft|publish)[\"']?[ \t]*:(?=[ \t]|$)(.*)$")

    values = {}          # key -> (raw value, does it run onto the next line?)
    taken = set()        # line numbers this function is responsible for
    for index, line in enumerate(head_lines):
        match = key_line.match(line)
        if not match:
            continue
        key, raw = match.group(1), match.group(2)
        taken.add(index)
        # A value written BELOW the key, indented under it, belongs to the key
        # — and cannot be copied onto another key's line. Those lines are
        # taken too: leaving them behind orphans an indented scalar under
        # whatever key happens to follow, which the build cannot parse (it
        # stopped the build until #246, and hides the page and names it since).
        #
        # Blank lines and COMMENTS AT ANY INDENT are stepped over rather than
        # stopping the scan, because YAML steps over them: `draft:` then a
        # blank line then an indented `true` hides the page, measured, and a
        # scan that stopped at the blank called the key null and published it
        # into every section. A comment is not a value, so a complete value
        # followed by an indented `# note` does NOT continue — and the note
        # is the teacher's, so it stays where they wrote it.
        #
        # "At any indent" was `line_below[:1] in (" ", "\t") and
        # is_comment(...)` until 2026-09-19, so a COLUMN-0 note between a key
        # and its value ended the scan. Measured: `publish:` / `# note` /
        # `  false` is HIDDEN before the split and VISIBLE in section 1 after
        # it, and `publish: false` / `# note` / `  false` — a page that
        # already does not build — is split into two that still do not. The
        # reader (`page_visibility.read_scalar`, via `build_site`) and the mac
        # and Windows writers all step over a comment at any indent; this was
        # the fourth implementation and the odd one out. The consequence to
        # know: a column-0 note BETWEEN a key and its value is now taken WITH
        # the value, which is what the rule already said — a note with a real
        # value under it goes with the value — while a note with nothing under
        # it is still left exactly where the teacher wrote it.
        continues = False
        follow = index + 1
        last_value_line = index
        while follow < len(head_lines):
            line_below = head_lines[follow]
            if trim(line_below) == "" or is_comment(line_below):
                follow += 1
                continue
            if line_below[:1] not in (" ", "\t"):
                break
            continues = True
            last_value_line = follow
            follow += 1
        for swallowed in range(index + 1, last_value_line + 1):
            taken.add(swallowed)
        values[key] = (raw, continues)
    if not values:
        return text

    if "publish" in values:
        raw, continues = values["publish"]
        if continues:
            # The value is on the line below, which cannot be copied onto
            # another key's line, so it is written as held back.
            publish = "false"
        elif page_visibility.trim(raw) == "":
            # `publish:` with nothing after it is a null, which PUBLISHES the
            # page. Copying the emptiness keeps it that way; writing "false"
            # here would hide a page at course setup that the teacher's own
            # file publishes.
            publish = ""
        elif not page_visibility.is_complete_on_its_own_line(raw):
            publish = "false"
        else:
            # Copied character for character: whatever the build makes of the
            # original it makes of the copy, so nothing between them can
            # invert it.
            publish = page_visibility.trim(raw)
    elif "draft" in values:
        raw, continues = values["draft"]
        if continues:
            publish = "false"
        else:
            draft_answer = page_visibility.draft_family_answer(raw)
            publish = "true" if draft_answer == page_visibility.VISIBLE else "false"
    else:
        publish = None

    # Written section by section, so a teacher scanning the top of a page
    # reads each section's pair together.
    block = []
    for number in section_numbers:
        if "created" in values:
            created = page_visibility.trim(values["created"][0])
            block.append(f"createdSection{number}: {created}".rstrip())
        if publish is not None:
            block.append(f"publishForSection{number}: {publish}".rstrip())

    out = []
    for index, line in enumerate(head_lines):
        if index in taken:
            if block:
                out.extend(block)
                block = []
            continue
        out.append(line)
    return "---\n" + "\n".join(out) + rest


def prompt_unit_word(saved_config: dict, has_been_set_up_before: bool) -> str:
    """
    Ask what this course calls a unit, defaulting to "Unit".

    Only the first word is offered. A teacher who says "Thread" almost
    certainly still says "Day 3", and a second configurable word would double
    the migration for something nobody asked for.

    **Not asked at all once the course has a configuration.** The word is applied to the
    ready-made pages as they are POURED, so changing it on a re-run would
    rewrite the configuration and rename nothing: the pages would still say
    "Unit 2, Day 3" and the build would have stopped recognising them —
    "built, and then recognised by nothing", the exact state this whole piece
    exists to prevent. Renaming a course already in use is the app's job
    (Course Settings → Rename…, since 2026-09-10): it renames every class
    page, retitles it and follows the links, with a backup first. This
    launcher only says where to go.
    """
    current = class_pages.word_from_config(saved_config)
    if has_been_set_up_before:
        # A numbered course (a club, #267) chose its word with its scheme when
        # it was made, and neither can be changed afterwards — so there is no
        # Rename… to point at, and the sentence after the header says the rest.
        if class_pages.scheme_from_config(saved_config) == class_pages.NUMBERED_SCHEME:
            return current
        if current != class_pages.DEFAULT_UNIT_WORD:
            # Shown cleaned of control characters (#780), as a saved value
            # from course_config.json; what is returned is the word itself.
            print(f"\n📘 This course calls its units “{course_names.cleaned(str(current))}”. To change that, use "
                  f"Rename… beside the word in Plantoir's Course Settings, which renames "
                  f"the class pages too.")
        return current
    print("\nClass pages are named like “Unit 1, Day 1”.")
    print("Some teachers organise by Module or Thread instead.")
    entry = answer_to(f"What do you call a unit? [Default: {course_names.cleaned(str(current))}]: ").strip()
    chosen = entry if entry else current
    # A word with a digit in it would make "Module2 1, Day 1", and a word with
    # a comma would make a name no rule can read back. Refusing is kinder than
    # accepting and producing pages nothing recognises.
    if not chosen or any(character.isdigit() for character in chosen) or "," in chosen:
        print("That name would make class pages Plantoir cannot read back. Using "
              f"“{class_pages.DEFAULT_UNIT_WORD}”.")
        return class_pages.DEFAULT_UNIT_WORD
    return chosen


def renamed_for_unit_word(destination: Path, unit_word: str) -> Path:
    """
    Where a payload page lands once the course's own word is applied.

    Only the file's own NAME changes, never a folder along the way: payload
    folders are called things like "All Classes" and "Tasks", and a folder
    beginning with the word would be renamed by the page rule for no reason.
    The date lookup upstream keys off the SOURCE stem, so renaming the
    destination cannot disturb which class date a page is given.
    """
    if unit_word == class_pages.DEFAULT_UNIT_WORD:
        return destination
    return destination.with_name(class_pages.renamed(destination.name, unit_word))


def install_payload_file(source: Path, destination: Path, now_str: str,
                         include_curriculum: bool, page_names: set,
                         section_number: int | None = None,
                         reference=None,
                         first_use_date: str | None = None,
                         shared_sections: list | None = None,
                         course_code: str | None = None,
                         course_name: str | None = None,
                         weekday_step: int = DEFAULT_CLASS_WEEKDAY_STEP,
                         start_school_day: int = 1,
                         unit_word: str = class_pages.DEFAULT_UNIT_WORD,
                         expectation_renames: dict | None = None,
                         folds_connections: bool = False,
                         record: pages_as_they_came.Record | None = None) -> bool:
    """
    One file from payload to course. Markdown is adjusted on the way
    through; everything else is copied as-is. Existing files are never
    touched. Returns True when a file was written.

    `unit_word` is the teacher's word for a unit. A course that says "Module"
    gets its pages named, titled and linked "Module 2, Day 3" as they are
    poured, so nothing needs renaming afterwards. Changing the word once the
    course is in use is Plantoir's Course Settings → Rename…, which renames
    the class pages and follows the links; it is not this launcher's job.

    `folds_connections` turns each Curriculum connection into a box (#1070).
    `record` notes the page as it was WRITTEN, after every change above
    (#1194): the copy Plantoir ships is not what the course is given.
    """
    if destination.exists():
        return False
    destination.parent.mkdir(parents=True, exist_ok=True)
    if source.suffix.lower() != ".md":
        shutil.copy2(source, destination)
        return True
    with open(source, "r", encoding="utf-8") as handle:
        text = handle.read()
    if reference is not None:
        text = replacing_class_sentinels(text, reference, weekday_step,
                                         start_school_day)
    if first_use_date is not None:
        text = text.replace(
            f"created: {EXAMPLE_CONTENT_CREATED_SENTINEL}",
            f"created: {first_use_date}"
        )
    text = text.replace(EXAMPLE_CONTENT_CREATED_SENTINEL, now_str)
    if section_number is not None:
        text = text.replace("__SECTION_NUMBER__", str(section_number))
    if course_code:
        text = text.replace("__COURSE_CODE__", course_code)
    if course_name:
        text = text.replace("__COURSE_NAME__", course_name)
    text = class_pages.rewritten(text, unit_word)
    text = retargeted_expectation_references(text, expectation_renames or {})
    if folds_connections:
        text = fold_curriculum_connections(text)
    text = strip_curriculum_blocks(text, keep_content=include_curriculum)
    if not include_curriculum:
        text = unlink_curriculum_references(text, page_names)
    if shared_sections:
        text = per_section_frontmatter(text, shared_sections)
    with open(destination, "w", encoding="utf-8") as handle:
        handle.write(text)
    if record is not None:
        record.wrote(destination)
    return True


def install_example_content(course_path: Path, payload_dir: Path, manifest: dict,
                            section_numbers: list, now_str: str,
                            include_curriculum: bool,
                            shared_folders: list, shared_files: list,
                            per_section_folders: list, per_section_files: list,
                            reference=None,
                            course_code: str | None = None,
                            course_name: str | None = None,
                            unit_word: str = class_pages.DEFAULT_UNIT_WORD,
                            expectation_renames: dict | None = None,
                            folds_connections: bool = False,
                            record: pages_as_they_came.Record | None = None) -> int:
    """
    Pour the payload into the course. Only top-level items the teacher kept
    in the structure lists are installed; the curriculum folder also needs
    its own flag. Returns the number of files written.
    """
    page_names = curriculum_page_names(payload_dir, manifest)
    curriculum_folder = manifest.get("curriculum_folder")
    weekday_step = int(manifest.get("class_weekday_step", DEFAULT_CLASS_WEEKDAY_STEP))
    # Which school day the course's first class lands on. 1 for anything
    # starting in September; a later number for the second half credit in
    # a pair, which begins when the first one finishes.
    start_school_day = int(manifest.get("class_start_school_day", 1))
    class_use_dates = (first_use_dates(payload_dir, reference, weekday_step,
                                       start_school_day)
                       if reference is not None else {})
    first_class_date = (semester_class_timestamp(1, reference, weekday_step,
                                                start_school_day)
                        if reference is not None else None)
    written = 0

    def top_level_allowed(entry: Path, allowed_folders: list, allowed_files: list) -> bool:
        if entry.name == curriculum_folder:
            return include_curriculum and entry.name in allowed_folders
        if entry.is_dir():
            return entry.name in allowed_folders
        # A payload's index.md is the landing page of the folder it sits
        # in (e.g. the section's own front page) — always welcome.
        if entry.name == "index.md":
            return True
        return entry.name in allowed_files

    shared_root = payload_dir / "shared"
    if shared_root.is_dir():
        for entry in sorted(shared_root.iterdir()):
            if not top_level_allowed(entry, shared_folders, shared_files):
                continue
            sources = entry.rglob("*") if entry.is_dir() else [entry]
            for source in sources:
                if source.is_dir():
                    continue
                destination = renamed_for_unit_word(
                    course_path / source.relative_to(shared_root), unit_word
                )
                if install_payload_file(source, destination, now_str,
                                        include_curriculum, page_names,
                                        first_use_date=class_use_dates.get(source.stem) or first_class_date,
                                        shared_sections=section_numbers,
                                        course_code=course_code,
                                        course_name=course_name,
                                        unit_word=unit_word,
                                        expectation_renames=expectation_renames,
                                        folds_connections=folds_connections,
                                        record=record):
                    written += 1

    per_section_root = payload_dir / "per_section"
    if per_section_root.is_dir():
        for sec in section_numbers:
            section_path = course_path / f"section{sec}"
            for entry in sorted(per_section_root.iterdir()):
                if not top_level_allowed(entry, per_section_folders, per_section_files):
                    continue
                sources = entry.rglob("*") if entry.is_dir() else [entry]
                for source in sources:
                    if source.is_dir():
                        continue
                    destination = renamed_for_unit_word(
                        section_path / source.relative_to(per_section_root), unit_word
                    )
                    if install_payload_file(source, destination, now_str,
                                            include_curriculum, page_names,
                                            section_number=sec,
                                            reference=reference,
                                            first_use_date=class_use_dates.get(source.stem) or first_class_date,
                                            course_code=course_code,
                                            course_name=course_name,
                                            weekday_step=weekday_step,
                                            start_school_day=start_school_day,
                                            unit_word=unit_word,
                                            expectation_renames=expectation_renames,
                                            folds_connections=folds_connections,
                                            record=record):
                        written += 1

    return written


def install_curriculum_from_payload(course_path: Path, payload_dir: Path,
                                    manifest: dict, section_numbers: list,
                                    now_str: str, destination_folder: str,
                                    reference=None,
                                    course_code: str | None = None,
                                    course_name: str | None = None,
                                    unit_word: str = class_pages.DEFAULT_UNIT_WORD,
                                    folds_connections: bool = False,
                                    record: pages_as_they_came.Record | None = None) -> int:
    """
    Pour ONLY the curriculum pages of a payload into a course that is
    starting from its subject's skeleton instead. Returns the number of
    files written.

    A teacher who declines the ready-made pages for one of the 38 codes
    that have them still gets the skeleton (GitHub issue #248) — and the
    skeleton's Curriculum folder holds nothing but a generic index and a
    placeholder expectation called A1.1. The curriculum coverage map is
    built from those pages, so without this the map either cannot be built
    at all or is drawn over one fake expectation, which is worse: a feature
    reporting success while being entirely wrong (GitHub issue #251).

    Deliberately a walk of its own rather than a restricted second call to
    `install_example_content`. That installer's `top_level_allowed` lets
    any `index.md` through unconditionally, so a narrowed call would also
    pour the payload's own section landing page into a course that is
    taking none of the payload's pages — every one of the 38 payloads has
    one.

    `destination_folder` is the SKELETON's curriculum folder name, because
    that is the name the course's `course_config.json` records and the name
    the build looks in. All 38 payloads and all 50 skeleton families call
    it "Curriculum" today (measured 2026-09-21); naming it explicitly means
    a future payload that disagreed lands where the build will look rather
    than in an orphan folder.

    Must run BEFORE the skeleton is installed: `install_payload_file`
    refuses a destination that already exists, so the real expectations
    have to claim their names ahead of the placeholders.
    """
    source_folder = manifest.get("curriculum_folder")
    if not source_folder or not destination_folder:
        return 0
    curriculum_root = payload_dir / "shared" / source_folder
    if not curriculum_root.is_dir():
        return 0

    page_names = curriculum_page_names(payload_dir, manifest)
    weekday_step = int(manifest.get("class_weekday_step", DEFAULT_CLASS_WEEKDAY_STEP))
    start_school_day = int(manifest.get("class_start_school_day", 1))
    # The same dates the payload's own install would give these pages: an
    # expectation first transcluded by Unit 3, Day 5 carries that day's
    # date, so the folder lists in the order a course meets them.
    class_use_dates = (first_use_dates(payload_dir, reference, weekday_step,
                                       start_school_day)
                       if reference is not None else {})
    first_class_date = (semester_class_timestamp(1, reference, weekday_step,
                                                 start_school_day)
                        if reference is not None else None)

    written = 0
    for source in sorted(curriculum_root.rglob("*")):
        if source.is_dir():
            continue
        destination = renamed_for_unit_word(
            course_path / destination_folder / source.relative_to(curriculum_root),
            unit_word
        )
        if install_payload_file(source, destination, now_str,
                                True, page_names,
                                first_use_date=class_use_dates.get(source.stem) or first_class_date,
                                shared_sections=section_numbers,
                                course_code=course_code,
                                course_name=course_name,
                                unit_word=unit_word,
                                folds_connections=folds_connections,
                                record=record):
            written += 1
    return written


# ---------- NEW: Timetable section numbers prompt ---------------------------

def prompt_section_numbers(num_sections: int, saved_config: dict) -> list[int]:
    """
    Ask the teacher to enter the timetable section numbers (e.g., 1,3,4).
    Enforces uniqueness and exact count == num_sections.
    """
    prev = saved_config.get("section_numbers")
    if isinstance(prev, list) and prev:
        default_list = [int(x) for x in prev]
    else:
        default_list = list(range(1, num_sections + 1))
    default_str = ",".join(str(x) for x in default_list)

    print(f"\nYou indicated you teach {num_sections} section(s).")
    print("Enter the timetable section numbers for YOUR sections (e.g., 1,3,4).")
    entry = answer_to(f"> [Default: {default_str}]: ").strip()

    if not entry:
        return default_list

    try:
        parts = [p.strip() for p in entry.split(",") if p.strip() != ""]
        nums = [int(p) for p in parts]
    except ValueError:
        print("Invalid input. Please enter comma-separated integers like 1,3,4.")
        return prompt_section_numbers(num_sections, saved_config)

    if len(nums) != num_sections:
        print(f"Please provide exactly {num_sections} unique numbers.")
        return prompt_section_numbers(num_sections, saved_config)
    if len(set(nums)) != len(nums):
        print("Duplicate numbers detected. Please enter unique section numbers.")
        return prompt_section_numbers(num_sections, saved_config)
    if any(n <= 0 for n in nums):
        print("Section numbers must be positive integers.")
        return prompt_section_numbers(num_sections, saved_config)

    return sorted(nums)

# ---------- NEW: Obsidian defaults copier -----------------------------------

CANDIDATE_OBSIDIAN_DEFAULTS_PATHS = [
    Path("support/obsidian_defaults") / ".obsidian",
    toolchain_paths.SUPPORT_DIR / "obsidian_defaults" / ".obsidian",
    Path(__file__).resolve().parent.parent / "support" / "obsidian_defaults" / ".obsidian",
    Path(__file__).resolve().parent / "support" / "obsidian_defaults" / ".obsidian",
]

def _find_obsidian_defaults_dir() -> Path | None:
    for p in CANDIDATE_OBSIDIAN_DEFAULTS_PATHS:
        if p.exists() and p.is_dir():
            return p
    return None

def copy_obsidian_defaults(course_dir: Path, shown_course_dir=None) -> None:
    """
    Copy support/obsidian_defaults/.obsidian into the given course_dir.
    - If course_dir/.obsidian already exists, merge without overwriting existing files.
    - If not found, print a warning and continue silently.
    - shown_course_dir, when given, is the folder the line names instead:
      the place a course built in a hidden staging folder will land (#899).
    """
    src = _find_obsidian_defaults_dir()
    if not src:
        print("⚠️  Obsidian defaults not found (support/obsidian_defaults/.obsidian). Skipping.")
        return

    dest = course_dir / ".obsidian"
    copied_count = 0
    skipped_count = 0

    dest.mkdir(parents=True, exist_ok=True)

    for root, dirs, files in os.walk(src):
        rel_root = Path(root).relative_to(src)
        target_root = dest / rel_root
        target_root.mkdir(parents=True, exist_ok=True)
        for fname in files:
            sfile = Path(root) / fname
            dfile = target_root / fname
            if dfile.exists():
                skipped_count += 1
                continue  # do not clobber teacher's existing settings
            try:
                shutil.copy2(sfile, dfile)
                copied_count += 1
            except Exception as e:
                print(f"⚠️  Could not copy '{sfile}' → '{dfile}': {e}")

    shown_dest = dest
    if shown_course_dir is not None:
        shown_dest = Path(shown_course_dir) / ".obsidian"
    if copied_count > 0:
        print(f"✅ Obsidian defaults installed to {shown_dest} ({copied_count} new file(s); {skipped_count} skipped).")
    else:
        print(f"ℹ️  Obsidian defaults already present at {shown_dest} (no changes).")

# ---------- Main setup flow (baseline preserved + backups + defaults) -------

def class_folder_to_record(per_section_folders: list, saved_config: dict) -> str:
    """
    The `class_folder` a (re-)run writes: the one already recorded when it is
    still in the list, else the old guess. The recorded answer is passed in
    because the guess alone reads ["Resources", "All Meetings"] as
    "Resources" — measured for #267 — and the dict this goes into wins over
    the saved configuration, so a club the app had set up correctly would
    have been rewritten to look for its meetings in the wrong folder.
    """
    return class_pages.folder_name({
        "per_section_folders": per_section_folders,
        "class_folder": saved_config.get("class_folder"),
    })


class ClubStart:
    """
    What a course whose pages carry ONE number starts with (#267): each
    section's front page headed with the course's own words and showing the
    first page, and that first page — "Week 1" — in the class folder.

    Only the heading line and the embed are written into the front page, and
    only when the front page is new. The first page is PUBLISHED: the front
    page embeds it, and a student site whose landing page shows a withheld
    page is exactly what the assistant's repointing exists to prevent — it
    only moves the embed when a VISIBLE page is newer, so it would not fix
    this one. It carries no `unit-1` tag: a club has no units, and the tag
    would make a Quartz tag page listing every meeting.
    """

    DEFAULT_HEADING = "Most Recent Meeting"

    def __init__(self, word: str, heading: str, class_folder: str):
        self.word = word
        self.heading = heading
        self.class_folder = class_folder

    @classmethod
    def from_config(cls, config: dict) -> "ClubStart":
        heading = str(config.get("front_page_heading") or "").strip() or cls.DEFAULT_HEADING
        return cls(
            word=class_pages.word_from_config(config),
            heading=heading,
            class_folder=class_pages.folder_name(config),
        )

    @property
    def first_page_title(self) -> str:
        return f"{self.word} 1"

    def front_page_body(self) -> str:
        return f"# {self.heading}\n\n![[{self.first_page_title}]]\n"

    def first_page_text(self, now_str: str) -> str:
        return (
            "---\n"
            f"title: {self.first_page_title}\n"
            "publish: true\n"
            f"created: {now_str}\n"
            "transcludeTitleSize: h2\n"
            "enableToc: false\n"
            "excludeBacklinks: true\n"
            "---\n"
            "%%\n"
            f"This is the first page in {self.class_folder}. Add one for each time\n"
            f"the group meets — {self.word} 2, {self.word} 3, and so on — and the\n"
            "front page shows the newest one you have published.\n"
            "%%\n"
            "\n"
            "## Agenda\n"
            "\n"
            "1. \n"
        )

    def write_first_page(self, section_path: Path, now_str: str,
                         record: pages_as_they_came.Record | None = None) -> None:
        """
        The first page, for a section being MADE — never on a re-run.

        A section whose front page (`index.md`) already exists has been set
        up before, so a missing "Week 1" there is one the teacher deleted.
        Guarding on the page alone (the first version) recreated it on every
        command-line re-run of setup, published and dated NOW — the newest
        visible meeting, so the front page would follow it (#267
        implementation review). Called BEFORE the front page is written, so
        a new section still gets both.
        """
        if (section_path / "index.md").exists():
            return
        folder = section_path / self.class_folder
        folder.mkdir(parents=True, exist_ok=True)
        page = folder / f"{self.first_page_title}.md"
        if page.exists():
            return
        with open(page, "w", encoding="utf-8") as f:
            f.write(self.first_page_text(now_str))
        if record is not None:
            record.wrote(page)


# Where a course made here deploys, unless its saved file says otherwise.
# The same value as contracts/app-rules.json -> publishingDestinations.
# newCourseDefault, which scripts/test_setup_course_deploy_target.py holds it
# to; a constant rather than a read of the contract so that setting up a
# course never depends on finding the contract file.
NEW_COURSE_DEPLOY_TARGET = "cloudflare_pages"


# The hidden folder both apps build a reference course in before renaming it
# into place. The same text as `ReferenceStaging.prefix` on the mac and
# `ReferenceStaging.Prefix` on Windows, and the shape
# contracts/course-management.json -> courseCode.commandLine refuses at the
# code prompt; scripts/test_setup_course_reference_staging.py holds them
# together.
REFERENCE_STAGING_PREFIX = ".plantoir-importing-"

# Said, and the run stops with exit 1 having written nothing, when
# --reference-staging-folder names anything but a staging folder that already
# holds a reference course's settings.
REFERENCE_STAGING_REFUSED = "❌ This folder cannot be set up this way."

# Said, and the run stops with exit 1, when a course being made for reference
# would end up without the ready-made pages it was made for (#572, plan review
# H3). A reference course is locked once it is made, so a course holding a
# skeleton or nothing would be worthless and could not be repaired; the app
# removes the staging folder and tells the teacher plainly.
REFERENCE_PAGES_NOT_INSTALLED = (
    "❌ The ready-made pages for {code} could not be installed, "
    "so this course was not kept for reference."
)


def staging_folder_of_the_right_shape(base_path, folder_name):
    """The staging folder, or None when its name or kind is refused.

    The shape every staging door asks first (#572, #899): a bare folder name
    beginning with REFERENCE_STAGING_PREFIX and longer than it, directly
    inside courses/, a real folder and not a link.
    """
    if not isinstance(folder_name, str):
        return None
    if not folder_name.startswith(REFERENCE_STAGING_PREFIX):
        return None
    if len(folder_name) <= len(REFERENCE_STAGING_PREFIX):
        return None
    if not _is_a_bare_folder_name(folder_name):
        return None
    folder = Path(base_path) / folder_name
    if folder.is_symlink() or not folder.is_dir():
        return None
    return folder


def _staged_settings(folder):
    """The staged course_config.json as a dict, or None when it is missing,
    a link, unreadable or not an object."""
    config_path = folder / "course_config.json"
    if config_path.is_symlink() or not config_path.is_file():
        return None
    try:
        with open(config_path, "r", encoding="utf-8") as f:
            saved = json.load(f)
    except (OSError, ValueError):
        return None
    if not isinstance(saved, dict):
        return None
    return saved


def _staged_course_code(saved):
    """The settings' course code as stored, or None when the rule refuses it
    (the clash with an existing course is not asked here)."""
    raw_code = saved.get("course_code")
    if not isinstance(raw_code, str):
        return None
    code = normalized_course_code(raw_code)
    if code == "" or not _is_a_bare_folder_name(code):
        return None
    if course_code_trouble(code) is not None:
        return None
    return code


def _a_course_already_has_code(base_path, code):
    """True when courses/<CODE> is already there, or another entry of
    courses/ names the same code: the clash a new code is asked (#899)."""
    if (Path(base_path) / code).exists():
        return True
    existing_codes = []
    for entry in Path(base_path).iterdir():
        if not entry.name.startswith("."):
            existing_codes.append(entry.name)
    return course_code_trouble(code, existing_codes) is not None


def live_staging_course(base_path, folder_name):
    """The staging folder and its course code for a new live course, or None.

    The door the apps use to make a new course whole in a hidden folder that
    Undo then takes in by one rename (#899, U4c): setupIntoStaging's shape,
    holding a course_config.json that does NOT keep the course for reference
    and whose code the rule accepts, with no course of that code already in
    courses/. Anything else is refused, and nothing is written.
    """
    folder = staging_folder_of_the_right_shape(base_path, folder_name)
    if folder is None:
        return None
    saved = _staged_settings(folder)
    if saved is None:
        return None
    if saved.get("kept_for_reference") is True:
        return None
    code = _staged_course_code(saved)
    if code is None:
        return None
    if _a_course_already_has_code(base_path, code):
        return None
    return folder, code


def empty_staging_folder_for_the_example(base_path, folder_name):
    """The empty staging folder the example course is copied into, or None
    (#899, U4c): setupIntoStaging's shape, and nothing inside it, because the
    app made it a moment ago."""
    folder = staging_folder_of_the_right_shape(base_path, folder_name)
    if folder is None:
        return None
    for _entry in folder.iterdir():
        # One entry is enough: the folder is not the app's fresh claim.
        return None
    return folder


def reference_staging_course(base_path, folder_name):
    """The staging folder and its course code, or None when it is refused.

    The second door into this script (#572), used only by the two apps when a
    teacher makes a course straight onto the Reference Courses shelf. It
    accepts exactly one shape: a bare folder name beginning with
    REFERENCE_STAGING_PREFIX, directly inside courses/, not a link, holding a
    course_config.json that is not a link either and that already carries
    `kept_for_reference: true` and a course code the rule accepts. A live
    course of the same code is the point of the door, so the clash check is
    not asked. Anything else is refused, and nothing is written.
    """
    folder = staging_folder_of_the_right_shape(base_path, folder_name)
    if folder is None:
        return None
    config_path = folder / "course_config.json"
    if config_path.is_symlink() or not config_path.is_file():
        return None
    try:
        with open(config_path, "r", encoding="utf-8") as f:
            saved = json.load(f)
    except (OSError, ValueError):
        return None
    if not isinstance(saved, dict):
        return None
    if saved.get("kept_for_reference") is not True:
        return None
    raw_code = saved.get("course_code")
    if not isinstance(raw_code, str):
        return None
    code = normalized_course_code(raw_code)
    if code == "" or not _is_a_bare_folder_name(code):
        return None
    if course_code_trouble(code) is not None:
        return None
    return folder, code


def setup_course(no_backup: bool = False, reference_staging_folder=None, staging_folder=None):
    print("📚 Welcome to the Course Setup Script!\n")

    base_path = toolchain_paths.COURSES_DIR

    # A course made straight onto the Reference Courses shelf (#572) is set
    # up inside the app's own hidden staging folder, never under its code:
    # the code may belong to a live course this run must not touch. A new
    # live course the app makes (#899, U4c) is built the same way, so that it
    # is taken in whole by one rename. Neither the code prompt nor the
    # Example Course offer is asked, and no backup is made, because the app
    # made the folder seconds ago.
    for_reference = reference_staging_folder is not None
    in_staging = for_reference or staging_folder is not None
    if for_reference:
        staged = reference_staging_course(base_path, reference_staging_folder)
        if staged is None:
            print(REFERENCE_STAGING_REFUSED)
            sys.exit(1)
        course_path, course_code = staged
    elif in_staging:
        staged = live_staging_course(base_path, staging_folder)
        if staged is None:
            print(REFERENCE_STAGING_REFUSED)
            sys.exit(1)
        course_path, course_code = staged
    else:
        # --- NEW: Offer to install the Example Course (EXC2O) ---------------
        try:
            maybe_install_example_course(base_path)
        except SystemExit:
            # early exit is expected after example install
            return
        except Exception as e:
            print(f"⚠️ Example Course installation step encountered an error and will be skipped: {e}")

        # The same rule both apps ask of a code (#402); a leading dot is still
        # refused first, whatever is on disk. See ask_for_course_code.
        course_code = ask_for_course_code(base_path)
        course_path = base_path / course_code

    # --- NEW: Automatic backup BEFORE any mutations -------------------------
    try:
        if course_path.exists() and not no_backup and not in_staging:
            backup_root = base_path / "_backups"
            backup_existing_course_dir(course_path, backup_root)
    except Exception as e:
        print(f"⚠️ Backup warning: {e}")
        print("   Proceeding without backup due to the error above.")

    # Ensure the course directory exists (original behavior)
    course_path.mkdir(parents=True, exist_ok=True)

    # The lines a teacher reads under Show Details name where the course
    # will land, never the hidden staging folder it is built in (#899, U4c).
    # A course made for reference keeps naming its staging folder.
    shown_course_path = course_path
    if in_staging and not for_reference:
        shown_course_path = base_path / course_code

    # --- NEW: Always ensure a course-level Media folder & announce purpose ---
    media_path = course_path / "Media"
    media_path.mkdir(parents=True, exist_ok=True)
    # Drop a .gitkeep so it appears in version control even when empty
    try:
        (media_path / ".gitkeep").touch(exist_ok=True)
    except Exception:
        pass
    print("\n🗂️  'Media' folder")
    print("A course-level folder named 'Media' has been ensured at:")
    print(f"   {shown_course_path / 'Media'}")
    print("Use it to store larger binary assets (images, short videos, PDFs).")
    print("It is automatically hidden from the site's Explorer and shared across all sections.")
    print("Note: You do not need to add 'Media' to any folder lists below—it's created for you.\n")

    # --- NEW: Copy Obsidian defaults into the new/existing course folder ----
    # This seeds sensible defaults (e.g., attachments saved to 'Media').
    try:
        copy_obsidian_defaults(course_path, shown_course_dir=shown_course_path)
    except Exception as e:
        print(f"⚠️  Unable to install Obsidian defaults: {e}")

    config_path = course_path / "course_config.json"
    saved_config = {}
    if config_path.exists():
        with open(config_path, "r", encoding="utf-8") as f:
            saved_config = json.load(f)
    connections_form = connections_form_to_record(course_path, saved_config)
    folds_connections = connections_form == CONNECTIONS_FOLDED

    # Cleaned where it is read (#780): the saved name and a looked-up name
    # before the prompt shows them as its default (an ESC or a line break
    # from the file would otherwise reach the terminal), and the answer
    # again, since a typed name can hold a tab, before it goes into
    # course_config.json, the page templates and each section's front page
    # title.
    saved_name = course_names.cleaned(str(saved_config.get("course_name") or ""))
    if saved_config.get("course_name") is not None and not saved_name.strip():
        # A name left empty in either app stays empty (Russell, 2026-12-23):
        # the prompt offers the name shown in its place, and taking it leaves
        # the course with no name, so what is shown follows the code.
        shown_instead = course_names.name_shown("", course_code)
        course_name = prompt_with_default("Enter the course name you wish to use", shown_instead)
        if course_name == shown_instead:
            course_name = ""
    elif saved_name:
        course_name = prompt_with_default("Enter the course name you wish to use", saved_name)
    else:
        looked_up_name = course_names.cleaned(get_course_name_from_json(course_code) or "Course Website")
        course_name = prompt_with_default("Enter the course name you wish to use", looked_up_name)
    course_name = course_names.cleaned(course_name)
    # What the pages setup writes call the course.
    shown_course_name = course_names.name_shown(course_name, course_code)

    
    # ---------- NEW: Optional custom short label for clubs (no grade) -------
    # If the 4th character of the course code is not a digit, treat as no grade
    # The short label is cleaned by the course name's rule wherever it is
    # read (#822): the saved one and the answer. One left empty stays empty
    # (ruling 237.5): the prompt offers the code, which is what is shown
    # without a label, and taking it saves none.
    custom_short_name = course_names.cleaned(str(saved_config.get("custom_short_name", "")))
    grade_char_for_prompt = course_code[3] if len(course_code) >= 4 else ""
    if not grade_char_for_prompt.isdigit():
        print("\n🔤 Optional: Set a short label (≤12 chars) to appear beside the emoji (replaces course code).")
        shown_without_a_label = course_code[:12]
        user_input = prompt_with_default(
            "Short label (≤12 chars, or leave blank to keep course code)", custom_short_name or shown_without_a_label
        )
        if not custom_short_name and user_input == shown_without_a_label:
            user_input = ""
        user_input = course_names.cleaned(str(user_input or "")).strip()
        # Enforce 12 characters max
        while len(user_input) > 12:
            print("⚠️  Please keep this label to 12 characters or fewer.")
            user_input = course_names.cleaned(answer_to("Short label (≤12 chars, or Enter to skip): ")).strip()
        custom_short_name = user_input
    else:
        # Preserve previously saved value if present, cleaned
        custom_short_name = course_names.cleaned(str(saved_config.get("custom_short_name", "")))
# ---------- NEW: Prompt for Quartz locale (restricted list) --------------
    locale_code = prompt_quartz_locale(saved_config)

    # Count first (kept for compatibility / UX), then timetable section numbers
    num_sections = int(prompt_with_default("How many sections are you teaching of this course?", saved_config.get("num_sections", 2)))
    section_numbers = prompt_section_numbers(num_sections, saved_config)
    # Normalize num_sections to entered list length
    num_sections = len(section_numbers)

    # ---- Per-section colour scheme selection (interactive) ----
    schemes = load_colour_schemes()
    previous_map = saved_config.get("color_schemes", {})
    color_schemes_map = {}
    if schemes:
        print("\n🎨 Choose a colour scheme for each section.\n")
        for sec in section_numbers:
            section_key = f"section{sec}"
            default_scheme_id = previous_map.get(section_key)
            chosen_id = interactive_pick_scheme_for_section(
                schemes, section_number=sec, default_id=default_scheme_id
            )
            # If user cancels, keep previous; else pick current or fallback to first
            if not chosen_id:
                chosen_id = default_scheme_id or (schemes[0].get("id") if schemes else None)
            color_schemes_map[section_key] = chosen_id
        clear_screen()

    # ---- Typography selection (after colours) ----
    fonts_config = select_fonts_for_sections(section_numbers, saved_config)
    
    # ---- Per-section header emoji selection (stateful) ----
    emojis_config = select_header_emojis_for_sections(section_numbers, saved_config)

    # ---- NEW: Per-section section marker visibility (stateful) --------------
    section_marker_config = select_section_marker_visibility_for_sections(section_numbers, saved_config)

    # ---------- Example content for this course code ------------------------
    # When ready-made content exists for this exact course code, offer to
    # pour it in. The curriculum pages get their own question: some
    # teachers want the Ministry's expectations linkable from every lesson,
    # others do not want them on the site at all.
    # A course whose class pages carry ONE number ("Week 3" — a club, #267)
    # is offered neither a ready-made course nor a skeleton. Every page those
    # ship is named "Unit 1, Day 1", which under this course's own scheme is
    # not a class page at all: pouring them in would give a course in which
    # nothing counts as a class, and the build would not say so. The app
    # already writes both answers false for a club; this is the second net,
    # for a configuration that says otherwise.
    numbered_course = (
        class_pages.scheme_from_config(saved_config) == class_pages.NUMBERED_SCHEME
    )
    example_payload = None if numbered_course else find_example_content_dir(course_code)
    example_manifest = None
    prepopulate_example = bool(saved_config.get("prepopulate_example_content", False))
    include_curriculum = bool(saved_config.get("include_curriculum_pages", False))
    include_curriculum_coverage = bool(saved_config.get("include_curriculum_coverage", True))
    include_coverage_notes = bool(saved_config.get("include_coverage_notes", True))
    coverage_asked = False
    if example_payload:
        manifest = load_example_content_manifest(example_payload)
        print(f"\n📖 Ready-made example content is available for {course_code}.")
        print("It fills the course with working pages — lessons, tasks, and")
        print("reference pages — written for this course, that you can keep,")
        print("edit, or delete as you build your own site.")
        prepopulate_example = prompt_yes_no_default(
            "Pre-populate this course with example content?",
            bool(saved_config.get("prepopulate_example_content", True))
        )
        if prepopulate_example and manifest.get("curriculum_folder"):
            jurisdiction = jurisdiction_name(manifest)
            print(f"\n🏛️  The example content includes the official {jurisdiction} curriculum")
            print(f"for {course_code} — every expectation as its own page, so your")
            print("lessons and tasks can link to exactly the expectations they address.")
            include_curriculum = prompt_yes_no_default(
                f"Include the {jurisdiction} curriculum pages?",
                bool(saved_config.get("include_curriculum_pages", True))
            )
            include_curriculum_coverage = prompt_curriculum_coverage(
                include_curriculum, saved_config)
            include_coverage_notes = prompt_coverage_notes(
                include_curriculum_coverage, saved_config)
            coverage_asked = True
        elif not prepopulate_example:
            include_curriculum = False
        if prepopulate_example:
            example_manifest = manifest

    # ---------- A starting skeleton for a course taking no ready-made pages -
    # The SHAPE of a course, where the pages themselves are not being
    # taken: folders that suit the subject, a semester of class pages to
    # rename, a site tour, and placeholder pages that say what belongs in
    # them. Offered to every code that is not pouring in example content —
    # including one that HAS example content the teacher just declined,
    # which is what the apps got wrong and this has always got right.
    skeleton_payload = None
    skeleton_manifest = None
    use_skeleton = False
    if numbered_course:
        print("\n📘 This course numbers its pages one after another, so it starts "
              "with empty folders and its first page.")
    # A course made for reference exists to hold the ready-made pages, so a
    # run that is not going to install them stops here (plan review H3).
    if for_reference and not example_manifest:
        print(REFERENCE_PAGES_NOT_INSTALLED.format(code=course_code))
        sys.exit(1)
    if not example_manifest and not numbered_course:
        candidate = find_skeleton_dir(course_code)
        if candidate:
            skeleton_manifest = load_example_content_manifest(candidate)
            label = skeleton_manifest.get("label", "this subject")
            print(starting_point_intro(course_code, label, bool(example_payload)))
            use_skeleton = prompt_yes_no_default(
                "Start this course from that skeleton?",
                bool(saved_config.get("use_skeleton", True))
            )
            if use_skeleton:
                skeleton_payload = candidate
                if skeleton_manifest.get("curriculum_folder"):
                    # The expectations written for this code, which the
                    # teacher declined the PAGES of one question ago, can
                    # still come along — so the question says which
                    # curriculum it is offering (GitHub issue #251).
                    payload_curriculum_manifest = (
                        load_example_content_manifest(example_payload)
                        if example_payload else {}
                    )
                    payload_has_curriculum = bool(
                        payload_curriculum_manifest.get("curriculum_folder")
                    )
                    jurisdiction = jurisdiction_name(payload_curriculum_manifest)
                    print(starting_point_curriculum_intro(
                        course_code, jurisdiction, payload_has_curriculum
                    ))
                    include_curriculum = prompt_yes_no_default(
                        f"Include the {jurisdiction} curriculum pages?"
                        if payload_has_curriculum else "Include the Curriculum pages?",
                        bool(saved_config.get("include_curriculum_pages", True))
                    )
                    include_curriculum_coverage = prompt_curriculum_coverage(
                        include_curriculum, saved_config)
                    include_coverage_notes = prompt_coverage_notes(
                        include_curriculum_coverage, saved_config)
                    coverage_asked = True
            else:
                skeleton_manifest = None

    # ---------- What this course calls a unit -------------------------------
    # Asked of EVERY course, ready-made or not: the payload is poured in the
    # teacher's own word rather than renamed afterwards. Changing it on a
    # course already in use is the app's Course Settings → Rename…, which
    # renames the class pages and follows the links (since 2026-09-10).
    # Whether this course has been set up BEFORE — which is not the same as
    # whether its folder exists. `course_path.mkdir` runs a couple of hundred
    # lines above, so testing the folder made the answer always "yes" and a
    # teacher setting up from the command line could never choose the word at
    # all. Found by adversarial review, 2026-09-01, having been introduced as
    # the fix for the opposite problem. A saved CONFIGURATION is what "has been
    # set up before" means — and it is also what the macOS app leaves behind
    # before it runs this script, which is exactly right: the app has already
    # asked, so its answer is read rather than asked for a second time.
    chosen_unit_word = prompt_unit_word(saved_config, has_been_set_up_before=bool(saved_config))

    # ---------- Structure: from the example content, or from prompts --------
    if example_manifest:
        # The example content decides the structure WHOLE: which folders and
        # files exist, which stay hidden, which expand. No structure
        # questions are asked — pages were written for exactly this layout,
        # and empty leftover folders would only dilute it. (Everything
        # cosmetic — fonts, colours, emoji, footer — is still the
        # teacher's, above and below.)
        curriculum_folder = example_manifest.get("curriculum_folder")
        # The example content names its own files, so the terminology
        # switch has nothing to decide here; the choice is only carried.
        use_lcs_terminology = bool(saved_config.get("use_lcs_terminology", False))
        shared_folders = [x for x in example_manifest.get("shared_folders", []) if x != "Media"]
        shared_files = list(example_manifest.get("shared_files", []))
        per_section_folders = list(example_manifest.get("per_section_folders", []))
        per_section_files = list(example_manifest.get("per_section_files", []))
        hidden_items = list(example_manifest.get("hidden", []))
        expandable_items = list(example_manifest.get("expandable", []))
        if not include_curriculum and curriculum_folder:
            shared_folders = [x for x in shared_folders if x != curriculum_folder]
            hidden_items = [x for x in hidden_items if x != curriculum_folder]
            expandable_items = [x for x in expandable_items if x != curriculum_folder]
        print("\n🗂️  The example content chooses this course's folders and files:")
        print(f"   Shared folders: {', '.join(shared_folders)}")
        print(f"   Shared files: {', '.join(shared_files) or '—'}")
        print(f"   Per-section folders: {', '.join(per_section_folders) or '—'}")
        print(f"   Per-section files: {', '.join(per_section_files) or '—'}")
    else:
        # ---------- Terminology for the factory defaults ---------------------
        # The factory defaults are school-neutral; one question offers
        # Grove's names instead. Saved lists always win over either factory set —
        # the switch only decides what a fresh course is offered.
        use_lcs_terminology = prompt_yes_no_default(
            TERMINOLOGY_QUESTION,
            bool(saved_config.get("use_lcs_terminology", False))
        )
        factory_shared_folders = LCS_SHARED_FOLDERS if use_lcs_terminology else DEFAULT_SHARED_FOLDERS
        factory_shared_files = LCS_SHARED_FILES if use_lcs_terminology else DEFAULT_SHARED_FILES

        # A skeleton knows which folders its own pages were written for, so
        # it offers those instead of the school-neutral factory list. The
        # teacher still sees them and can add or drop any of them. Its
        # shared files come along too: the skeleton's pages transclude
        # Help Sessions, so dropping it would leave an empty transclusion.
        factory_per_section_folders = DEFAULT_PER_SECTION_FOLDERS
        factory_per_section_files = DEFAULT_PER_SECTION_FILES
        if skeleton_manifest:
            factory_shared_folders = list(skeleton_manifest.get("shared_folders", factory_shared_folders))
            skeleton_files = list(skeleton_manifest.get("shared_files", []))
            if use_lcs_terminology:
                for name in LCS_SHARED_FILES:
                    if name not in skeleton_files:
                        skeleton_files.append(name)
            factory_shared_files = skeleton_files
            factory_per_section_folders = list(skeleton_manifest.get("per_section_folders", factory_per_section_folders))
            factory_per_section_files = list(skeleton_manifest.get("per_section_files", factory_per_section_files))

        # ---------- Original prompts (unchanged except for Media handling) ----------
        # Remove 'Media' from defaults so it never appears in the selection prompt
        shared_default_candidates = saved_config.get("shared_folders", factory_shared_folders)
        shared_default_filtered = [x for x in (shared_default_candidates or []) if x != "Media"]

        shared_folders = prompt_type_list(
            "Enter folder names to be shared across all sections – defaults are:",
            shared_default_filtered,
            forbidden_names=["Media"]  # prevent user from adding 'Media'
        )
        shared_files = prompt_type_list(
            "Enter Markdown file names to be shared across all sections – defaults are:",
            saved_config.get("shared_files", factory_shared_files),
            add_md_extension=True
        )
        per_section_folders = prompt_type_list(
            "Enter folder names to be duplicated per section – defaults are:",
            saved_config.get("per_section_folders", factory_per_section_folders),
            forbidden_names=["Media"]  # prevent user from adding 'Media'
        )
        per_section_files = prompt_type_list(
            "Enter Markdown file names to be duplicated per section – defaults are:",
            saved_config.get("per_section_files", factory_per_section_files),
            add_md_extension=True
        )

        all_selected = shared_folders + shared_files + per_section_folders + per_section_files

        if use_lcs_terminology:
            factory_hidden = [
                "Media", "Ontario Curriculum", "College Board Curriculum",
                "SIC Drop-In Sessions.md", "Grove Time.md", "Learning Goals.md",
                "Private Notes.md", "Scratch Page.md", "Key Links.md"
            ]
        else:
            factory_hidden = [
                "Media", "Ontario Curriculum",
                "Extra Help.md", "Learning Goals.md",
                "Private Notes.md", "Scratch Page.md", "Key Links.md"
            ]
        if skeleton_manifest:
            factory_hidden = ["Media"] + list(skeleton_manifest.get("hidden", []))
        default_hidden = factory_hidden if not saved_config else saved_config.get("hidden", [])

        # IMPORTANT: 'Media' will NOT appear in this prompt because it's not in all_selected,
        # but we still want it hidden in config. We'll enforce that after the prompt.
        hidden_items = prompt_select_multiple("Select folders/files to HIDE from the sidebar:", all_selected, default_hidden)
        visible_items = [item for item in all_selected if item not in hidden_items]

        # Every visible shared folder gets a chevron, including one the
        # teacher added at the prompt above — the curriculum folder and the
        # per-section All Classes are the deliberate exceptions.
        factory_expandable = [
            name for name in shared_folders if name not in hidden_items
        ] if skeleton_manifest else [
            "Concepts", "Discussions", "Examples", "Exercises", "Portfolios",
            "Recaps", "Setup", "Style", "Tasks", "Tutorials"
        ]
        default_expandable = factory_expandable if not saved_config else saved_config.get("expandable", [])

        expandable_items = prompt_select_multiple("Select folders/files that should be EXPANDABLE:", visible_items, default_expandable)

    # ---------- Explorer expansion behaviour (stateful, applies to all sections) ----------
    expand_on_click = prompt_explorer_expansion_behavior(saved_config)

    # ---------- Stateful footer prompt ----------
    footer_html = prompt_footer_html_stateful(saved_config)

    # ---------- Show reading-time estimates (stateful) ----------
    show_reading_time_default = bool(saved_config.get("show_reading_time", False))
    show_reading_time = prompt_yes_no_default(
        "Show page read time estimates to students?",
        show_reading_time_default
    )

    # ---------- Curriculum coverage map -------------------------------------
    # Normally asked in the Starting Content section, beside the curriculum
    # question it depends on. This is the fallback for a course whose
    # Curriculum folder came from neither example content nor a skeleton —
    # a teacher who built the structure themselves.
    curriculum_folder_chosen = any("curriculum" in name.lower() for name in shared_folders)
    if not curriculum_folder_chosen:
        include_curriculum_coverage = False
    elif not coverage_asked:
        include_curriculum_coverage = prompt_curriculum_coverage(True, saved_config)
        include_coverage_notes = prompt_coverage_notes(
            include_curriculum_coverage, saved_config)
    if not include_curriculum_coverage:
        include_coverage_notes = False

    # Ensure 'Media' is always in hidden list even though it wasn't prompted
    if "Media" not in hidden_items:
        hidden_items.append("Media")

    # ---------- Save configuration (now includes section_numbers) ----------
    config = {
        "course_code": course_code,
        "course_name": course_name,
        "custom_short_name": custom_short_name,
        "locale": locale_code,  # NEW: Quartz locale saved for build_site.py
        "emojis": emojis_config,
        "num_sections": num_sections,
        "section_numbers": section_numbers,  # NEW: timetable-based identifiers
        "shared_folders": shared_folders,
        "shared_files": shared_files,
        "per_section_folders": per_section_folders,
        "per_section_files": per_section_files,
        "hidden": hidden_items,
        "expandable": expandable_items,
        # NEW: global Explorer expansion behaviour for this course
        "expandOnFolderClick": expand_on_click,
        "footer_html": footer_html,
        # New flag stored for build_site.py to consume
        "show_reading_time": show_reading_time,
        # New: fonts configuration to be applied by build_site.py per section
        "fonts": fonts_config,
        # NEW: per-section section-marker visibility for site title
        "show_section_marker": section_marker_config,
        # What this course calls a unit, so the build's idea of a class page
        # follows the teacher rather than the other way round. ABSENT means
        # "Unit", which is what every course made before this key existed
        # says — see contracts/file-formats.json.
        "unit_word": chosen_unit_word,
        # Which per-section folder holds class pages, RECORDED rather than left
        # to be guessed from the word "class". A teacher whose vocabulary is
        # "Thread 2, Day 3" would sensibly call it "All Days"; under the guess
        # alone that folder is not found and the curriculum map counts the
        # wrong pages without failing. Written from the same rule that used to
        # do the guessing, so a course made today records what it would have
        # been given anyway — with the answer the app already RECORDED passed
        # in, because the guess alone reads ["Resources", "All Meetings"] as
        # "Resources" (measured, #267) and this dict wins over the saved one.
        "class_folder": class_folder_to_record(per_section_folders, saved_config),
        # NEW: example-content choices, remembered for future re-runs
        "prepopulate_example_content": prepopulate_example,
        "use_skeleton": use_skeleton,
        "include_curriculum_coverage": include_curriculum_coverage,
        "include_coverage_notes": include_coverage_notes,
        "include_curriculum_pages": include_curriculum,
        # Whether the starting folder and file names were Grove's (#891)
        "use_lcs_terminology": use_lcs_terminology,
    }
    # The course's curriculum folders (#128), written as the LIST
    # `curriculum_folders` — see curriculum_folders_to_record.
    recorded_curriculum = curriculum_folders_to_record(
        saved_config,
        (example_manifest or {}).get("curriculum_folder")
        if prepopulate_example
        else (skeleton_manifest or {}).get("curriculum_folder"),
    )
    if recorded_curriculum is not None:
        config["curriculum_folders"] = recorded_curriculum
        # And the PRIMARY folder in the legacy key too (Russell's ruling on the
        # #128 review): an older Plantoir on a second Mac reads only
        # `curriculum_folder`, and without it would build no map at all for a
        # folder whose name does not say "curriculum". Harmless here: the
        # build unions the two, and the list comes first.
        primary = primary_curriculum_folder(recorded_curriculum)
        if primary is not None:
            config["curriculum_folder"] = primary

    previous_map = saved_config.get("color_schemes", {}) or {}
    if schemes:
        # Use the choices gathered earlier in this run
        config["color_schemes"] = color_schemes_map
    else:
        # No schemes available now; keep whatever was previously saved
        config["color_schemes"] = previous_map

    # Which folders hold work that counts for marks. Written explicitly for
    # a NEW course because there are no marks to lose; an EXISTING course
    # deliberately has no such key if never configured, which is what tells
    # the build to keep applying the historical rule.
    #
    # A SAVED pool is written back exactly as it was (#192). This run does not
    # ask the marks question and offers no way to remove a folder, so it does
    # not own the answer. It used to re-check the pool against the top-level
    # folder lists only, which emptied every pool naming a folder the Marks
    # checklist found INSIDE another one (Portfolios/Tasks, section1/Tasks) —
    # with every prompt accepted. A name taken off a list at a prompt is not a
    # removal either: the next build's preflight finds the folder on disk and
    # publishes it again. A saved null is written as [] (as before); a key
    # that was never there stays absent. Entries that name no folder at all —
    # null, an empty string, a non-string, an exact repeat — are still cleaned
    # out, as the old path did; every real name is kept exactly as written. See contracts/shared-rules.json ->
    # gradedFolders.rerunningSetup, and documentation/04-course-setup.md.
    if saved_config:
        if "graded_folders" in saved_config:
            saved_pool = saved_config["graded_folders"]
            if isinstance(saved_pool, list):
                config["graded_folders"] = saved_pool_without_malformed_entries(saved_pool)
            else:
                config["graded_folders"] = []
    else:
        config["graded_folders"] = graded_folders_for(
            example_manifest if prepopulate_example else (skeleton_manifest or {}),
            shared_folders, per_section_folders
        )

    # Keys this wizard does not own — the desktop apps' publishing choice
    # (deploy_target, deploy_folder_path), and anything a future version
    # adds — must survive a re-run rather than being silently dropped.
    if connections_form is not None:
        config[CONNECTIONS_KEY] = connections_form
    for saved_key, saved_value in saved_config.items():
        if saved_key not in config:
            config[saved_key] = saved_value

    # A NEW course deploys to Cloudflare Pages, made here or in either app's
    # new-course window (#668; Russell, 2026-11-01: "Cloudflare everywhere").
    # Only when there was no saved file at all: a course that already has
    # one and names no destination was made before the other destinations
    # existed, deploys to Netlify, and must keep doing so — reading its
    # silence as Cloudflare would move a working class site to a host the
    # teacher has no account with. contracts/app-rules.json ->
    # publishingDestinations (newCourseDefault, whyTheyDiffer).
    if not saved_config:
        config["deploy_target"] = NEW_COURSE_DEPLOY_TARGET
        # A new club's title starts with no grade, which would be guessed from
        # its code (ruling 238.6; contracts/shared-rules.json ->
        # wizard.clubToggle.gradeInTitle). One already made is as it was.
        if course_names.is_a_club(config, course_code):
            config["show_grade_in_title"] = {"sections": {f"section{sec}": False for sec in section_numbers}}
    else:
        # A section added to it starts as its others are (.addingASection).
        for sec in section_numbers:
            grade_switch = course_names.grade_switch_for_an_added_section(saved_config, sec)
            if grade_switch is not None:
                config["show_grade_in_title"]["sections"][f"section{sec}"] = grade_switch

    with open(config_path, "w", encoding="utf-8") as f:
        json.dump(config, f, indent=2, ensure_ascii=False)
        f.write("\n")  # nice-to-have: trailing newline

    # Get current timestamp in ISO8601 with milliseconds and timezone offset
    tz_offset_str = os.environ.get("HOST_TZ_OFFSET")
    if tz_offset_str and len(tz_offset_str) == 5 and tz_offset_str[1:].isdigit():
        sign = 1 if tz_offset_str[0] == '+' else -1
        hours = int(tz_offset_str[1:3])
        minutes = int(tz_offset_str[3:])
        tzinfo = timezone(sign * timedelta(hours=hours, minutes=minutes))
        now_dt = datetime.now(tzinfo)
    else:
        now_dt = datetime.now().astimezone()
    now_str = now_dt.strftime("%Y-%m-%dT%H:%M:%S.000%z")

    # Written into the configuration above; re-read from it so a value the
    # desktop apps put there wins over this script's own prompt, which they
    # never run.
    chosen_unit_word = class_pages.word_from_config(config)
    if numbered_course:
        print(f"\n📘 This course's pages will be named “{chosen_unit_word} 1”, "
              f"“{chosen_unit_word} 2” and so on.")
    elif chosen_unit_word != class_pages.DEFAULT_UNIT_WORD:
        print(f"\n📘 This course calls its units “{chosen_unit_word}”, so its class pages "
              f"will be named “{chosen_unit_word} 1, Day 1” and so on.")

    # Every page written from here on is noted as it was written, so an app
    # can tell later whether the teacher has changed it (#1194).
    record = pages_as_they_came.Record(course_path)

    # ---------- Install example content (before scaffolding) ----------------
    # The payload lands first so the scaffold below, which only writes files
    # that do not exist yet, fills in around it rather than over it.
    if example_manifest:
        try:
            files_written = install_example_content(
                course_path, example_payload, example_manifest,
                section_numbers, now_str, include_curriculum,
                shared_folders, shared_files,
                per_section_folders, per_section_files,
                reference=now_dt,
                course_code=course_code,
                course_name=shown_course_name,
                unit_word=chosen_unit_word,
                folds_connections=folds_connections,
                record=record
            )
            if files_written > 0:
                print(f"\n📖 Example content installed: {files_written} pages.")
            else:
                print("\n📖 Example content: nothing to add (every page already exists).")
        except Exception as e:
            print(f"⚠️ Could not install the example content: {e}")
            files_written = 0
        # An ordinary course carries on without them and the teacher can
        # repair it; a reference course is locked once made, so it stops
        # (plan review H3). A fresh staging folder has no pages yet, so
        # nothing written means nothing installed.
        if for_reference and files_written == 0:
            print(REFERENCE_PAGES_NOT_INSTALLED.format(code=course_code))
            sys.exit(1)

    # ---------- The declined payload's curriculum, into the skeleton --------
    # Before the skeleton, never after: the installer refuses a name that
    # already exists, so the real expectations have to land ahead of the
    # skeleton's placeholder ones (GitHub issue #251).
    curriculum_came_from_the_payload = False
    if (skeleton_payload and skeleton_manifest and include_curriculum
            and example_payload):
        try:
            payload_manifest = load_example_content_manifest(example_payload)
            skeleton_curriculum = skeleton_manifest.get("curriculum_folder")
            if skeleton_curriculum and skeleton_curriculum in shared_folders:
                files_written = install_curriculum_from_payload(
                    course_path, example_payload, payload_manifest,
                    section_numbers, now_str, skeleton_curriculum,
                    reference=now_dt,
                    course_code=course_code,
                    course_name=shown_course_name,
                    unit_word=chosen_unit_word,
                    folds_connections=folds_connections,
                    record=record
                )
                if files_written > 0:
                    curriculum_came_from_the_payload = True
                    print(f"\n🏛️  Curriculum pages for {course_code} added: {files_written}.")
        except Exception as e:
            print(f"⚠️ Could not add the curriculum pages: {e}")

    # ---------- Install the starting skeleton -------------------------------
    # Only the folders and files the teacher kept are poured in; the
    # curriculum folder comes only if they kept that too.
    if skeleton_payload and skeleton_manifest:
        try:
            skeleton_curriculum = skeleton_manifest.get("curriculum_folder")
            # With the real expectations already in place, the skeleton's
            # own Curriculum folder is skipped BY NAME — never by turning
            # its `include_curriculum` argument off, which also decides
            # whether every other skeleton page keeps its "Curriculum
            # connection" block. Skipping by name matters for MCMPR11 and
            # MTH1W, whose expectations do not include an A1.1: the
            # skeleton's placeholder A1.1 would survive, and the coverage
            # map would carry a cell for a standard that does not exist.
            folders_for_the_skeleton = list(shared_folders)
            expectation_renames = {}
            if curriculum_came_from_the_payload and skeleton_curriculum in folders_for_the_skeleton:
                folders_for_the_skeleton.remove(skeleton_curriculum)
                # …and the template pages' "Curriculum connection" embed is
                # pointed at an expectation that will actually be there.
                # For most codes the skeleton's A1.1 is the payload's A1.1
                # and nothing moves; for MCMPR11 and MTH1W, which have no
                # A1.1 of their own, this is what stops seven template
                # pages embedding a page that does not exist.
                expectation_renames = expectation_renames_for_skeleton(
                    skeleton_payload, skeleton_manifest,
                    example_payload, load_example_content_manifest(example_payload)
                )
            files_written = install_example_content(
                course_path, skeleton_payload, skeleton_manifest,
                section_numbers, now_str,
                bool(skeleton_curriculum and skeleton_curriculum in shared_folders),
                folders_for_the_skeleton, shared_files,
                per_section_folders, per_section_files,
                reference=now_dt,
                course_code=course_code,
                course_name=shown_course_name,
                unit_word=chosen_unit_word,
                expectation_renames=expectation_renames,
                folds_connections=folds_connections,
                record=record
            )
            if files_written > 0:
                print(f"\n🧱 Starting pages added: {files_written}.")
        except Exception as e:
            print(f"⚠️ Could not add the starting pages: {e}")

    # Kept now as well as at the end: a run stopped below would leave these
    # pages in the course, and the next run would pass them over unnoted.
    record.save()

    # ---------- Create shared structure (with createdSectionN + publishForSectionN) ----------
    for folder in shared_folders:
        folder_path = course_path / folder
        folder_path.mkdir(parents=True, exist_ok=True)
        index_md_path = folder_path / "index.md"
        if not index_md_path.exists():
            with open(index_md_path, "w", encoding="utf-8") as f:
                f.write("---\n")
                f.write(f"title: {frontmatter_title(folder)}\n")
                for sec in section_numbers:
                    f.write(f"createdSection{sec}: {now_str}\n")
                    f.write(f"publishForSection{sec}: true\n")
                f.write("---\n")
                f.write(f"This is the **{folder}** folder. Add Markdown files to this folder to build out your site. Optionally, you can remove this `index.md` file and Quartz will then show only a listing of files that exist in this folder instead.\n")
            record.wrote(index_md_path)
    
    for file in shared_files:
        file_path = course_path / file
        if not file_path.exists():
            with open(file_path, "w", encoding="utf-8") as f:
                f.write("---\n")
                f.write(f"title: {frontmatter_title(file.replace('.md', ''))}\n")
                for sec in section_numbers:
                    f.write(f"createdSection{sec}: {now_str}\n")
                    f.write(f"publishForSection{sec}: true\n")
                f.write("---\n")
                f.write(f"This is the shared file **{file}**.\n")
            record.wrote(file_path)
    
    # ---------- Create per-section structure (with created + publish) ----------
    # Determine grade level from 4th character of course code
    grade_map = {
        "1": "Grade 9",
        "2": "Grade 10",
        "3": "Grade 11",
        "4": "Grade 12"
    }
    grade_char = course_code[3] if len(course_code) >= 4 else ""
    # If the 4th character isn't numeric (e.g., club code like "CODING"),
    # omit the grade prefix entirely; otherwise fall back to existing mapping
    # (including "Grade ?" for unknown digits).
    if grade_char.isdigit():
        grade_label = grade_map.get(grade_char, "Grade ?")
    else:
        grade_label = ""

    # A numbered course (a club, #267) starts with its first page and a front
    # page that shows it. Nothing else was poured into it — see
    # `numbered_course` above — so without this a club would have no heading
    # for its front page and no embed for the assistant to move.
    club_start = ClubStart.from_config(config) if numbered_course else None

    for sec in section_numbers:
        section_name = f"section{sec}"
        section_path = course_path / section_name
        section_path.mkdir(exist_ok=True)

        # Before the front page, which is how it tells a section being made
        # from one set up before — see `ClubStart.write_first_page`.
        if club_start is not None:
            club_start.write_first_page(section_path, now_str, record=record)
    
        index_md_path = section_path / "index.md"
        if not index_md_path.exists():
            with open(index_md_path, "w", encoding="utf-8") as f:
                f.write("---\n")
                # The built site recomputes this title from the settings on
                # every build; this is only a starting value, and it follows
                # the same literal rule: the switch alone decides.
                raw_show_grade = config.get("show_grade_in_title", True)
                if isinstance(raw_show_grade, dict):
                    show_grade = bool((raw_show_grade.get("sections") or {}).get(f"section{sec}", True))
                else:
                    show_grade = bool(raw_show_grade)
                title_prefix = f"{grade_label} " if (grade_label and show_grade) else ""
                # Quoted by the folders' rule when written plain it would not
                # read back (#575): a course NAME holding ": " — 161 of the
                # catalogue's short names do — gave a front page the build
                # could not read, so the site was removed. A name that needs
                # no quoting writes the bytes it always did.
                front_page_title = f"{title_prefix}{shown_course_name}, Section {sec}"
                f.write(f"title: {frontmatter_title(front_page_title)}\n")
                f.write(f"created: {now_str}\n")
                f.write("publish: true\n")
                f.write("---\n")
                if club_start is not None:
                    f.write(club_start.front_page_body())
            record.wrote(index_md_path)

        for folder in DEFAULT_PER_SECTION_FOLDERS if not DEFAULT_PER_SECTION_FOLDERS else []:
            # (kept for compatibility; actual per_section_folders handled below)
            pass

        for folder in per_section_folders:
            folder_path = section_path / folder
            folder_path.mkdir(parents=True, exist_ok=True)
            index_md = folder_path / "index.md"
            if not index_md.exists():
                with open(index_md, "w", encoding="utf-8") as f:
                    f.write("---\n")
                    f.write(f"title: {frontmatter_title(folder)}\n")
                    f.write(f"created: {now_str}\n")
                    f.write("publish: true\n")
                    f.write("---\n")
                    f.write(f"This is the **{folder}** folder. Add Markdown files to this folder to build out your site.\n")
                record.wrote(index_md)

        for file in per_section_files:
            file_path = section_path / file
            if not file_path.exists():
                is_unpublished = file in UNPUBLISHED_PER_SECTION_FILES
                with open(file_path, "w", encoding="utf-8") as f:
                    f.write("---\n")
                    f.write(f"title: {frontmatter_title(file.replace('.md', ''))}\n")
                    f.write(f"created: {now_str}\n")
                    f.write(f"publish: {'false' if is_unpublished else 'true'}\n")
                    f.write("---\n")
                    if is_unpublished:
                        f.write(f"This is the per-section file **{file}**. It is marked `publish: false`, so it stays out of the built site — a private place for your own notes.\n")
                    else:
                        f.write(f"This is the per-section file **{file}**.\n")
                record.wrote(file_path)

    record.save()

    # ---------- Patch Quartz Explorer (idempotent) -----------------------------
    # This patches the working folder's own Quartz copy, never the course, so
    # it runs in staging too: outside courses/, idempotent, and part of no
    # Undo step (the working folder is never an op, #899).
    ensure_quartz_explorer_anchor()

    print(f"\n✅ Course '{course_code}' set up successfully at: {shown_course_path}")
    # The line above is the last courseCreation milestone the apps watch for,
    # so it is printed in both modes. The commands below would name a hidden
    # folder no launcher accepts, so a course made for reference skips them.
    if for_reference:
        return
    print("\n\nWebsite previews")
    print("----------------")
    for sec in section_numbers:
    	print(f"\n🔎 You can preview {course_code}, section {sec} by running this command:\n{_cmd_example('preview', course_code, sec, _HOST_OS)}\n")
    print("\nWebsite deploys")
    print("----------------")
    for sec in section_numbers:
    	print(f"\n🚀 You can deploy {course_code}, section {sec} by running this command:\n{_cmd_example('deploy', course_code, sec, _HOST_OS)}\n")

def parse_args():
    parser = argparse.ArgumentParser(description="Course setup with automatic backups")
    parser.add_argument("--no-backup", action="store_true", help="Skip creating a backup of the existing course folder.")
    parser.add_argument("--host-os", choices=["windows","mac","linux","unknown"], default="unknown", help="Host operating system (passed by setup.sh/setup.ps1).")
    parser.add_argument("--install-example", action="store_true", help="Install the example course without prompting, then exit.")
    parser.add_argument("--reference-staging-folder", default=None, metavar="NAME",
                        help="Used by the Plantoir apps: set up a course being made for reference inside their hidden staging folder NAME, which must already hold its settings.")
    parser.add_argument("--staging-folder", default=None, metavar="NAME",
                        help="Used by the Plantoir apps: set up a new course inside their hidden staging folder NAME, which must already hold its settings; with --install-example, copy the example course into NAME, which must be empty.")
    return parser.parse_args()

if __name__ == "__main__":
    args = parse_args()
    # Set module-level host OS for OS-aware examples
    _HOST_OS = getattr(args, "host_os", "unknown")
    if args.install_example:
        installed = install_example_course_noninteractive(toolchain_paths.COURSES_DIR,
                                                          staging_folder=args.staging_folder)
        sys.exit(0 if installed else 1)
    setup_course(no_backup=args.no_backup,
                 reference_staging_folder=args.reference_staging_folder,
                 staging_folder=args.staging_folder)
