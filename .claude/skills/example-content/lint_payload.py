"""Lint an example-content payload before shipping it.

Usage:  python3 .claude/skills/example-content/lint_payload.py ADA1O

Runs under Python 3.9 or later (macOS's own /usr/bin/python3 is 3.9), and is
run by hand - the example-content skill's Phase 7; no automated gate runs it.

Checks every rule the installer and the site build depend on. Exit code 0
means clean; 1 means problems were printed; 2 means the linter's own
self-check failed. The Example Course (`support/example_course/`, EXC2O) is
not a payload and has no manifest; `lint_skeletons.py`, run with no family
named, reads it for the heading-mark rule below.
"""

import json
import re
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]

# Where a page's code is: the toolchain's own definition (#313), so the linter
# reads links exactly as the build does. A link inside code is an example.
sys.path.insert(0, str(REPO_ROOT / "scripts"))
import markdown_code  # noqa: E402

# GeoGebra sketches (#578): the build's own fence reader and file lookup, so
# a payload's sketch is found exactly as a teacher's first preview finds it.
import os  # noqa: E402
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPO_ROOT / "contracts"))
import geogebra  # noqa: E402

# Runnable Python (#455, #561): the rules every page keeps, and the judgement
# table of a payload that has one. Its own file, so it can be run alone.
sys.path.insert(0, str(Path(__file__).resolve().parent))
import lint_runnable  # noqa: E402


def fence_lines_that_fall_out(text: str) -> list:
    """
    The line numbers (1-based) where a fence opened on an INDENTED line -
    inside a list item, say - has a non-blank line indented less than the
    opener before its closer.

    CommonMark cannot continue a fence lazily: that line ends the list item
    and the fence with it, so the fence's own closer then OPENS a new fence
    that runs to the end of the page, and the site shows everything after
    the program as code - links and the curriculum block included. The
    toolchain's code rule (readingALink.whatIsCodeLimits) cannot see this
    either, which is why it is refused here, at the source. Found on TEJ2O's
    "Control Something with Code" (#313).
    """
    fence = re.compile(r"^([ \t]*)(`{3,}|~{3,})(.*)$")
    fallen = []
    lines = text.split("\n")
    index = 0
    while index < len(lines):
        opener = fence.match(lines[index].rstrip("\r"))
        if not opener or (opener.group(2)[0] == "`" and "`" in opener.group(3)):
            index += 1
            continue
        indent = len(opener.group(1).expandtabs(4))
        run = opener.group(2)
        index += 1
        while index < len(lines):
            line = lines[index].rstrip("\r")
            closer = fence.match(line)
            if closer and closer.group(2)[0] == run[0] and len(closer.group(2)) >= len(run) \
                    and closer.group(3).strip() == "":
                if indent > 0 and len(closer.group(1).expandtabs(4)) < indent:
                    fallen.append(index + 1)
                index += 1
                break
            if indent > 0 and line.strip() != "":
                leading = len(line) - len(line.lstrip(" \t"))
                if len(line[:leading].expandtabs(4)) < indent:
                    fallen.append(index + 1)
            index += 1
    return fallen

# The template pages (`_DUPLICATE ME.md`) tell a teacher that "Every `##`
# (level 2) and `###` (level 3) heading" becomes an entry in the page's table
# of contents. In 307 files the marks themselves were missing — "Every  (level
# 2) and  (level 3) heading" — from the day the template was added
# (db7e693f1, 2026-08-17), and every payload copied from another inherited it
# (#444). A level named in brackets must follow the mark it names, in
# backticks; a space where the mark should be is the shape refused here.
# Read on the RAW page, not on prose with code removed: removing the
# backticked marks makes the correct sentence look exactly like the broken one.
HEADING_MARK_MISSING = re.compile(r"(?:Every|and)  \(level [1-6]\)")
HEADING_MARK_MUST_BE_ACCEPTED = [
    "> Every `##` (level 2) and `###` (level 3) heading you use on this page",
    "> Every heading you use on this page automatically becomes an entry",
    "a subheading (level 3) sits under its section",
    "> (level 3) heading you use on this page",
]
HEADING_MARK_MUST_BE_REFUSED = [
    "> Every  (level 2) and  (level 3) heading you use on this page",
    "> Every `##` (level 2) and  (level 3) heading you use on this page",
]


# Every text block on a course page wraps (#758, Russell 2026-11-10): a fence
# whose first word is `text` carries `wrap` as a later word, so a long line
# wraps instead of scrolling sideways (textFenceWrapping in
# contracts/shared-rules.json says how the site reads the words). A block
# whose meaning depends on characters lining up (a drawing made of
# characters, columns lined up with spaces, a traceback's ^^^ markers) is
# exempt and says so with `nowrap` (Russell, 2026-11-12), which builds
# exactly as a bare `text` fence does, so an unwrapped block is always
# deliberate. A bare `text`, both words, or `no wrap` (which the site reads
# as `wrap`) is refused. Code fences are left alone, because code is read by
# column. A fence inside a callout (`> ```text`) or a list item counts, since
# it is a text block on the page; a fence shown inside another fence (a
# ````markdown example) is not one.
FENCE_LINE = re.compile(r"^((?:[ \t]*>)*)[ \t]*(`{3,}|~{3,})(.*)$")
TEXT_FENCE_MUST_BE_ACCEPTED = [
    "```text wrap\nA long line.\n```\n",
    "> [!example]- Output\n> ```text wrap\n> A long line.\n> ```\n",
    "```python\nprint('text')\n```\n",
    "````markdown\n```text\nshown as an example, not a block on the page\n```\n````\n",
    "```text title wrap\nA long line.\n```\n",
    "```text nowrap\n+---+\n| 3 |\n+---+\n```\n",
    "> [!example]- Output\n> ```text nowrap\n> n    seconds\n> ```\n",
]
TEXT_FENCE_MUST_BE_REFUSED = [
    "```text\nA long line.\n```\n",
    "> [!example]- Output\n> ```text\n> A long line.\n> ```\n",
    "1. A step:\n\n   ```text\n   A long line.\n   ```\n",
    "```text wrapped\nA long line.\n```\n",
    "```text no wrap\n+---+\n```\n",
    "```text wrap nowrap\nA long line.\n```\n",
    "```text nowraps\nA long line.\n```\n",
]


def text_fences_that_do_not_wrap(text: str) -> list:
    """The 1-based line numbers of text fences that say neither `wrap` nor `nowrap`, both, or `no wrap`."""
    unwrapped = []
    open_run = None
    for number, line in enumerate(text.split("\n"), start=1):
        found = FENCE_LINE.match(line.rstrip("\r"))
        if not found:
            continue
        run = found.group(2)
        info = found.group(3)
        if open_run is None:
            if run[0] == "`" and "`" in info:
                continue
            words = info.split()
            if words and words[0] == "text":
                later = words[1:]
                says_wrap = "wrap" in later
                says_nowrap = "nowrap" in later
                said_no_wrap = False
                for index in range(len(later) - 1):
                    if later[index] == "no" and later[index + 1] == "wrap":
                        said_no_wrap = True
                if says_wrap == says_nowrap or said_no_wrap:
                    unwrapped.append(number)
            open_run = run
        elif run[0] == open_run[0] and len(run) >= len(open_run) and info.strip() == "":
            open_run = None
    return unwrapped


def text_fence_problems(rel: str, text: str) -> list:
    problems = []
    for number in text_fences_that_do_not_wrap(text):
        problems.append(f"{rel}:{number}: a text block that does not say whether it wraps - write ```text wrap, or ```text nowrap when its meaning depends on characters lining up (#758)")
    return problems


def heading_marks_missing(text: str) -> list:
    """The 1-based line numbers carrying the sentence's markless form ("Every  (level N)" / "and  (level N)")."""
    lines = []
    for number, line in enumerate(text.split("\n"), start=1):
        if HEADING_MARK_MISSING.search(line):
            lines.append(number)
    return lines


def check_the_checks() -> list:
    """The heading-mark rule against the shapes it must accept and refuse."""
    failures = []
    for sentence in HEADING_MARK_MUST_BE_ACCEPTED:
        if heading_marks_missing(sentence):
            failures.append(f"refused a sentence it must accept: {sentence!r}")
    for sentence in HEADING_MARK_MUST_BE_REFUSED:
        if not heading_marks_missing(sentence):
            failures.append(f"accepted a sentence it must refuse: {sentence!r}")
    for page in TEXT_FENCE_MUST_BE_ACCEPTED:
        if text_fences_that_do_not_wrap(page):
            failures.append(f"refused a text fence it must accept: {page!r}")
    for page in TEXT_FENCE_MUST_BE_REFUSED:
        if not text_fences_that_do_not_wrap(page):
            failures.append(f"accepted a text fence it must refuse: {page!r}")
    failures.extend(lint_runnable.check_the_checks())
    return failures


def heading_mark_problem(rel: str, text: str) -> list:
    problems = []
    for number in heading_marks_missing(text):
        problems.append(
            f"{rel}:{number}: the heading sentence names a level with no mark before it "
            f"(\"Every  (level 2)\") — write Every `##` (level 2) and `###` (level 3) (#444)"
        )
    return problems


# An Ontario credit is 110 hours of scheduled time. A semestered day school
# runs 75-minute periods, so a full credit is about 86 periods plus a
# three-hour final evaluation — the tolerance either side is one week of
# classes, because timetables really do differ.
#
# HALF CREDITS are real courses, not exceptions: Career Studies and Civics
# are 55 hours each and are commonly timetabled back to back in one
# semester. A payload declares what it is in its manifest rather than
# having the linter guess from the page count, so the arithmetic below
# scales instead of special-casing.
FULL_CREDIT_HOURS = 110
PERIOD_MINUTES = 75
DEFAULT_FINAL_EVALUATION_HOURS = 3
# One week of classes either side of the target, scaled to the credit.
HOURS_TOLERANCE = 6
MINIMUM_REVIEW_CLASSES = 3


CONNECTION_RULE = (
    "a Curriculum connection opens with the line `## Curriculum connection` "
    "straight after its start marker, or a new course cannot fold it into a box")
_CONNECTION_LINE = re.compile(r"^[ >]*(?:#{1,6}|\[![^\]]+\][+-]?) +curriculum[ -]connections?\b.*$",
                              re.IGNORECASE | re.MULTILINE)


def connection_the_install_cannot_fold(text: str) -> bool:
    """
    Whether a shipped page holds a Curriculum connection in any shape but the
    one the installer turns (#1070). Shipped pages are kept listed in full and
    setup_course.fold_curriculum_connections folds them for a new course, so
    another heading, words before it, or no markers would leave that page
    unlike the rest of the course; one already in a box would never be listed.
    """
    lines = text.split("\n")
    for match in _CONNECTION_LINE.finditer(text):
        index = text.count("\n", 0, match.start())
        if match.group(0) != "## Curriculum connection" or index == 0 \
                or lines[index - 1].strip() != "%%curriculum-start%%":
            return True
    return False


def curriculum_links_outside_folder(text, curriculum_root, curriculum_folder, link_pattern):
    """
    Every link or embed on a curriculum page whose target is not a page in
    the curriculum folder itself (#253). Code spans and fenced blocks are
    skipped: a link written as an example is not a link. A target is inside
    the folder when it names one of the folder's pages by its stem, or by a
    path that starts with the folder's own name.
    """
    stems = {"index"}
    for folder_page in curriculum_root.rglob("*.md"):
        stems.add(folder_page.stem)
    without_fences = re.sub(r"(`{3,})[\s\S]*?\1", "", text)
    without_code = re.sub(r"`[^`\n]*`", "", without_fences)
    outside = []
    for link in link_pattern.finditer(without_code):
        target = link.group(1).strip().rstrip("\\")
        if "/" in target:
            prefix, _, rest = target.partition("/")
            inside = prefix == curriculum_folder and rest.split("/")[-1] in stems
        else:
            inside = target in stems
        if not inside:
            outside.append(target)
    return outside


def lint(course_code: str) -> int:
    root = REPO_ROOT / "support" / "example_content" / course_code
    if not root.is_dir():
        print(f"no payload at {root}")
        return 1

    manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))
    # SOURCES.md beside the manifest is the record of where a course's
    # pictures and videos came from and under what licence (#878). It is not
    # under shared/ or per_section/, so the installer never copies it and it
    # is not a page: no rule below is about it.
    pages = sorted(page for page in root.rglob("*.md") if page != root / "SOURCES.md")
    page_names = {page.stem for page in pages} | {"index"}

    # Folder-qualified targets such as [[Curriculum/index]]. These need the
    # whole path checked: matching only the last segment lets a link to a
    # missing Curriculum/index pass because some other folder has an index.
    qualified_names = set()
    for page in pages:
        parts = page.relative_to(root).parts
        for depth in range(1, len(parts)):
            qualified_names.add("/".join(parts[depth - 1:])[:-len(".md")])
    curriculum_folder = manifest.get("curriculum_folder")

    problems = []

    # Which folders count for marks — the ring on a cell in the Curriculum
    # Coverage map. Declared rather than inferred at install time, because
    # inference is a substring ("task") while the build matches a pooled name
    # EXACTLY: a payload whose folder was "Thinking Tasks" would silently stop
    # counting under a pool of ["Tasks"].
    graded = manifest.get("graded_folders")
    if graded is None:
        problems.append(
            "manifest: no graded_folders. Say which folders hold work that "
            "counts for marks, even if the answer is []"
        )
    else:
        known = set(manifest.get("shared_folders", [])) \
            | set(manifest.get("per_section_folders", []))
        for name in graded:
            if name not in known:
                problems.append(
                    f"manifest: graded folder {name!r} is not one of this "
                    "course's folders, so nothing will ever count for marks in it"
                )
        if not graded:
            problems.append(
                "manifest: graded_folders is empty, so no expectation can ever "
                "be shown as evaluated — name the folder the assessed work lives in"
            )
    # Obsidian comments, paired exactly the way the vendored Quartz pairs
    # them (`commentRegex = /%%[\s\S]*?%%/g` in ofm.ts): non-greedy, so
    # `%%curriculum-start%%` consumes its own delimiters and the
    # transclusions between the markers are NOT inside a comment.
    comment_pattern = re.compile(r"%%(.*?)%%", re.S)
    missing_triangulation = []
    bulky_pies = []
    link_pattern = re.compile(r"!?\[\[([^\]|#]+?)(?:\\?\|[^\]]*)?(?:#[^\]|]*)?\]\]")
    class_sentinel = re.compile(r"created: __CREATED_CLASS_(\d+)__")

    class_ordinals = []
    linked_from_classes = set()
    page_links = {}
    class_pages = set()

    for page in pages:
        text = page.read_text(encoding="utf-8")
        rel = str(page.relative_to(root))
        is_curriculum = curriculum_folder and rel.startswith(f"shared/{curriculum_folder}/")

        problems.extend(heading_mark_problem(rel, text))
        problems.extend(text_fence_problems(rel, text))
        problems.extend(lint_runnable.page_problems(rel, text))

        # A filename Windows cannot create is a course Windows teachers
        # cannot have. Git for Windows refuses to check such a path out at
        # all, so the whole repository stops fast-forwarding there — which
        # is how 57 pages across 13 payloads went unnoticed for three days
        # while the Windows clone silently stayed on an August commit.
        # The question mark belongs in the page's TITLE, where students
        # read it, and in the link's display half: a discussion page is
        # named "Who Decides.md" with title "Who Decides?" and is linked
        # as [[Who Decides|Who Decides?]].
        for forbidden in '<>:"|?*':
            if forbidden in page.name:
                problems.append(
                    f"{rel}: filename contains {forbidden!r}, which Windows "
                    f"cannot create — put it in the title and alias the links")
                break

        # Sentinels: every created: line carries one (curriculum pages
        # normally have no created: at all).
        if "created:" in text and "created: __CREATED" not in text and not is_curriculum:
            problems.append(f"{rel}: created: without a sentinel")

        # A payload cannot know how many sections the teacher will choose,
        # so per-section keys are the INSTALLER's job — it splits a shared
        # page's created/publish into createdSectionN/publishForSectionN for each
        # section. Writing them here would fix the course at one section.
        head = text.split("\n---", 1)[0] if text.startswith("---\n") else ""
        if re.search(r"^(created|draft)Section\d+:|^publishForSection\d+:", head, re.M):
            problems.append(f"{rel}: per-section keys are written by the installer, not the payload")

        # Visibility is `publish:` — a teacher says a page is published or it
        # is not. `draft:` is the older spelling with the OPPOSITE polarity,
        # so a page that keeps it does not merely look inconsistent: anyone
        # copying that page as a model inverts the flag by accident.
        if re.search(r"^draft:", head, re.M):
            problems.append(
                f"{rel}: uses draft: — visibility is publish:, and the "
                f"polarity is inverted (draft: true is publish: false)"
            )

        # A checklist on the site CAN be ticked, since #519: each student's
        # ticks are kept in their own browser. A page that says the boxes
        # are read-only, do nothing or save nothing lies about the software
        # to the student reading it. (Until #519 this rule pointed the other
        # way and failed any page that said a box could be ticked.)
        # Lines joined first, so a phrase wrapped across two lines is found.
        lowered = re.sub(r"\s+", " ", text.lower())
        said_unticked = False
        for phrase in ("read-only — the boxes", "are read-only", "read-only box", "printed, not interactive", "not interactive", "printed, not stored", "printed only",
                       "printed, not clickable", "not clickable", "boxes do not tick", "do not tick on this site",
                       "checkboxes here do not save", "these do not save", "boxes save nothing",
                       "clicking one does nothing", "clicking does nothing", "clicking them does nothing"):
            at = lowered.find(phrase)
            while at >= 0 and not said_unticked:
                # The sentence around the phrase decides: only one about a
                # box or a checklist is wrong.
                sentence = lowered[max(0, at - 160):at + 160]
                if any(word in sentence for word in ("box", "checklist", "- [ ]", "tick")):
                    problems.append(f"{rel}: says a checklist cannot be ticked — on the site each student can tick it")
                    said_unticked = True
                at = lowered.find(phrase, at + 1)
        # And the paraphrases that say the same as a rule: a sentence about a
        # box, a checklist or ticking that says nothing is recorded, saved or
        # stored, or that the site records nothing, in the same sentence as a
        # box, a checklist, a tick or a click. (Not caught: a claim
        # worded without any of those words - "the boxes are only for show", or
        # "nothing carries over to your next visit".)
        if not said_unticked:
            for match in re.finditer(
                    r"[^.!?\n]*(?:records? nothing|nothing (?:on this site |here |you (?:tick|click|do)[^.!?]{0,30}?)?"
                    r"(?:is |gets )?(?:saved|recorded|stored|records)|(?:does not|doesn't|never) (?:save|record|store))[^.!?]*",
                    lowered):
                # The SENTENCE itself must be about the boxes: "feedback only,
                # nothing recorded" on a class page sits beside a checklist
                # and is about marks.
                sentence = match.group(0)
                if any(word in sentence for word in ("box", "checklist", "tick", "click")) \
                        and "browser keeps" not in sentence:
                    problems.append(f"{rel}: says a checklist cannot be ticked — on the site each student can tick it")
                    break

        # Mermaid prints each pie percentage at its slice's mid-angle with
        # no collision avoidance, and rounds to whole numbers.
        for block in re.findall(r"```mermaid\n(.*?)```", text, re.S):
            if not block.lstrip().startswith("pie"):
                continue
            values = [float(match.group(1)) for match
                      in re.finditer(r'^\s*"[^"]*"\s*:\s*([0-9.]+)\s*$', block, re.M)]
            total = sum(values)
            if total <= 0:
                continue
            shares = [value / total * 100 for value in values]
            vanishing = [share for share in shares if share < 0.5]
            crowded = [share for share in shares if share < 3]
            if vanishing:
                problems.append(f"{rel}: a pie slice rounds to 0% — combine it into a larger one")
            elif len(crowded) > 1:
                problems.append(f"{rel}: two pie slices under 3% will print their labels on top of each other")
            # A pie carries the SHAPE of an answer, never an inventory. The
            # mark page's pie is the seventy and the thirty and nothing
            # else: per-item weights are a professional judgement that
            # shifts with the class and the year, so printing them as
            # slices presents a judgement as arithmetic. Six payloads had
            # drifted to four- and five-slice weighting pies before this
            # check existed, because the rule lived only in prose.
            if page.stem == "How Marks Work" and len(values) != 2:
                problems.append(
                    f"{rel}: the mark page's pie has {len(values)} slices — it "
                    f"must be exactly two, the 70/30 split, with the tasks "
                    f"making up each part named in prose beneath it")
            elif len(values) > 4:
                bulky_pies.append((rel, len(values)))

        # The whole link graph, so reachability can be checked below.
        # Nothing inside code or a %% comment is a link (#313, #331): the
        # toolchain's own mask.
        code = markdown_code.not_a_link_ranges(text)
        page_links[page.stem] = {
            link.group(1).strip().rstrip("\\").split("/")[-1]
            for link in markdown_code.matches_outside_code(link_pattern, text, code)
        }

        # Diagrams and graphs (#485 E1): every figure carries the sentence a
        # screen reader reads, and a TikZ fence is a whole document - the
        # two things a figure needs that the site cannot supply.
        for block in markdown_code.fenced_blocks(text):
            body_lines = [line.strip() for line in block["body"].split("\n") if line.strip()]
            if block["lang"] == "tikz":
                if not body_lines or not re.match(r"^%\s*alt\s*:\s*\S", body_lines[0]):
                    problems.append(f"{rel}: the tikz fence at line {block['line']} does not open with a “% alt:” line")
                if "\\begin{document}" not in block["body"]:
                    problems.append(f"{rel}: the tikz fence at line {block['line']} has no \\begin{{document}}")
            elif block["lang"] == "functionplot":
                if not re.search(r"^\s*alt\s*:\s*\S", block["body"], re.M):
                    problems.append(f"{rel}: the functionplot fence at line {block['line']} has no alt: setting")

        # GeoGebra sketches (#578): a payload's sketch is a file shipped
        # beside its page (or in the payload's Media), never geogebra.org -
        # a teacher's first preview must not need it - and it has an alt:.
        # The file is looked up as the build looks it up, with the payload's
        # tree (shared/ or per_section/) standing for the course folder -
        # not the two merged as the installer merges them, a limit the
        # SKILL names (stage 6 review item 5).
        for sketch in geogebra.sketches_on_page(text):
            read = geogebra.read_fence(sketch["body"])
            settings = read["settings"]
            where = f"{rel}: the geogebra fence at line {sketch['line']}"
            for problem in read["problems"]:
                problems.append(f"{where}: {problem.get('reason', problem)}")
            if "material_id" in settings:
                problems.append(f"{where} names a geogebra.org sketch - ship the .ggb beside the page and use file:")
            if not settings.get("alt"):
                problems.append(f"{where} has no alt: setting")
            if settings.get("file"):
                tree = root / page.relative_to(root).parts[0]
                if geogebra.find_file(settings["file"], page.relative_to(tree).as_posix(), tree) is None:
                    problems.append(f"{where}: {settings['file']} is not beside the page or in the payload's Media")

        fallen = fence_lines_that_fall_out(text)
        if fallen:
            problems.append(
                f"{rel}: a fence opened inside a list has lines that fall back "
                f"out of it (line {', '.join(str(number) for number in fallen[:5])}) - "
                f"indent every line up to the closing fence as far as the "
                f"opening one, or the site shows the rest of the page as code")

        # A wikilink split by the 80-column wrap still parses, but the
        # target it builds contains a newline and so matches no page. The
        # prose reads correctly, which is exactly why this survives review;
        # the per-line scan below cannot see it at all.
        for match in markdown_code.matches_outside_code(
                re.compile(r"!?\[\[[^\[\]]*\n[^\[\]]*\]\]"), text, code):
            wrapped = " ".join(match.group(0).split())
            problems.append(f"{rel}: wikilink split across lines: {wrapped}")

        class_match = class_sentinel.search(text)
        if class_match:
            class_ordinals.append(int(class_match.group(1)))
            class_pages.add(page.stem)
            for link in markdown_code.matches_outside_code(link_pattern, text, code):
                linked_from_classes.add(link.group(1).strip().split("/")[-1])
            # A class page is a schedule, not a destination. Expectations
            # belong on the pages the agenda links to — the investigation,
            # the exercise set, the task — because those are what a
            # student is actually doing when the expectation is met.
            if "%%curriculum-start%%" in text:
                problems.append(
                    f"{rel}: class pages carry no curriculum connection — "
                    f"move those codes to the pages its agenda links to"
                )

        if connection_the_install_cannot_fold(text):
            problems.append(f"{rel}: {CONNECTION_RULE}")

        if text.count("%%curriculum-start%%") != text.count("%%curriculum-end%%"):
            problems.append(f"{rel}: unbalanced curriculum markers")

        # Comments pair left to right (Quartz's lazy `%%[\s\S]*?%%`), so an
        # odd number of `%%` means one has no partner: a `%%` written in the
        # prose of a note closes that note early, and the rest of the note is
        # on the site with a stray `%%` after it (#331: AVI1O's and TEJ4M's
        # task templates did exactly that).
        if text.count("%%") % 2 == 1:
            problems.append(
                f"{rel}: the last %% has no partner, so the site shows a "
                f"stray %% and the pairing of every comment before it may be "
                f"off — write \"double-percent\" in prose instead")

        # A link inside a `%%` comment is not a link anywhere (#331,
        # readingALink.whatIsAComment): Quartz strips it, and every reader
        # masks it. A payload still writes names in a comment as plain text,
        # so a teacher copying the note never expects it to work.
        # (Before #331 this guarded coverage and reachability, which read
        # comments as links; that reason is gone, the advice stays.)
        for comment in comment_pattern.finditer(text):
            body = comment.group(1)
            if body.strip().startswith("curriculum-"):
                continue
            for hidden in link_pattern.finditer(body):
                problems.append(
                    f"{rel}: link inside a %% comment: "
                    f"[[{hidden.group(1).strip()}]] — it is stripped before "
                    f"anyone can follow it and is not a link anywhere. "
                    f"Write the name as plain text"
                )

        # Observation and conversation are the two evidence sources a real
        # course loses first, so every task carries a hidden prompt saying
        # where in THAT task they are available. This is a note rather than
        # a failure: no payload written before the rule existed has one.
        rel_posix = rel.replace("\\", "/")
        if "/Tasks/" in rel_posix and page.stem not in ("index", "_DUPLICATE ME"):
            if not any("triangulation" in c.group(1).lower()
                       for c in comment_pattern.finditer(text)):
                missing_triangulation.append(rel)

        # Links inside code are examples (#313): the same mask as above,
        # applied line by line by offset.
        line_start = 0
        for line in text.split("\n"):
            offset = line_start
            line_start += len(line) + 1
            stripped = line.strip()
            for match in markdown_code.matches_outside_code(link_pattern, line, code, offset):
                target = match.group(1).strip().rstrip("\\")
                if "/" in target:
                    known = target in qualified_names
                else:
                    known = target in page_names
                if not known:
                    problems.append(f"{rel}: unknown link [[{target}]]")
            if stripped.startswith("|") and markdown_code.matches_outside_code(
                    re.compile(r"\[\[[^\]]*[^\\]\|[^\]]*\]\]"), line, code, offset):
                problems.append(f"{rel}: unescaped pipe in table: {stripped[:60]}")

    # Folder index pages must be titled after their folder — a literal
    # "title: index" shows "index" as the page name on the built site.
    for page in pages:
        if page.stem != "index" or page.parent == root:
            continue
        folder_name = page.parent.name
        if folder_name in ("shared", "per_section"):
            continue
        text = page.read_text(encoding="utf-8")
        title_match = re.search(r"^title: (.+)$", text, re.MULTILINE)
        if not title_match or title_match.group(1).strip() != folder_name:
            found = title_match.group(1).strip() if title_match else "(none)"
            problems.append(
                f"{page.relative_to(root)}: index title should be "
                f"'{folder_name}', found '{found}'"
            )

    # Expectation pages hold ONLY the verbatim expectation: frontmatter,
    # the ^text-anchored wording, nothing after — no callouts or notes.
    if curriculum_folder:
        for page in (root / "shared" / curriculum_folder).glob("*.md"):
            if page.stem in ("index", "About These Expectations", "Mathematical Process Expectations"):
                continue
            text = page.read_text(encoding="utf-8")
            if "^text" in text and text.split("^text", 1)[1].strip():
                problems.append(f"shared/{curriculum_folder}/{page.name}: content after the ^text anchor — expectation pages carry the verbatim wording only")

    # A curriculum page links only inside its own folder (#253). Since #251
    # this folder is installed into SKELETON courses too, when a teacher
    # declines the ready-made pages, so a link from it to a lesson, a task or
    # a project page points at a page that course does not have. Point at an
    # expectation page instead, or say it in plain words that are true
    # without the payload.
    if curriculum_folder:
        curriculum_root = root / "shared" / curriculum_folder
        for page in sorted(curriculum_root.rglob("*.md")):
            text = page.read_text(encoding="utf-8")
            for target in curriculum_links_outside_folder(text, curriculum_root, curriculum_folder, link_pattern):
                problems.append(
                    f"shared/{curriculum_folder}/{page.relative_to(curriculum_root)}: links to "
                    f"[[{target}]], outside the curriculum folder. Since #251 this folder "
                    f"is installed into skeleton courses too, where {target} does not exist (#253)"
                )

    # Exercises answer callouts carry no repeated "(click to expand)"
    # hint — the Exercises index opens with the how-to message instead.
    exercises_dir = root / "shared" / "Exercises"
    if exercises_dir.is_dir():
        for page in exercises_dir.glob("*.md"):
            if page.name != "index.md" and "click to expand" in page.read_text(encoding="utf-8"):
                problems.append(f"shared/Exercises/{page.name}: '(click to expand)' hint — the index teaches the pattern instead")
        index_text = (exercises_dir / "index.md").read_text(encoding="utf-8") if (exercises_dir / "index.md").exists() else ""
        if "How to use these pages" not in index_text:
            problems.append("shared/Exercises/index.md: missing the 'How to use these pages' opening message")

    # Key Links must offer the Curriculum Expectations link (inside
    # curriculum markers, so declining the curriculum removes it cleanly).
    key_links = root / "per_section" / "Key Links.md"
    if curriculum_folder and key_links.exists():
        key_links_text = key_links.read_text(encoding="utf-8")
        expected_link = f"[[{curriculum_folder}/index|Curriculum Expectations]]"
        if expected_link not in key_links_text:
            problems.append(f"per_section/Key Links.md: missing {expected_link}")
        elif "%%curriculum-start%%" not in key_links_text.split(expected_link)[0]:
            problems.append("per_section/Key Links.md: Curriculum Expectations link is not inside curriculum markers")

    # Key Links is the course's orientation panel, not an index of its
    # content. It holds the things that set the tone — how the class runs,
    # how marks work, where to get help, the learning goals, the site
    # tour, and the curriculum — and NOTHING a student reaches by
    # following the schedule. A task or a concept page listed here
    # competes with the class pages that are supposed to lead students to
    # it, and dates it the moment the unit ends.
    if key_links.exists():
        bullets = []
        for line in key_links.read_text(encoding="utf-8").splitlines():
            if line.startswith("- "):
                bullets.append(line.strip())

        # Which folder does each linked page live in?
        folder_of = {}
        for page in pages:
            relative = page.relative_to(root).as_posix()
            parts = relative.split("/")
            if len(parts) >= 3:                       # shared/<Folder>/<page>.md
                folder_of[page.stem] = parts[1]
        content_folders = {
            f for f in folder_of.values()
            if f not in {"Setup", "Style", "Tutorials", curriculum_folder}
        }
        for bullet in bullets:
            match = re.search(r"\[\[([^\]|#]+)", bullet)
            if not match:
                continue
            raw = match.group(1).strip()
            # A link written with a folder says which folder it means;
            # every folder has an index.md, so the stem alone cannot.
            if "/" in raw:
                folder = raw.split("/")[0]
                target = raw
            else:
                target = raw
                folder = folder_of.get(target)
            if folder in content_folders:
                problems.append(
                    f"per_section/Key Links.md: links to {target} in {folder}/ — "
                    f"Key Links is for course-level orientation only, never "
                    f"tasks, lessons, or content pages"
                )

        tour = "- [[What This Site Can Do]]"
        hunt = "- [[Scavenger Hunt]]"
        if tour not in bullets:
            problems.append(f"per_section/Key Links.md: missing {tour}")
        if hunt not in bullets:
            problems.append(f"per_section/Key Links.md: missing {hunt}")

        # The curriculum links close the list: the expectations, then the
        # coverage map that the build inserts directly beneath them, followed
        # by the Scavenger Hunt orientation link.
        if curriculum_folder:
            expected_link = f"- [[{curriculum_folder}/index|Curriculum Expectations]]"
            if expected_link in bullets:
                if bullets[-1] != hunt:
                    problems.append(
                        "per_section/Key Links.md: Scavenger Hunt must be the LAST entry"
                    )
                if len(bullets) >= 2 and bullets[-2] != expected_link:
                    problems.append(
                        "per_section/Key Links.md: Curriculum Expectations must come "
                        "immediately before Scavenger Hunt"
                    )
                if len(bullets) >= 3 and bullets[-3] != tour:
                    problems.append(
                        "per_section/Key Links.md: What This Site Can Do must come "
                        "immediately before the curriculum links"
                    )
        elif bullets:
            if bullets[-1] != hunt:
                problems.append(
                    "per_section/Key Links.md: Scavenger Hunt must be the LAST entry"
                )
            if len(bullets) >= 2 and bullets[-2] != tour:
                problems.append(
                    "per_section/Key Links.md: What This Site Can Do must come "
                    "immediately before Scavenger Hunt"
                )

    # The section landing page's "Most Recent Class" must transclude the
    # newest PUBLISHED class page — the point of that heading.
    landing = root / "per_section" / "index.md"
    if landing.exists() and class_ordinals:
        newest_published = None
        for page in (root / "per_section").rglob("*.md"):
            text = page.read_text(encoding="utf-8")
            match = class_sentinel.search(text)
            if match and "publish: false" not in text:
                ordinal = int(match.group(1))
                if newest_published is None or ordinal > newest_published[0]:
                    newest_published = (ordinal, page.stem)
        if newest_published and f"![[{newest_published[1]}]]" not in landing.read_text(encoding="utf-8"):
            problems.append(
                f"per_section/index.md: Most Recent Class should transclude "
                f"the newest published class, ![[{newest_published[1]}]]"
            )

    # Class ordinals: consecutive from 1, no gaps or repeats.
    class_ordinals.sort()
    if class_ordinals != list(range(1, len(class_ordinals) + 1)):
        problems.append(f"class ordinals are not 1..N without gaps: {class_ordinals}")

    # Manifest completeness: every named folder/file exists in the payload
    # and every payload folder is named — the manifest is the WHOLE
    # structure, so nothing may be missing and nothing may ship empty.
    for folder in manifest.get("shared_folders", []):
        folder_path = root / "shared" / folder
        if not folder_path.is_dir() or not list(folder_path.glob("*.md")):
            problems.append(f"manifest folder empty or missing: shared/{folder}")
    for name in manifest.get("shared_files", []):
        if not (root / "shared" / name).exists():
            problems.append(f"manifest shared file missing: {name}")
    for folder in manifest.get("per_section_folders", []):
        folder_path = root / "per_section" / folder
        if not folder_path.is_dir() or not list(folder_path.glob("*.md")):
            problems.append(f"manifest folder empty or missing: per_section/{folder}")

    # Teaching-order dates only work when content pages are linked from
    # class pages. Warn (not fail) for shared pages never linked by any
    # class — they will carry the Unit 1, Day 1 date.
    unlinked = []
    for page in pages:
        rel = str(page.relative_to(root))
        if not rel.startswith("shared/") or page.stem == "index":
            continue
        if page.stem == "_DUPLICATE ME":
            continue
        if curriculum_folder and rel.startswith(f"shared/{curriculum_folder}/"):
            continue
        if page.stem not in linked_from_classes:
            unlinked.append(rel)

    # Outside Key Links, no page stands on its own: every page must be
    # reachable from a class page directly, or through one page a class
    # page links to. Key Links is the sidebar's index of last resort, so
    # a page reachable only through it is still an orphan.
    first_hop = set()
    for stem in class_pages:
        first_hop |= page_links.get(stem, set())
    second_hop = set()
    for stem in first_hop:
        second_hop |= page_links.get(stem, set())
    reachable = class_pages | first_hop | second_hop
    exempt = {"index", "Key Links", "Private Notes", "Scratch Page", "_DUPLICATE ME", "Scavenger Hunt"}
    for page in pages:
        rel = str(page.relative_to(root))
        if page.stem in exempt or page.stem in reachable:
            continue
        if curriculum_folder and rel.startswith(f"shared/{curriculum_folder}/"):
            continue
        problems.append(
            f"{rel}: nothing reaches this page — link it from a class page, "
            f"or from a page a class page links to (Key Links does not count)"
        )

    # ---- Curriculum coverage, and the hours the arc actually accounts for.
    #
    # The built site draws a Curriculum Coverage heat map from exactly these
    # numbers, so a payload can be checked here without building anything.
    # A red cell on a shipped example course teaches the wrong lesson: it
    # says a course may leave an expectation untaught.
    if curriculum_folder:
        curriculum_dir = root / "shared" / curriculum_folder
        specific = set()
        overall = set()
        for page in curriculum_dir.glob("*.md"):
            if re.fullmatch(r"[A-Z]\d+\.\d+", page.stem):
                specific.add(page.stem)
            elif re.match(r"^[A-Z]\d+\.\s", page.stem):
                overall.add(page.stem.split(".")[0])

        addressed_by = {code: set() for code in specific}
        assessed_by = {code: set() for code in specific}
        for page in pages:
            rel = str(page.relative_to(root))
            if curriculum_folder and rel.startswith(f"shared/{curriculum_folder}/"):
                continue
            text = page.read_text(encoding="utf-8")
            if "publish: false" in text:
                continue          # not on the site, so it addresses nothing
            is_assessed = "/Tasks/" in rel.replace("\\", "/")
            # The same pattern build_site.py counts with, block anchor and
            # all: SNC1W transcludes as `![[A1.2#^text]]`, which the site
            # counts and an anchor-blind regex here would silently miss.
            for match in re.finditer(r"!\[\[([^\]|#]+?)(?:\\?\|[^\]]*)?(?:#[^\]|]*)?\]\]", text):
                code = match.group(1).strip().split("/")[-1]
                if code in addressed_by:
                    addressed_by[code].add(rel)
                    if is_assessed:
                        assessed_by[code].add(rel)

        uncovered = sorted(code for code in specific if not addressed_by[code])
        thin = sorted(code for code in specific if len(addressed_by[code]) == 1)
        if uncovered:
            problems.append(
                f"{len(uncovered)} expectation(s) addressed by NO published page — "
                f"every specific expectation must be transcluded at least once: "
                f"{' '.join(uncovered)}"
            )
        for overall_code in sorted(overall):
            related = [code for code in specific if code.startswith(overall_code + ".")]
            if related and not any(assessed_by[code] for code in related):
                problems.append(
                    f"overall expectation {overall_code} is never reached by assessed work — "
                    f"a page in Tasks must transclude one of its specific expectations"
                )

    # ---- Hours: an Ontario credit is 110 hours of scheduled time (half credit is 55).
    # In British Columbia, a standard senior secondary course is 4 credits (110–120 hours).
    #
    # One class page is one period. The final evaluation is not a class
    # page, so its hours are added separately; several review periods
    # belong inside the arc, before it. Both the credit value and the
    # length of the final evaluation are declared in the manifest, so a
    # half credit is a stated property of the payload rather than a
    # tolerance stretched until it fits.
    jurisdiction = manifest.get("jurisdiction", "ON").upper()
    credit_value = float(manifest.get("credit_value", 4.0 if jurisdiction == "BC" else 1.0))
    final_hours = float(manifest.get("final_evaluation_hours",
                                     DEFAULT_FINAL_EVALUATION_HOURS))
    credit_multiplier = (credit_value / 4.0) if jurisdiction == "BC" else credit_value
    credit_hours = FULL_CREDIT_HOURS * credit_multiplier
    tolerance = HOURS_TOLERANCE * credit_multiplier
    review_needed = max(2, round(MINIMUM_REVIEW_CLASSES * credit_multiplier))
    if class_ordinals:
        hours = len(class_ordinals) * PERIOD_MINUTES / 60 + final_hours
        if not credit_hours - tolerance <= hours <= credit_hours + tolerance:
            problems.append(
                f"the arc accounts for {hours:.1f} hours "
                f"({len(class_ordinals)} periods x {PERIOD_MINUTES} min + "
                f"{final_hours:g} h final evaluation) — this payload declares "
                f"{credit_value:g} credit, which is {credit_hours:g} hours, so the arc "
                f"needs about "
                f"{round((credit_hours - final_hours) * 60 / PERIOD_MINUTES)} class pages"
            )
        review = [page for page in pages if "\n  - review\n" in page.read_text(encoding="utf-8")]
        if len(review) < review_needed:
            problems.append(
                f"{len(review)} review class(es) — a course ends with at least "
                f"{review_needed}, tagged `review`, before the final evaluation"
            )
        final = [page for page in pages
                 if "\n  - final-evaluation\n" in page.read_text(encoding="utf-8")]
        if not final:
            problems.append(
                "no final evaluation — the last thing in the course is a page in Tasks "
                "tagged `final-evaluation`, carrying the exam or culminating task"
            )

    problems.extend(lint_runnable.table_problems(course_code, root))

    print(f"{len(pages)} pages checked; {len(class_ordinals)} class pages")
    if curriculum_folder and specific:
        covered = len(specific) - len(uncovered)
        print(f"coverage: {covered}/{len(specific)} expectations addressed; "
              f"{len(thin)} addressed exactly once")
        if thin:
            print(f"note     addressed only once (aim for two or more): {' '.join(thin)}")
    for problem in problems:
        print(f"PROBLEM  {problem}")
    for rel in unlinked:
        print(f"note     no class links {rel} (it will carry the Unit 1, Day 1 date)")
    for rel in missing_triangulation:
        print(f"note     no triangulation prompt {rel} (a hidden %% block "
              f"naming where to observe and what to ask)")
    for rel, count in bulky_pies:
        print(f"note     {rel} has a {count}-slice pie — past about four a pie "
              f"is an inventory rather than a shape; fine for a real "
              f"composition, wrong for a weighting")
    print("clean" if not problems else f"{len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    broken = check_the_checks()
    if broken:
        print("the linter's own rules misbehave (a broken LINTER, not a broken page):")
        for line in broken:
            print(f"   {line}")
        sys.exit(2)
    sys.exit(lint(sys.argv[1]))
