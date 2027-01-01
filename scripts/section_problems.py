#!/usr/bin/env python3
"""
A section's record of its problems (#717): one ROW per problem a build of the
section met, kept beside its built site, so both apps can show them in a
table, mark the section in the sidebar, and tell a teacher when the set
CHANGED - rather than putting every folder problem in a dialog on every
build, which is the arrangement this replaces.

The words are not written here. Each row is worded by site_health's own
makers, called with ONE item, so a row says exactly what the folder problem
says about that item (the contract's singular `sentence`, its `detail`, and
the one piece of the list the detail names - "“Unit 1/Graphs”, diagram 2,
line 14: LaTeX stopped here: ..."). The reasons in that piece come through
the same functions the console and the HEALTH line use - for a figure,
figureFences.words.reasons through figures_finding - so the table cannot
word a problem differently from the console. Everything else - each kind's
label, what identifies a row, where its page comes from - is
contracts/shared-rules.json -> sectionProblems.

Beside those, each row carries what the Problems tab shows of it in parts
(#1235, rulings 306 and 313.4): `name`, `place`, `whatWentWrong`,
`likelyCause` when there is one, and `whatToDo`, filled here from
sectionProblems.problemParts so that neither app fills them (`parts_of`).

**Where.** `<builds root>/<COURSE>/section<N>/.problems.json`, beside
`.build-id` and `.visible-pages.json` (plan review, MED 4): archiving a
section removes it with the section's build, and it moves with a renamed
course. Never in the teacher's folder: this is a machine's build, not a
teacher's decision, and the vault is synced and backed up.

**Three writers, one file, each owning a SLICE of the rows** (`from`):

* build_site.py (`write_after_build`), once the pages the build shows are
  known and before Quartz runs, writes the record afresh: every row the
  folder checks found, plus the previous record's `site` and `deploy` rows
  CARRIED over unchanged (marked `carried`), because this build cannot have
  checked them yet - the site has not said, and a preview never meets the
  deploy's refusal.
* site_said.py (`merge_site_said`), run by the site's emitter on its first
  emit of EVERY site build (plan review, HIGH 1 - before #717 it ran only
  when something disagreed, so a fixed block's row would have stayed for
  ever), replaces the `site` slice and sets `siteSaidComplete`; only in a
  record whose buildId is its own.
* deploy.py (`record_deploy_refusals`) replaces the `deploy` slice when a
  deploy reaches the check that refuses (Cloudflare's largest file).

Each write prints ONE bounded `PLANTOIR_PROBLEMS:` line - counts only, never
a row - which the apps read to know the record has changed. `changed` is
worked out HERE, against the previous build's rows (`before`), so the
"did the set change?" decision lives in the shared code.

Never raises past its callers' `try`: a record that cannot be written costs
the record, never the build.
"""

import hashlib
import json
import os
import tempfile
import time
from datetime import datetime, timezone
from pathlib import Path

import contracts
import machine_line
import site_health

CONTRACT_FILE = "shared-rules"
RECORD_FILE = ".problems.json"
VERSION = 1


# ---- The rules ----------------------------------------------------------------------

def rules(*keys):
    return contracts.section(CONTRACT_FILE, "sectionProblems", *keys)


def marker_prefix() -> str:
    return rules("marker", "prefix")


def kinds() -> dict:
    """Each kind's row in sectionProblems.kinds, by kind."""
    table = {}
    for entry in rules("kinds"):
        table[entry["kind"]] = entry
    return table


# The maker for each kind that names a LIST of items, called with one item.
# Every other kind is a whole-section (or whole-course) problem and is one
# row as the finding stands.
_MAKERS = {
    "pageSettingsUnreadable": site_health.unreadable_settings_finding,
    "linksIntoHiddenPages": site_health.links_into_hidden_pages_finding,
    "printPdfNotFound": site_health.print_pdf_problems_finding,
    "figuresCouldNotBeDrawn": site_health.figures_finding,
    "swiftCouldNotBePrepared": site_health.swift_finding,
    "quizzesNotReady": site_health.quizzes_finding,
    "runnableCodeShownAsPlainCode": site_health.site_disagreements_finding,
    "quizzesReadDifferently": site_health.quizzes_read_differently_finding,
    "geogebraSketchesNotReady": site_health.geogebra_finding,
    "phetSimulationsNotReady": site_health.phet_finding,
    "musicTunesNotRight": site_health.music_finding,
    "modelsNotReady": site_health.models_finding,
    "circuitsNotReady": site_health.circuit_finding,
}


def section_number(section):
    """A section as a number when it is one: deploy.py has it as text."""
    try:
        return int(section)
    except (TypeError, ValueError):
        return section


def cloudflare_is_a_destination(config) -> bool:
    """Whether a course sends a site to Cloudflare Pages, first or as well
    (file-formats.json: deploy_target, additional_deploy_targets). True when
    the settings are not a dict, so a refusal is never dropped on a guess.
    The one rule for build_site.py (which drops a Cloudflare refusal at the
    next build of a course that no longer goes there) and deploy.py (which
    does at a deploy elsewhere): sectionProblems.deployRefusals.carryOver."""
    if not isinstance(config, dict):
        return True
    if config.get("deploy_target") == "cloudflare_pages":
        return True
    for extra in config.get("additional_deploy_targets") or []:
        if isinstance(extra, dict) and extra.get("type") == "cloudflare_pages":
            return True
    return False


def now_text() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


# ---- A problem in parts (#1235) -------------------------------------------------------

PARTS = ("name", "whatWentWrong", "likelyCause", "whatToDo")

# What a problem may come without, and the words then used in place of its
# own: an empty field is often not handed on at all (music._located).
_MAY_BE_EMPTY = ("name", "value", "line", "said", "near", "more")

# A setting with nothing after it: the row for nothing given.
_WITH_NOTHING_GIVEN = {"simulationNotUnderstood": "simulationNotNamed", "materialNotUnderstood": "nothingToShow"}

# The reason a problem is given when it has none the contract knows: the one
# each kind's own maker falls back on (site_health, phet, music, models, circuits).
_WITHOUT_A_REASON = {
    "printPdfNotFound": "pageMissing",
    "figuresCouldNotBeDrawn": "texSaid",
    "swiftCouldNotBePrepared": "notCompiled",
    "quizzesNotReady": "nothingToCheck",
    "runnableCodeShownAsPlainCode": "blockNotPrepared",
    "quizzesReadDifferently": "countedDifferently",
    "geogebraSketchesNotReady": "nothingToShow",
    "phetSimulationsNotReady": "simulationNotNamed",
    "musicTunesNotRight": "tuneNotDrawn",
    "modelsNotReady": "nothingToShow",
    "circuitsNotReady": "notACircuit",
}


def _is_empty(fact: dict, field: str) -> bool:
    return not str("" if fact.get(field) is None else fact[field]).strip()


def _reason_of(kind: str, fact: dict, section) -> str:
    """Which of its kind's rows a problem is said with."""
    if kind == "courseTeachesNothing" and site_health.is_a_club(fact.get("class_noun")):
        return "aClub"
    if kind == "pageSettingsUnreadable" and site_health.is_the_front_page(str(fact.get("page") or ""), section):
        return "theFrontPage"
    if kind not in _WITHOUT_A_REASON:
        return "always"
    if kind == "printPdfNotFound":
        handouts = {"missing": "pageMissing", "notAPdf": "pageNotAPdf", "hasAPath": "pageHasAPath"}
        return handouts.get(fact.get("problem"), "")
    reason = str(fact.get("reason") or "")
    if reason in _WITH_NOTHING_GIVEN and _is_empty(fact, "value"):
        return _WITH_NOTHING_GIVEN[reason]
    asked_for = {"simulationNotFound": "sim", "unknownSound": "value"}.get(reason)
    if asked_for and fact.get("near") and not _is_empty(fact, asked_for):
        return reason + "Near"
    if reason == "abcSaid" and int(fact.get("more") or 0) > 0:
        return "abcSaidMore"
    return reason


def _row_of_parts(kind: str, fact: dict, section) -> dict:
    """The contract's parts for one problem, not yet filled, under the names
    in PARTS."""
    reason = _reason_of(kind, fact, section)
    elsewhere = rules("problemParts", "elsewhere")
    if kind in elsewhere:
        held = contracts.section(CONTRACT_FILE, *elsewhere[kind]["rows"].split("."))
        words = held.get(reason) or held[_WITHOUT_A_REASON[kind]]
        row = {}
        for part, key in elsewhere[kind]["parts"].items():
            row[part] = words.get(key)
        return row
    entry = rules("problemParts", "kinds", kind)
    if fact.get("engine") == "statplot":
        import plot_words  # here, not at the top: a deploy has no plots
        return plot_words.first_that_holds(entry["plotRows"][reason], fact["facts"])
    if reason not in entry["rows"]:
        reason = _WITHOUT_A_REASON[kind]
    row = entry["rows"][reason]
    words = " ".join(row.values())
    for field in _MAY_BE_EMPTY:
        if "{" + field + "}" in words and _is_empty(fact, field):
            without = entry.get("rowsWhenNothingWasSaid" if field == "said" else "rowsWhenNotKnown", {})
            row = without.get(reason, row)
    return row


def _as_it_ends(said) -> str:
    """What LaTeX, Swift or the notation's reader said, with one full stop."""
    text = str(said or "").strip()
    if text and text[-1] not in ".!?…":
        text += "."
    return text


def _values(kind: str, fact: dict, course: str, section) -> dict:
    """What a problem's parts are filled with: its own fields, under the names
    they have in the contract, and what its kind's maker adds to them."""
    held = fact
    if kind in ("quizzesNotReady", "quizzesReadDifferently"):
        # {n} in the words is a line of the answers, never the question's number.
        held = fact.get("fill") or {}
    elif fact.get("engine") == "statplot":
        import plot_words
        held = plot_words.as_shown(fact.get("reason"), fact["facts"])
    values = dict.fromkeys(_MAY_BE_EMPTY, "")
    for name, value in held.items():
        values[name] = "" if value is None else value
    values["course"] = course
    values["section"] = section
    values["said"] = _as_it_ends(values["said"])
    values["near"] = str(values["near"]).split(", ")[0]
    if kind == "linksIntoHiddenPages":
        if _leads_to_the_front_page(kind, fact, section):
            values["to"] = "the " + site_health.front_page_name().lower()
    elif kind == "figuresCouldNotBeDrawn" and fact.get("engine") != "statplot":
        values["kind"] = _figure_kind(fact)
        values["seconds"] = contracts.section(CONTRACT_FILE, "figureFences", "timing", "perDiagramSeconds")
    elif kind == "geogebraSketchesNotReady":
        values["limit"] = contracts.section(CONTRACT_FILE, "geogebraFences", "files", "largestFileMegabytes")
    elif kind == "swiftCouldNotBePrepared":
        swift = contracts.section(CONTRACT_FILE, "codeRunnerBlocks", "swift")
        values["gigabytes"] = swift["room"]["needGigabytes"]
        values["downloadGigabytes"] = swift["downloadGigabytes"]["windows" if os.name == "nt" else "mac"]
    elif kind == "runnableCodeShownAsPlainCode":
        values["language"] = _language_name(fact)
    elif kind == "quizzesReadDifferently" and fact.get("reason") == "shownWithNote":
        # The problem the WEBSITE found, in that problem's own words.
        found = {"reason": fact.get("problem"), "fill": fact.get("fill")}
        words = _row_of_parts("quizzesNotReady", found, section)
        own = _values("quizzesNotReady", found, course, section)
        values["problem"] = site_health.filled(words["whatWentWrong"], own)
        values["whatToDo"] = site_health.filled(words["whatToDo"], own)
    return values


def _leads_to_the_front_page(kind: str, fact: dict, section) -> bool:
    """Whether a link leads to the section's own front page, which is then
    “the front page” in the words, without quotation marks (problemParts.fill)."""
    return kind == "linksIntoHiddenPages" and site_health.is_the_front_page(str(fact.get("to") or ""), section)


def _figure_kind(fact: dict) -> str:
    return site_health._checks_by_name()["figuresCouldNotBeDrawn"]["kinds"][fact["engine"]]


def _language_name(fact: dict) -> str:
    for language in contracts.section(CONTRACT_FILE, "codeRunnerBlocks", "languages"):
        if language["fence"] == fact.get("language"):
            return language["displayName"]
    return str(fact.get("language") or "")


def _place(kind: str, spec: dict, fact: dict, section) -> str:
    """The grey line under what went wrong: the page as the Page column says
    it, and where on it."""
    if not spec.get("page"):
        return rules("words", "wholeCourse" if spec["scope"] == "course" else "wholeSection")
    values = {}
    for name, value in fact.items():
        if value is not None:
            values[name] = value
    values[spec["page"]] = site_health.page_as_the_teacher_knows_it(str(fact.get(spec["page"]) or ""), section)
    values.setdefault("block", 1)
    has_line = fact.get("line") is not None
    if kind == "modelsNotReady":
        words = contracts.section(CONTRACT_FILE, "modelFences", "words")
        return values["page"] + ", " + site_health.filled(words["place" if has_line else "placeNoLine"], values)
    if kind == "circuitsNotReady":
        words = contracts.section(CONTRACT_FILE, "circuitFences", "words", "problems")
        return site_health.filled(words["place" if has_line else "placeNoLine"], values)
    places = rules("problemParts", "kinds", kind, "place")
    if kind == "figuresCouldNotBeDrawn":
        values["kind"] = _figure_kind(fact)
    elif kind == "runnableCodeShownAsPlainCode":
        values["language"] = _language_name(fact)
    shape = "line" if has_line and "line" in places else "noLine"
    if "pageOnly" in places and fact.get("n") is None:
        shape = "lineNotNumbered" if has_line else "pageOnly"
    elif "lineInBlock" in places and not has_line and fact.get("blockLine") is not None:
        shape = "lineInBlock"
    return site_health.filled(places[shape], values)


def parts_of(kind: str, fact: dict, course: str, section) -> dict:
    """
    What the Problems tab says of one problem (sectionProblems.problemParts):
    {"name" with its line, "place", "whatWentWrong", "likelyCause" (left out
    when there is none), "whatToDo"}, each filled in one pass. A problem the
    contract has no words for raises: scripts/test_section_problems.py makes every
    kind and every reason, so that none reaches a teacher.
    """
    row = _row_of_parts(kind, fact, section)
    values = _values(kind, fact, course, section)
    made = {"place": _place(kind, kinds()[kind], fact, section)}
    for part in PARTS:
        words = row.get(part)
        if not words:
            continue
        if _leads_to_the_front_page(kind, fact, section):
            words = words.replace("“{to}”", "{to}")
        made[part] = site_health.filled(words, values)
    if fact.get("line") is not None:
        line = rules("problemParts", "line")
        shape = line["near"] if kind in line["nearKinds"] else line["line"]
        made["name"] = site_health.filled(shape, {"name": made["name"], "line": fact["line"]})
    return made


# ---- Rows -----------------------------------------------------------------------------

def prompt_line(text: str) -> str:
    """
    A row's text for an outside assistant's prompt (717b; plan review, MED
    9): ONE line, at most prompt.maxCharacters, with each of prompt.replace's
    characters written as the contract says. Windows hands the prompt to
    `cmd /k`, which cannot carry a newline and expands `%` - the TeX comment
    character, which appears in what an engine says.
    """
    spec = rules("prompt")
    line = str(text or "")
    for pair in spec["replace"]:
        line = line.replace(pair[0], pair[1])
    # After the replacing, so " percent sign " never leaves two spaces or
    # one at an end (#717 review L2).
    line = " ".join(line.split())
    most = int(spec["maxCharacters"])
    if len(line) > most:
        line = line[:most - 1].rstrip() + "…"
    return line


def _identity(kind: str, spec: dict, fact: dict) -> str:
    parts = [kind]
    for field in spec.get("identity") or []:
        value = fact.get(field)
        parts.append("" if value is None else str(value))
    return "|".join(parts)


def _item_as_shown(item: str, fact: dict, section) -> str:
    """The item as the table shows it: the section's own front page by its
    name, without quotation marks, in place of “section1/index”
    (sectionProblems.theFrontPage, ruling 274.5). Every maker puts a page's
    place between those marks, at either end of a link."""
    for field in ("page", "from", "to"):
        place = str(fact.get(field) or "")
        name = site_health.page_as_the_teacher_knows_it(place, section)
        if name != place:
            item = item.replace(f"“{place}”", name)
    return item


def _row(kind: str, spec: dict, fact: dict, made, item: str, parts: dict) -> dict:
    page_field = spec.get("page")
    page = str(fact.get(page_field) or "") if page_field else ""
    row = {
        "id": _identity(kind, spec, fact),
        "kind": kind,
        "page": page,
        "reason": str(fact.get("reason") or ""),
        "item": item,
        "sentence": made.sentence,
        "detail": made.detail,
        "fixable": bool(made.fixable),
        "prompt": prompt_line(item if page else made.sentence),
        "from": spec.get("from", "build"),
    }
    row.update(parts)
    return row


def _list_rows(kind: str, items: list, course: str, section, table: dict) -> list:
    """One row per item of a list check, worded by its own maker with that
    item alone. The piece the detail names (`item`) is the maker's detail
    with each of the contract's details replaced by its list placeholder
    alone, so it is the very piece the folder problem names - never a copy of
    its rule.
    Only the section's front page is then named as the table names it."""
    spec = kinds()[kind]
    make = _MAKERS[kind]
    item_table = dict(table)
    item_table[kind] = dict(table[kind])
    for key in table[kind]:
        # The front page has details of its own (pageSettingsUnreadable).
        if key.startswith("detail"):
            item_table[kind][key] = "{" + spec["item"] + "}"
    found = []
    for fact in items:
        single = {spec["facts"]: [fact]}
        made = make(single, course, section, table)
        piece = make(single, course, section, item_table).detail
        row = _row(kind, spec, fact, made, piece, parts_of(kind, fact, course, section))
        # After the prompt is made from it: an assistant needs the page's place.
        row["item"] = _item_as_shown(piece, fact, section)
        found.append(row)
    return found


def _no_two_alike(found: list) -> list:
    """An id met twice gets its place after it ("#2", "#3"), so two quizzes
    nested on one page - which have no number (`n` is None) - are two rows
    (plan review, LOW 10)."""
    seen = {}
    for row in found:
        count = seen.get(row["id"], 0) + 1
        seen[row["id"]] = count
        if count > 1:
            row["id"] = f"{row['id']}#{count}"
    return found


def _whole_section_fact(kind: str, facts: dict) -> dict:
    """What a problem of the whole section or course has of its own: the noun
    a club uses, and the title of the map a teacher's page is in the way of."""
    if kind == "courseTeachesNothing":
        return {"class_noun": facts.get("class_noun")}
    if kind == "handWrittenCoveragePage":
        return {"page": site_health.hand_written_page(facts)}
    return {}


def rows(facts: dict, course: str, section) -> list:
    """Every row a build's folder checks found, in the findings' own order
    (site_health.findings), each list check's items in their order."""
    table = site_health._checks_by_name()
    spec_of = kinds()
    found = []
    for finding in site_health.findings(facts, course, section):
        spec = spec_of.get(finding.name)
        if spec is None:
            continue
        if spec.get("facts"):
            found.extend(_list_rows(finding.name, facts.get(spec["facts"]) or [], course, section, table))
        else:
            parts = parts_of(finding.name, _whole_section_fact(finding.name, facts), course, section)
            found.append(_row(finding.name, spec, {}, finding, finding.sentence, parts))
    return _no_two_alike(found)


def site_rows(site_disagreements: list, quiz_disagreements: list, course: str, section) -> list:
    """The two kinds only the site can say (#567, #644), as site_said.py has them."""
    table = site_health._checks_by_name()
    found = []
    found.extend(_list_rows("runnableCodeShownAsPlainCode", site_disagreements or [], course, section, table))
    found.extend(_list_rows("quizzesReadDifferently", quiz_disagreements or [], course, section, table))
    return _no_two_alike(found)


def deploy_rows(oversized: list, course: str, section) -> list:
    """Each file Cloudflare Pages refuses (deploy.py's oversized_for_cloudflare:
    [(path in the site, bytes)]), one row each, worded by
    sectionProblems.deployRefusals."""
    kind = "filesTooLargeForCloudflare"
    spec = kinds()[kind]
    words = rules("deployRefusals", kind)
    found = []
    for path, size in oversized:
        fill = {"course": str(course), "section": str(section), "file": str(path),
                "megabytes": f"{size / (1024 * 1024):.1f}"}
        item = site_health.filled(words["item"], fill)
        made = site_health.Finding(kind, site_health.filled(words["sentence"], fill),
                                   site_health.filled(words["detail"], fill), False, course, section)
        fact = {"file": str(path), "megabytes": fill["megabytes"]}
        row = _row(kind, spec, fact, made, item, parts_of(kind, fact, course, section))
        row["prompt"] = prompt_line(made.sentence + " " + item)
        found.append(row)
    return _no_two_alike(found)


# ---- The record -----------------------------------------------------------------------

def record_path(host_output_dir) -> Path:
    return Path(host_output_dir) / RECORD_FILE


def read(path) -> dict | None:
    """The record at `path`, or None when there is none this code can read."""
    try:
        record = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    if not isinstance(record, dict) or record.get("version") != VERSION or not isinstance(record.get("rows"), list):
        return None
    return record


# How often, and how long apart, a replace refused by a reader is tried again.
REPLACE_ATTEMPTS = 10
REPLACE_PAUSE_SECONDS = 0.05


def _write(path, record: dict) -> None:
    """Atomically: a reader never meets half a file.

    On Windows a replace is REFUSED (PermissionError, WinError 5) while any
    other handle has the file open - even one that shares delete, measured on
    Windows 11 26200 with Python 3.14.10 (#734 implementation review, finding
    2) - and the app reads the record whenever its window comes to the front.
    So a refused replace is tried again, ten times 50 ms apart, before the
    record is given up; elsewhere it never happens and costs nothing.
    """
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    handle, temporary = tempfile.mkstemp(prefix=".problems-", suffix=".json", dir=str(path.parent))
    try:
        with os.fdopen(handle, "w", encoding="utf-8") as stream:
            json.dump(record, stream, indent=2, ensure_ascii=False, sort_keys=True)
            stream.write("\n")
        for attempt in range(1, REPLACE_ATTEMPTS + 1):
            try:
                os.replace(temporary, path)
                break
            except PermissionError:
                if attempt == REPLACE_ATTEMPTS:
                    raise
                time.sleep(REPLACE_PAUSE_SECONDS)
    except BaseException:
        try:
            os.unlink(temporary)
        except OSError:
            pass
        raise


def _keep_when_first_found(found: list, earlier: list, built_at: str) -> None:
    first = {}
    for row in earlier:
        if row.get("id") and row.get("firstSeen"):
            first[row["id"]] = row["firstSeen"]
    for row in found:
        row["firstSeen"] = first.get(row["id"], built_at)
        row["lastSeen"] = built_at


def _carried(row: dict) -> dict:
    kept = dict(row)
    kept["carried"] = True
    return kept


def _finish(record: dict) -> dict:
    """`changed` against the previous build's rows, and the alert's key: the
    build's id, and - when a deploy's refusal is among the rows - which
    refusals, so a deploy of the same build that is newly refused can raise
    the alert again while the same refusal again cannot."""
    now_ids = [row["id"] for row in record["rows"]]
    before = record.get("before") or []
    record["changed"] = {
        "new": [one for one in now_ids if one not in before],
        "gone": [one for one in before if one not in now_ids],
    }
    refused = sorted(row["id"] for row in record["rows"] if row.get("from") == "deploy")
    record["alertKey"] = record["buildId"]
    if refused:
        record["alertKey"] = f"{record['buildId']}+{_ids_hash(refused)}"
    return record


def _ids_hash(ids: list) -> str:
    return hashlib.sha256("\n".join(ids).encode("utf-8")).hexdigest()[:8]


def marker_payload(record: dict) -> dict:
    return {
        "course": record["course"],
        "section": record["section"],
        "buildId": record["buildId"],
        "alertKey": record["alertKey"],
        "rows": len(record["rows"]),
        "new": len(record["changed"]["new"]),
        "gone": len(record["changed"]["gone"]),
    }


def announce(record: dict, printer=print) -> None:
    printer(machine_line.text(marker_prefix(), marker_payload(record)))


def made_after_build(previous: dict | None, course: str, section, build_id: str, occasion: str,
                     facts: dict, pages_shown: list, built_at: str,
                     cloudflare_is_a_destination: bool = True) -> dict:
    """The record build_site writes, as a pure function of the previous one."""
    earlier = []
    if previous and str(previous.get("course")) == str(course) and str(previous.get("section")) == str(section):
        earlier = previous.get("rows") or []
    found = rows(facts, course, section)
    _keep_when_first_found(found, earlier, built_at)
    for row in earlier:
        if row.get("from") == "site":
            found.append(_carried(row))
        # A Cloudflare refusal lives only while Cloudflare is among the
        # course's destinations (#717 review M1): a course moved to Netlify or
        # a folder drops it at its next build, which every way of deploying
        # makes or has made - deploy.sh's folder path included.
        elif row.get("from") == "deploy" and cloudflare_is_a_destination:
            found.append(_carried(row))
    record = {
        "version": VERSION,
        "course": course,
        "section": section_number(section),
        "buildId": build_id,
        "builtAt": built_at,
        "occasion": occasion,
        "rows": found,
        "pagesShown": list(pages_shown or []),
        "before": [row["id"] for row in earlier if row.get("id")],
        "siteSaidComplete": False,
    }
    return _finish(record)


def write_after_build(host_output_dir, course: str, section, build_id: str, occasion: str,
                      facts: dict, pages_shown: list, printer=print, built_at: str = None,
                      config=None) -> None:
    """build_site.py's write, wrapped so it never breaks a build. `config`
    is the course's settings, for cloudflare_is_a_destination."""
    try:
        path = record_path(host_output_dir)
        record = made_after_build(read(path), course, section, build_id, occasion, facts,
                                  pages_shown, built_at or now_text(),
                                  cloudflare_is_a_destination=cloudflare_is_a_destination(config))
        _write(path, record)
        announce(record, printer=printer)
    except Exception as error:
        printer(f"ℹ️  Could not keep the list of problems for {course} Section {section}: {error}")


def merged_from_site(record: dict, build_id: str, found: list) -> dict | None:
    """The record with the site's slice replaced, or None when it is not this
    build's record (a later build has written it since, or none has)."""
    if not record or record.get("buildId") != build_id:
        return None
    earlier = [row for row in record["rows"] if row.get("from") == "site"]
    _keep_when_first_found(found, earlier, record.get("builtAt") or now_text())
    kept = [row for row in record["rows"] if row.get("from") != "site"]
    merged = dict(record)
    merged["rows"] = kept + found
    merged["siteSaidComplete"] = True
    return _finish(merged)


def merge_site_said(path, build_id: str, site_disagreements: list, quiz_disagreements: list,
                    course: str, section, printer=print) -> None:
    """site_said.py's write, wrapped so it never breaks the site."""
    try:
        found = site_rows(site_disagreements, quiz_disagreements, course, section)
        merged = merged_from_site(read(path), build_id, found)
        if merged is None:
            return
        _write(path, merged)
        announce(merged, printer=printer)
    except Exception as error:
        printer(f"ℹ️  Could not add what the website found to the list of problems for "
                f"{course} Section {section}: {error}")


def merged_from_deploy(record: dict | None, build_id: str, course: str, section, found: list,
                       checked_at: str) -> dict:
    """The record with the deploy's slice replaced. A section built before
    #717 has no record; one is started with the deploy's rows alone, its
    pages unknown (so it proves nothing about another section's rows)."""
    if not record:
        record = {"version": VERSION, "course": course, "section": section_number(section),
                  "buildId": build_id or "", "builtAt": checked_at, "occasion": "deploy",
                  "rows": [], "pagesShown": [], "before": [], "siteSaidComplete": False}
    earlier = [row for row in record["rows"] if row.get("from") == "deploy"]
    _keep_when_first_found(found, earlier, checked_at)
    kept = [row for row in record["rows"] if row.get("from") != "deploy"]
    merged = dict(record)
    merged["rows"] = kept + found
    return _finish(merged)


def record_deploy_refusals(section_dir, build_id: str, course: str, section, oversized: list,
                           printer=print) -> None:
    """deploy.py's write: `oversized` is every file this deploy was refused
    for, empty when it reached the check and nothing was too large."""
    try:
        path = record_path(section_dir)
        found = deploy_rows(oversized, course, section)
        record = read(path)
        had = record is not None and any(row.get("from") == "deploy" for row in record["rows"])
        if not found and not had:
            return
        merged = merged_from_deploy(record, build_id, course, section, found, now_text())
        _write(path, merged)
        announce(merged, printer=printer)
    except Exception as error:
        printer(f"ℹ️  Could not keep the list of problems for {course} Section {section}: {error}")
