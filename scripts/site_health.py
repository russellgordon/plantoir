#!/usr/bin/env python3
"""
What is wrong with a course's folders, in words a teacher can act on.

Certain folder and file names carry behaviour — the curriculum folder, the
folder holding class pages, `Media`, a section's `index.md` — and nothing
stopped a teacher deleting or renaming one in Obsidian or the Finder. The
features then failed SILENTLY. The Curriculum Coverage map is the worst of
them: it still rendered, still looked healthy, and was wrong.

**Why this lives here and not in the apps.** Every check is defined over the
MERGED content tree, which does not exist until a build makes it — so there is
nothing for a check to look at before the run. And a check that only guarded
the GUI button would be bypassed by the assistant, by `Plantoir --mcp-stdio`,
by the launchers, and by the scheduled deploy, which runs from launchd or Task
Scheduler with the app CLOSED and is the case that matters most.

**Every check asks whether the FEATURE produced anything**, never whether a
folder exists. Recreating an empty `Ontario Curriculum` folder does not restore
a teacher's expectation pages — `_find_curriculum_folders` wants a page named
for an expectation code — so an existence check with a Fix button would have
silenced the warning AND left the map missing. A check that can be satisfied
without fixing the problem is worse than no check at all.

The words themselves are NOT written here. They come from
`contracts/shared-rules.json` -> `siteHealth.checks`, so the two apps and this
module cannot word the same problem differently, and so a sentence a teacher
reads has one home like every other sentence in this product.
"""

import json
import os
import re

import contracts
import machine_line

CONTRACT_FILE = "shared-rules"


class Finding:
    """One thing that is wrong, ready to be said out loud."""

    def __init__(self, name: str, sentence: str, detail: str, fixable: bool,
                 course: str, section):
        # How to build this finding again naming at most N blocks or pages
        # (#666), for a finding that names a list; None for one that does not.
        self.rebuild = None
        self.name = name
        self.sentence = sentence
        self.detail = detail
        self.fixable = fixable
        self.course = course
        self.section = section

    def as_dict(self) -> dict:
        return {
            "name": self.name,
            "sentence": self.sentence,
            "detail": self.detail,
            "fixable": self.fixable,
            "course": self.course,
            "section": self.section,
        }


def _checks_by_name() -> dict:
    table = {}
    for entry in contracts.section(CONTRACT_FILE, "siteHealth", "checks"):
        table[entry["name"]] = entry
    return table


def marker_prefix() -> str:
    return contracts.section(CONTRACT_FILE, "siteHealth", "marker", "prefix")


_PLACEHOLDER = re.compile(r"\{([A-Za-z]+)\}")


def filled(text: str, fill: dict) -> str:
    """
    `text` with each `{name}` in `fill` replaced, in ONE pass.

    Not `str.format`, so a sentence containing ordinary braces cannot become a
    format string by accident. And not one `replace` after another, because
    since #246 a value can be a PAGE NAME a teacher typed: a page called
    "{course} notes" must be named as it is, not expanded into the course
    code. A single pass never re-reads what it has just put in. A placeholder
    `fill` does not name is left exactly as written.
    """
    def one(match: re.Match) -> str:
        key = match.group(1)
        if key in fill:
            return str(fill[key])
        return match.group(0)

    return _PLACEHOLDER.sub(one, text)


# The noun a club records (file-formats.json -> class_noun, #267).
CLUB_NOUN = "meeting"


def is_a_club(class_noun) -> bool:
    """Whether a course's recorded `class_noun` is the club's word."""
    return str(class_noun or "").strip().lower() == CLUB_NOUN


def finding(name: str, course: str, section, checks: dict = None,
            extra_fill: dict = None, sentence_key: str = "sentence",
            detail_suffix: str = "", detail_key: str = "detail") -> Finding:
    """
    One finding, worded from the contract.

    `{course}` and `{section}` always; `extra_fill` for the placeholders one
    check has of its own (`pageSettingsUnreadable`'s page, count and list).
    `sentence_key` picks which of the entry's sentences heads the finding, and
    `detail_suffix` is appended to the detail after it is filled, so nothing in
    it is expanded.
    """
    table = checks if checks is not None else _checks_by_name()
    entry = table[name]
    fill = {"course": str(course), "section": str(section)}
    if extra_fill:
        for key, value in extra_fill.items():
            fill[key] = str(value)

    return Finding(
        name=name,
        sentence=filled(entry[sentence_key], fill),
        detail=filled(entry[detail_key], fill) + detail_suffix,
        fixable=bool(entry["fixable"]),
        course=course,
        section=section,
    )


# How many pages a `pageSettingsUnreadable` finding names before it says "and
# N more": the list is ONE line of the console and of the dialog. Every
# finding that names a list takes `most` (#666): `announce` names fewer when
# ten would make the machine line longer than machineLineLength allows.
MOST_PAGES_NAMED = 10


def shortenable(make, facts: dict, course: str, section, table: dict) -> Finding:
    """
    `make(facts, course, section, table)`, remembering how to make it again
    naming fewer (#666): `announce` calls `rebuild(most)` when the finding's
    machine line would be too long. The sentence keeps the true count; only
    the detail names fewer, with `andMore` saying how many it left out.
    """
    item = make(facts, course, section, table)
    item.rebuild = lambda most: make(facts, course, section, table, most=most)
    return item


def is_the_front_page(place: str, section) -> bool:
    """Whether a page's place in the course folder, without .md, is the
    section's own front page. An index inside another folder is not. It is
    `index` alone when it was read from the build's copy with nothing to say
    where that came from."""
    return place in ("index", f"section{section}/index")


def front_page_name() -> str:
    """What every message calls a section's front page (ruling 221.6)."""
    return contracts.section("shared-rules", "undo", "savesOfSeveralPages", "wording", "frontPage")


def page_as_the_teacher_knows_it(place: str, section) -> str:
    """A page's place, but the section's own front page by its name (#1213)."""
    return front_page_name() if is_the_front_page(place, section) else place


def unreadable_settings_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every page of this build whose settings could not be read
    (#246), never one per page. Both apps key a finding's identity on its name,
    course and section (the mac's `SiteHealthFinding.id`, Windows'
    `SiteHealthFinding.Identity`), so two per-page findings would collide.

    Each page's name is filled into `pageWithLine` or `pageWithoutLine` on its
    own, and the list is then put into `{pages}` in a single pass, so a page
    named with braces is named as it is.

    The section's front page on its own has three short paragraphs of its own
    (ruling 274.5): what happened, what it costs, and how to put it right.
    """
    entry = table["pageSettingsUnreadable"]
    pages = facts.get("unreadable_pages") or []
    named = []
    for page in pages[:most]:
        line = page.get("line")
        if line is None:
            named.append(filled(entry["pageWithoutLine"], {"page": page.get("page", "")}))
        else:
            named.append(filled(entry["pageWithLine"], {"page": page.get("page", ""), "line": line}))
    if len(pages) > most:
        named.append(filled(entry["andMore"], {"count": len(pages) - most}))
    extra = {
        "page": pages[0].get("page", "") if pages else "",
        "count": len(pages),
        "pages": ", ".join(named),
    }
    if len(pages) == 1 and is_the_front_page(extra["page"], section):
        extra["line"] = pages[0].get("line")
        return finding(
            "pageSettingsUnreadable", course, section, table,
            extra_fill=extra,
            sentence_key="sentenceForTheFrontPage",
            detail_key="detailForTheFrontPageWithoutLine" if extra["line"] is None else "detailForTheFrontPage",
        )
    suffix = ""
    if facts.get("front_page_unreadable"):
        suffix = " " + filled(entry["frontPage"], {"course": str(course), "section": str(section)})
    return finding(
        "pageSettingsUnreadable", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(pages) == 1 else "sentenceForSeveral",
        detail_suffix=suffix,
    )


def links_into_hidden_pages_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every link on a page students can see that leads to a
    page they cannot (#333), never one per link - both apps key a finding on
    name, course and section (#246's lesson). At most ten pairs are named,
    each through `linkLine`, then `andMore`; every value is filled in one pass,
    so a page named "{course} notes" is named as it is.
    """
    entry = table["linksIntoHiddenPages"]
    pairs = facts.get("links_into_hidden_pages") or []
    named = []
    for pair in pairs[:most]:
        named.append(filled(entry["linkLine"], {"from": pair.get("from", ""), "to": pair.get("to", "")}))
    if len(pairs) > most:
        named.append(filled(entry["andMore"], {"count": len(pairs) - most}))
    extra = {
        "page": pairs[0].get("to", "") if pairs else "",
        "count": len(pairs),
        "links": ", ".join(named),
    }
    return finding(
        "linksIntoHiddenPages", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(pairs) == 1 else "sentenceForSeveral",
    )


def print_pdf_problems_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every page whose `printPdf:` could not be used (#454,
    review S3), never one per page. Each page is named through the sentence
    for its own problem; every value is filled in one pass.
    """
    entry = table["printPdfNotFound"]
    problems = facts.get("print_pdf_problems") or []
    piece_for = {"missing": "pageMissing", "notAPdf": "pageNotAPdf", "hasAPath": "pageHasAPath"}
    named = []
    for problem in problems[:most]:
        piece = entry[piece_for.get(problem.get("problem"), "pageMissing")]
        named.append(filled(piece, {"page": problem.get("page", ""), "file": problem.get("file", "")}))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        "pages": ", ".join(named),
    }
    return finding(
        "printPdfNotFound", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def figure_reason_words(problem: dict, reasons: dict, without_detail: dict, seconds) -> str:
    """
    Why one diagram or graph was not drawn, in figureFences.words.reasons -
    or, when that sentence carries {said} and nothing was said, in
    words.reasonsWithoutDetail (#718 review M1: an engine ended by a signal
    says nothing, and the teacher read "drawing it stopped part-way ()").
    The one place both the build's own line (figures.reason_sentence) and
    this folder problem word a reason.
    """
    reason = problem.get("reason") or "texSaid"
    text = reasons.get(reason) or reasons["texSaid"]
    said = str(problem.get("said") or "").strip()
    if not said and "{said}" in text:
        bare = (without_detail or {}).get(reason if reason in reasons else "texSaid")
        if bare:
            text = bare
    return filled(text, {"name": problem.get("name") or "", "said": said, "seconds": seconds})


def figures_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every diagram or graph this build could not draw (#485
    E1), never one per figure. Each is named through figureLine (its line in
    the teacher's file), figureLineInBlock (only its line within the fence)
    or figureLineNoLine, and the reason through figureFences.words.reasons (a
    plot's comes finished, #1093);
    every value is filled in one pass.
    """
    entry = table["figuresCouldNotBeDrawn"]
    problems = facts.get("figure_problems") or []
    reasons = contracts.section(CONTRACT_FILE, "figureFences", "words", "reasons")
    without_detail = contracts.section(CONTRACT_FILE, "figureFences", "words", "reasonsWithoutDetail")
    seconds = contracts.section(CONTRACT_FILE, "figureFences", "timing", "perDiagramSeconds")
    named = []
    for problem in problems[:most]:
        if problem.get("engine") == "statplot":
            # Finished where the plot was read (plot_words.py).
            reason = problem["sentence"]
        else:
            reason = figure_reason_words(problem, reasons, without_detail, seconds)
        fill = {
            "page": problem.get("page", ""),
            "kind": entry["kinds"].get(problem.get("engine"), problem.get("engine") or ""),
            "block": problem.get("block", 1),
            "reason": reason,
        }
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            piece = entry["figureLine"]
        elif problem.get("blockLine") is not None:
            fill["blockLine"] = problem["blockLine"]
            piece = entry["figureLineInBlock"]
        else:
            piece = entry["figureLineNoLine"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        # "; " rather than ", ": a reason can hold a comma.
        "figures": "; ".join(named),
    }
    return finding(
        "figuresCouldNotBeDrawn", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def geogebra_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every GeoGebra sketch this build cannot show (#578),
    never one per sketch. Each is named through sketchLine (its line in the
    teacher's file) or sketchLineNoLine, and the reason through
    geogebraFences.words.reasons; every value is filled in one pass.
    """
    entry = table["geogebraSketchesNotReady"]
    problems = facts.get("geogebra_problems") or []
    reasons = contracts.section(CONTRACT_FILE, "geogebraFences", "words", "reasons")
    limit = contracts.section(CONTRACT_FILE, "geogebraFences", "files", "largestFileMegabytes")
    named = []
    for problem in problems[:most]:
        reason_text = reasons.get(problem.get("reason") or "", reasons["nothingToShow"])
        reason = filled(reason_text, {"file": problem.get("file") or "",
                                      "name": problem.get("name") or "",
                                      "value": problem.get("value") or "",
                                      "id": problem.get("id") or "",
                                      "megabytes": problem.get("megabytes") or "",
                                      "limit": limit})
        fill = {"page": problem.get("page", ""), "block": problem.get("block", 1), "reason": reason}
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            piece = entry["sketchLine"]
        else:
            piece = entry["sketchLineNoLine"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        # "; " rather than ", ": a reason can hold a comma.
        "sketches": "; ".join(named),
    }
    return finding(
        "geogebraSketchesNotReady", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def phet_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every PhET simulation this build cannot show (#674),
    never one per simulation: geogebra_finding's shape, the reason through
    phetFences.words.reasons (scripts/phet.py reason_sentence). A simulation
    that could not be DOWNLOADED is not here: the build stopped instead
    (keptDownloads.stop).
    """
    import phet  # here, not at the top: phet imports this module
    entry = table["phetSimulationsNotReady"]
    problems = facts.get("phet_problems") or []
    said = contracts.section(CONTRACT_FILE, "phetFences", "words")
    named = []
    for problem in problems[:most]:
        fill = {"page": problem.get("page", ""), "block": problem.get("block", 1),
                "reason": phet.reason_sentence(problem, said)}
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            piece = entry["simulationLine"]
        else:
            piece = entry["simulationLineNoLine"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        "simulations": "; ".join(named),
    }
    return finding(
        "phetSimulationsNotReady", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def music_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every problem with a tune this build found (#679), never
    one per tune: phet_finding's shape, the reason through
    musicFences.words.reasons (scripts/music.py reason_sentence). A sound
    that could not be DOWNLOADED is not here: the build stopped instead
    (keptDownloads.stop).
    """
    import music  # here, not at the top: music imports this module
    entry = table["musicTunesNotRight"]
    problems = facts.get("music_problems") or []
    said = contracts.section(CONTRACT_FILE, "musicFences", "words")
    named = []
    for problem in problems[:most]:
        fill = {"page": problem.get("page", ""), "block": problem.get("block", 1),
                "reason": music.reason_sentence(problem, said)}
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            piece = entry["tuneLine"]
        else:
            piece = entry["tuneLineNoLine"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        "tunes": "; ".join(named),
    }
    return finding(
        "musicTunesNotRight", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def models_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every problem with a 3D model this build found (#691),
    never one per model: phet_finding's shape, the reason through
    modelFences.words.reasons (scripts/models.py reason_sentence). Each reason
    is whole sentences, so they are joined with a space.
    """
    import models  # here, not at the top: models imports this module
    entry = table["modelsNotReady"]
    problems = facts.get("model_problems") or []
    said = contracts.section(CONTRACT_FILE, "modelFences", "words")
    named = []
    for problem in problems[:most]:
        fill = {"page": problem.get("page", ""), "block": problem.get("block", 1),
                "reason": models.reason_sentence(problem, said)}
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            piece = entry["modelLine"]
        else:
            piece = entry["modelLineNoLine"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        "models": " ".join(named),
    }
    return finding(
        "modelsNotReady", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def circuit_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every circuit this build cannot show (#487), never one
    per circuit: phet_finding's shape. Each problem has ruling 306's parts
    (circuits.problem_parts), joined here; each problem is a paragraph of its
    own (ruling 340, page forty-seven, 4a). When every circuit still shows,
    because every fault is about its picture, nothing is said of a block's
    lines (ruling 349.4): every problem is asked, not only those named.
    """
    import circuits  # here, not at the top: circuits imports this module
    entry = table["circuitsNotReady"]
    problems = facts.get("circuit_problems") or []
    said = contracts.section(CONTRACT_FILE, "circuitFences", "words")
    named = []
    for problem in problems[:most]:
        fill = {"page": problem.get("page", ""), "block": problem.get("block", 1),
                "reason": circuits.reason_sentence(problem, said)}
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            piece = entry["circuitLine"]
        else:
            piece = entry["circuitLineNoLine"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        "circuits": "\n\n".join(named),
    }
    every_circuit_shows = all(problem.get("reason") in entry["circuitStillShows"] for problem in problems)
    return finding(
        "circuitsNotReady", course, section, table,
        extra_fill=extra,
        detail_key="detailWhenEveryCircuitShows" if every_circuit_shows else "detail",
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def swift_finding(facts: dict, course: str, section, table: dict, windows=None, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every runnable Swift block this build has no program
    for (#493: codeRunnerBlocks.swift), never one per block. A compile error
    is named block by block (blockLine or blockLineNoLine: each has its own
    message); every OTHER reason is said ONCE, with how many blocks on how
    many pages (oneReasonForSeveral; implementation review S4). Every value
    is filled in one pass.
    """
    entry = table["swiftCouldNotBePrepared"]
    problems = facts.get("swift_problems") or []
    swift = contracts.section(CONTRACT_FILE, "codeRunnerBlocks", "swift")
    reasons = swift["reasons"]
    gigabytes = swift["room"]["needGigabytes"]
    # What the first download is, on the platform the build runs on (#570).
    windows = (os.name == "nt") if windows is None else windows
    download = swift.get("downloadGigabytes", {}).get("windows" if windows else "mac", "")

    def reason_text(problem):
        return filled(reasons.get(problem.get("reason") or "", reasons["notCompiled"]),
                      {"said": problem.get("said") or "", "gigabytes": gigabytes,
                       "downloadGigabytes": download})

    def counted(nouns, count):
        return filled(nouns["one"] if count == 1 else nouns["several"], {"count": count})

    pieces = []
    for problem in problems:
        if problem.get("reason") != "compileError":
            continue
        fill = {"page": problem.get("page", ""), "block": problem.get("block", 1), "reason": reason_text(problem)}
        if problem.get("line") is not None:
            fill["line"] = problem["line"]
            pieces.append(filled(entry["blockLine"], fill))
        else:
            pieces.append(filled(entry["blockLineNoLine"], fill))
    shared_order = []
    for case in swift.get("reasonCases", []):
        if case["reason"] not in shared_order:
            shared_order.append(case["reason"])
    for problem in problems:
        if problem.get("reason") not in shared_order and problem.get("reason") != "compileError":
            shared_order.append(problem.get("reason"))
    for reason in shared_order:
        sharing = [problem for problem in problems if problem.get("reason") == reason]
        if not sharing:
            continue
        pages = []
        for problem in sharing:
            if problem.get("page") not in pages:
                pages.append(problem.get("page"))
        several = entry["reasonsForSeveral"].get(reason)
        pieces.append(filled(entry["oneReasonForSeveral"], {
            "reason": filled(several, {"gigabytes": gigabytes, "downloadGigabytes": download})
            if several else reason_text(sharing[0]),
            "blocks": counted(entry["blockCount"], len(sharing)),
            "pages": counted(entry["pageCount"], len(pages)),
        }))
    named = pieces[:most]
    if len(pieces) > most:
        named.append(filled(entry["andMore"], {"count": len(pieces) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        # "; " rather than ", ": a compiler's message can hold a comma.
        "blocks": "; ".join(named),
    }
    return finding(
        "swiftCouldNotBePrepared", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def quizzes_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every self-check question this build found it cannot
    check (#563), never one per question. Each is named through quizLine
    (its place and its line in the teacher's file), quizLineNoLine (the line
    could not be found), quizLineNotNumbered (a quiz inside a list or another
    callout, which has no place among the page's quizzes) or quizPageOnly,
    and the reason through quizCallouts.words.problems; every value is filled
    in one pass.
    """
    entry = table["quizzesNotReady"]
    problems = facts.get("quiz_problems") or []
    reasons = contracts.section(CONTRACT_FILE, "quizCallouts", "words", "problems")
    named = []
    for problem in problems[:most]:
        reason_text = reasons.get(problem.get("reason") or "", reasons["nothingToCheck"])
        reason = filled(reason_text, {key: value for key, value in (problem.get("fill") or {}).items()})
        fill = {"page": problem.get("page", ""), "reason": reason}
        numbered = problem.get("n") is not None
        has_line = problem.get("line") is not None
        if numbered:
            fill["n"] = problem["n"]
        if has_line:
            fill["line"] = problem["line"]
        if numbered and has_line:
            piece = entry["quizLine"]
        elif numbered:
            piece = entry["quizLineNoLine"]
        elif has_line:
            piece = entry["quizLineNotNumbered"]
        else:
            piece = entry["quizPageOnly"]
        named.append(filled(piece, fill))
    if len(problems) > most:
        named.append(filled(entry["andMore"], {"count": len(problems) - most}))
    extra = {
        "page": problems[0].get("page", "") if problems else "",
        "count": len(problems),
        # "; " rather than ", ": a reason can hold a comma.
        "quizzes": "; ".join(named),
    }
    return finding(
        "quizzesNotReady", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(problems) == 1 else "sentenceForSeveral",
    )


def site_disagreements_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every runnable block the SITE showed as plain code
    (#567: codeRunnerBlocks.siteDisagrees), never one per block. One of the
    two checks said from the site's build rather than before it (the other is
    quizzes_read_differently_finding, #644): scripts/site_said.py
    hands the blocks the site's transformer recorded to this function, and
    the result is printed with `announce`. Each block is named through
    blockLine or blockLineNoLine, its language by the table row's displayName
    and its reason through the check's own `reasons`, both filled with
    {language}; every value is filled in one pass.
    """
    entry = table["runnableCodeShownAsPlainCode"]
    blocks = facts.get("site_disagreements") or []
    names = {}
    for row in contracts.section(CONTRACT_FILE, "codeRunnerBlocks", "languages"):
        names[row["fence"]] = row["displayName"]
    reasons = entry["reasons"]
    named = []
    for block in blocks[:most]:
        language = names.get(block.get("language") or "", block.get("language") or "")
        reason_text = reasons.get(block.get("reason") or "", reasons["blockNotPrepared"])
        fill = {
            "page": block.get("page", ""),
            "language": language,
            "block": block.get("block", 1),
            "reason": filled(reason_text, {"language": language}),
        }
        if block.get("line") is not None:
            fill["line"] = block["line"]
            piece = entry["blockLine"]
        else:
            piece = entry["blockLineNoLine"]
        named.append(filled(piece, fill))
    if len(blocks) > most:
        named.append(filled(entry["andMore"], {"count": len(blocks) - most}))
    extra = {
        "page": blocks[0].get("page", "") if blocks else "",
        "count": len(blocks),
        # "; " rather than ", ": a reason holds commas.
        "blocks": "; ".join(named),
    }
    return finding(
        "runnableCodeShownAsPlainCode", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(blocks) == 1 else "sentenceForSeveral",
    )


def quizzes_read_differently_finding(facts: dict, course: str, section, table: dict, most: int = MOST_PAGES_NAMED) -> Finding:
    """
    ONE finding for every self-check question the SITE read differently from
    the folder check (#644: quizCallouts.safetyNet), never one per question -
    one piece per `plantoir: error:` line the site's safety net printed.
    Said from the site's build, beside site_disagreements_finding and in the
    same call (scripts/site_said.py). Each is named through the same four
    pieces quizzes_finding uses, and its reason through the check's own
    `reasons`; shownWithNote's {problem} is quizCallouts.words.problems[the
    problem the site found] filled with the site's values. Every value is
    filled in one pass.
    """
    entry = table["quizzesReadDifferently"]
    quizzes = facts.get("quiz_disagreements") or []
    reasons = entry["reasons"]
    problems = contracts.section(CONTRACT_FILE, "quizCallouts", "words", "problems")
    named = []
    for quiz in quizzes[:most]:
        reason_text = reasons.get(quiz.get("reason") or "", reasons["countedDifferently"])
        problem_text = problems.get(quiz.get("problem") or "", problems["nothingToCheck"])
        problem = filled(problem_text, {key: value for key, value in (quiz.get("fill") or {}).items()})
        fill = {"page": quiz.get("page", ""), "reason": filled(reason_text, {"problem": problem})}
        numbered = quiz.get("n") is not None
        has_line = quiz.get("line") is not None
        if numbered:
            fill["n"] = quiz["n"]
        if has_line:
            fill["line"] = quiz["line"]
        if numbered and has_line:
            piece = entry["quizLine"]
        elif numbered:
            piece = entry["quizLineNoLine"]
        elif has_line:
            piece = entry["quizLineNotNumbered"]
        else:
            piece = entry["quizPageOnly"]
        named.append(filled(piece, fill))
    if len(quizzes) > most:
        named.append(filled(entry["andMore"], {"count": len(quizzes) - most}))
    extra = {
        "page": quizzes[0].get("page", "") if quizzes else "",
        "count": len(quizzes),
        # "; " rather than ", ": a reason holds commas.
        "quizzes": "; ".join(named),
    }
    return finding(
        "quizzesReadDifferently", course, section, table,
        extra_fill=extra,
        sentence_key="sentence" if len(quizzes) == 1 else "sentenceForSeveral",
    )


def hand_written_page(facts: dict) -> str:
    """The title of the map the teacher's own page is about to be overwritten
    by (#128: a course can have several maps, each with its own title). An
    older caller's True still means the one title there used to be."""
    title = facts.get("hand_written_coverage_page")
    return title if isinstance(title, str) else "Curriculum Coverage"


def findings(facts: dict, course: str, section) -> list:
    """
    Every finding for one section's build.

    `facts` is deliberately plain data, worked out by the caller — this module
    imports nothing from `build_site` and touches no filesystem of its own,
    which is what lets it be tested without building a site. The keys:

    * `coverage_wanted`      — is the map switched on for this section?
    * `curriculum_found`     — did `_find_curriculum_folders` find at least
                               one folder that actually holds expectation
                               pages?
    * `class_pages_found`    — did the section have any class pages at all?
    * `graded_folders_found` — does any folder on disk count for marks?
    * `class_noun`           — the course's own word for a class page, as
                               course_config.json records it, or None
    * `media_target_exists`  — does the COURSE-level `Media` folder exist? Not
                               `content/Media`, which every build recreates.
    * `section_index_exists`
    * `hand_written_coverage_page` — the title of the first map whose page
                               already exists in the teacher's notes, or None
    * `unreadable_pages`     — [{"page": name in the course folder, "line":
                               n or None}], the pages hidden because their
                               settings could not be read (#246)
    * `front_page_unreadable` — is the section's front page one of them?
    * `links_into_hidden_pages` — [{"from": page, "to": page}], each a link on
                               a page students can see to one they cannot,
                               by place in the course folder (#333)
    * `print_pdf_problems`   — [{"page": place, "file": name as given,
                               "problem": missing | notAPdf | hasAPath}],
                               each a page whose `printPdf:` could not be used
                               (#454)
    * `figure_problems`      — [{"page": place, "engine": tikz | functionplot |
                               statplot (reasons: plotFences.errors),
                               "block": n, "line": n or None, "blockLine": n
                               or None, "reason": figureFences.words.reasons
                               key, "name", "said", and a plot's finished
                               "sentence"}], each a diagram, graph or plot
                               that could not be drawn (#485 E1, #1093)
    * `swift_problems`       — [{"page": place, "block": n, "line": n or None,
                               "reason": codeRunnerBlocks.swift.reasons key,
                               "said": the compiler's first error}], each a
                               runnable Swift block with no program (#493)
    * `quiz_problems`        — [{"page": place, "n": the quiz's place among
                               the page's top-level quizzes or None, "line":
                               n or None, "reason": quizCallouts.words.problems
                               key, "fill": its values}], each a self-check
                               question that cannot be checked (#563)
    * `site_disagreements`   — [{"page": place, "language": fence, "block": n
                               as the site counts it, "line": n or None,
                               "reason": the check's reasons key}], each a
                               runnable block the SITE showed as plain code
                               (#567). Never given by build_site.py: only
                               scripts/site_said.py, from the site's build,
                               says this finding - with quiz_disagreements
                               only beside it.
    * `quiz_disagreements`   — [{"page": place, "n": the quiz's place or None,
                               "line": n or None, "reason": the check's
                               reasons key, "problem": the site's
                               quizCallouts.words.problems key for
                               shownWithNote, "fill": its values}], each a
                               `plantoir: error:` line the site's quiz safety
                               net printed (#644). Never given by
                               build_site.py: scripts/site_said.py says it,
                               after site_disagreements, in the same call.
    * `geogebra_problems`    — [{"page": place, "block": n, "line": n or None,
                               "reason": geogebraFences.words.reasons key,
                               "file", "name", "value", "id", "megabytes"
                               where they apply}], each a GeoGebra sketch
                               that cannot be shown (#578)
    * `phet_problems`        — [{"page": place, "block": n, "line": n or None,
                               "reason": phetFences.words.reasons key, "name",
                               "value", "sim", "near", "language" where they
                               apply}], each a PhET simulation that cannot be
                               shown (#674)
    * `music_problems`       — [{"page": place, "block": n, "line": n or None,
                               "reason": musicFences.words.reasons key,
                               "value", "near", "said", "more", "name" where
                               they apply}], each a problem with a tune (#679)
    * `model_problems`       — [{"page": place, "block": n, "line": n or None,
                               "reason": modelFences.words.reasons key,
                               "file", "name", "value" where they apply}],
                               each a problem with a 3D model (#691)
    * `circuit_problems`     — [{"page": place, "block": n, "line": n or None,
                               "reason": circuitFences.words.problems.reasons
                               key, "file", "name", "value", "megabytes",
                               "limit" where they apply}], each a problem
                               with a circuit (#487)
    """
    table = _checks_by_name()
    found = []

    # Each of the two coverage checks needs the OTHER half of the map to be
    # present before it means anything. A brand-new course has an empty
    # curriculum folder and an empty class folder on day one — the wizard
    # creates both and switches the map on — so an unconditional pair of
    # warnings would fire on every build of a course nobody has broken. That
    # is the nagging this feature must not do: a warning a teacher cannot act
    # on is one they learn to dismiss, and they will dismiss it when it counts.
    #
    # So: complain that the expectations are missing only once there are
    # lessons, and complain that the lessons are missing only once there are
    # expectations. A course with neither has not been written yet and is told
    # nothing.
    coverage_wanted = facts.get("coverage_wanted")
    curriculum_found = facts.get("curriculum_found")
    class_pages_found = facts.get("class_pages_found")
    graded_folders_found = facts.get("graded_folders_found", True)

    if coverage_wanted and not curriculum_found and class_pages_found:
        found.append(finding("curriculumCoverageFoundNothing", course, section, table))

    if coverage_wanted and not class_pages_found and curriculum_found:
        # A club hears its own word (shared-rules.json -> clubWords, #1031).
        if is_a_club(facts.get("class_noun")):
            found.append(finding("courseTeachesNothing", course, section, table,
                                 sentence_key="sentenceForAMeeting", detail_key="detailForAMeeting"))
        else:
            found.append(finding("courseTeachesNothing", course, section, table))

    if coverage_wanted and curriculum_found and not graded_folders_found:
        found.append(finding("noGradedFolders", course, section, table))

    if not facts.get("media_target_exists"):
        found.append(finding("mediaFolderMissing", course, section, table))

    if not facts.get("section_index_exists"):
        found.append(finding("sectionIndexMissing", course, section, table))

    if facts.get("hand_written_coverage_page"):
        found.append(finding("handWrittenCoveragePage", course, section, table,
                             extra_fill={"page": hand_written_page(facts)}))

    # LAST, so the findings above keep their places — the contract's marker
    # examples and #153's console cases are captured in this order.
    if facts.get("unreadable_pages"):
        found.append(shortenable(unreadable_settings_finding, facts, course, section, table))

    # After everything above, for the same reason: the existing examples keep
    # their order (#333).
    if facts.get("links_into_hidden_pages"):
        found.append(shortenable(links_into_hidden_pages_finding, facts, course, section, table))

    # After everything above, so the existing examples keep their order (#454).
    if facts.get("print_pdf_problems"):
        found.append(shortenable(print_pdf_problems_finding, facts, course, section, table))

    # After everything above, so the existing examples keep their order (#485).
    if facts.get("figure_problems"):
        found.append(shortenable(figures_finding, facts, course, section, table))

    # After everything above, so the existing examples keep their order (#493).
    if facts.get("swift_problems"):
        found.append(shortenable(swift_finding, facts, course, section, table))
    # After everything above, so the existing examples keep their order (#563).
    if facts.get("quiz_problems"):
        found.append(shortenable(quizzes_finding, facts, course, section, table))
    # After everything above, so the existing examples keep their order
    # (#567). In practice it arrives alone, from scripts/site_said.py.
    if facts.get("site_disagreements"):
        found.append(shortenable(site_disagreements_finding, facts, course, section, table))
    # After everything above, so the existing examples keep their order
    # (#644). From scripts/site_said.py too, after the code's finding.
    if facts.get("quiz_disagreements"):
        found.append(shortenable(quizzes_read_differently_finding, facts, course, section, table))
    # After everything above, so the existing examples keep their order
    # (#578). From build_site.py, beside the figures' and the quizzes'.
    if facts.get("geogebra_problems"):
        found.append(shortenable(geogebra_finding, facts, course, section, table))
    # After everything above, so the existing examples keep their order
    # (#674). From build_site.py, beside GeoGebra's.
    if facts.get("phet_problems"):
        found.append(shortenable(phet_finding, facts, course, section, table))
    # After everything above, so the existing examples keep their order
    # (#679). From build_site.py, beside PhET's.
    if facts.get("music_problems"):
        found.append(shortenable(music_finding, facts, course, section, table))
    # After everything above, for the same reason (#691).
    if facts.get("model_problems"):
        found.append(shortenable(models_finding, facts, course, section, table))
    if facts.get("circuit_problems"):
        found.append(shortenable(circuit_finding, facts, course, section, table))

    return found


def announce_or_stay_quiet(facts: dict, course: str, section, printer=print) -> None:
    """
    The whole feature, wrapped so it can never break a build.

    This is the first code in a build that MUST read a contract at run time,
    and `contracts.load` deliberately raises rather than falling back to a
    hidden default. Raising is right for a test; it is wrong here. A stale
    `PLANTOIR_CONTRACTS_DIR` on a native Windows run, or an older image pinned
    with `--image`, would otherwise kill a build that used to succeed —
    AFTER the content merge, with a traceback. A health check that destroys
    the build it was checking is worse than the silent failure it replaces.

    So the checks are advisory in the strongest sense: if they cannot run, the
    build carries on and says so in one plain line.
    """
    try:
        announce(findings(facts, course, section), printer=printer)
    except Exception as error:
        printer(f"\u2139\ufe0f  Skipped the folder checks for {course} "
                f"Section {section}: {error}")


def announce(found: list, printer=print) -> None:
    """
    Say each finding twice: once for a person reading the console, and once as
    a machine-readable line the apps parse out of the transcript they are
    already reading.

    The teacher-facing SENTENCE travels in the machine line rather than being
    re-authored on each platform, so the two apps cannot word the same problem
    differently.
    """
    if not found:
        return
    prefix = marker_prefix()
    printer("")
    for item in found:
        printer(f"⚠️  {item.sentence}")
        for paragraph in item.detail.split("\n\n"):
            printer(f"   {paragraph}")
        if item.rebuild is None:
            printer(machine_line.text(prefix, item.as_dict()))
        else:
            # At most machineLineLength.maxCharacters (#666): a finding that
            # names a list names fewer when ten would not fit. The console's
            # own two lines above keep all ten.
            rebuild = item.rebuild
            printer(machine_line.fitted(prefix, lambda most: rebuild(most).as_dict(), MOST_PAGES_NAMED))
