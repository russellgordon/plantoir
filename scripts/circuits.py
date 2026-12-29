#!/usr/bin/env python3
"""
Circuits students can try, from a page's own ```circuit fences (#487).

A teacher writes, on a page:

    ```circuit
    file: RC charging.txt
    alt: A capacitor charges through a resistor.
    editable: false
    current: electron
    picture: RC charging.png
    ```

and students get a card with the description, the teacher's picture when one
is named, and a button; a tap opens a circuit simulator with that circuit in
it, served by the class website itself. Students can change the circuit
unless `editable: false` locks it (ruling 305.1), and current moves the
conventional way unless the block says `current: electron` (305.3).

This module is the build's half. It finds those fences on the pages students
can see (by the gate's own visibility rule), reads each one
(circuitFences.settings), finds the file it names (beside the page, from the
top of the course folder, or in Media: geogebra.find_in_content), checks that
it is a circuit this copy of the simulator can show, whole, and copies it
into `quartz/static/circuit-files/` under a name made from what it holds. The
manifest it leaves in `quartz/plantoir-circuits/` is read by the site's
transformer (support/quartz/plugins/transformers/plantoirCircuits.ts), and
the site's loader (support/quartz/components/scripts/circuits.inline.ts)
makes the frame only when a student taps.

WHY THE FILE IS CHECKED HERE: the simulator leaves out a part it does not
know, and reads a web page that says "not found" as a circuit, and says
nothing of either. A teacher would see it only by trying the page.

A block that cannot be shown stays the code block it was and is a folder
problem (circuitsNotReady), in the shape ruling 306 gives a problem: a short
name for its row, and a title, a place and paragraphs for its explanation
(problem_parts). Nothing is downloaded here, so nothing here stops a build.

Every rule a case can pin is in contracts/shared-rules.json -> circuitFences,
and scripts/test_circuits.py runs them. The reasons are in
documentation/05-build-pipeline.md -> "Circuits students can try".
"""

import hashlib
import json
import math
import re
import shutil
import xml.etree.ElementTree as ElementTree
from pathlib import Path

import contracts
import figures
import geogebra
import markdown_code
import site_health
import toolchain_paths

LANGUAGE = "circuit"
ENGINE = "circuitjs"
WORKSPACE = "plantoir-circuits"
SITE_FOLDER = "circuit-files"
# How many parts a problem names. No more are looked for: a file of nothing but
# unknown parts otherwise held the build for a minute.
NAMED_PARTS = 3


def rules(*keys):
    return contracts.section("shared-rules", "circuitFences", *keys)


def words() -> dict:
    return rules("words")


# ---- Reading a fence -----------------------------------------------------------

_SETTING = re.compile(r"^([a-z_0-9]+)[ \t]*:[ \t]*(.*?)[ \t]*$")


def _name_given(value: str) -> str:
    """A file's name as the fence gives it: quotes off, then the brackets of
    an Obsidian link."""
    text = figures.js_trim(value)
    if text.startswith("[[") and text.endswith("]]"):
        text = figures.js_trim(text[2:-2])
    return text


def _unquoted(value: str) -> str:
    if len(value) >= 2 and value[0] == value[-1] and value[0] in "\"'":
        return value[1:-1]
    return value


def read_fence(body: str) -> dict:
    """
    One fence's settings (circuitFences.settings): {"settings", "problems",
    "notes", "lines" {setting: its line in the fence}}.
    """
    known = set(rules("settings", "known"))
    switches = set(rules("settings", "switches"))
    currents = rules("settings", "currents")
    lines = body.replace("\r\n", "\n").replace("\r", "\n").split("\n")
    settings = {}
    problems = []
    notes = []
    given_at = {}
    for index, line in enumerate(lines):
        text = figures.js_trim(line)
        if not text or text == "---" or text.startswith("//"):
            continue
        match = _SETTING.match(text)
        if match is None or match.group(1) not in known:
            name = match.group(1) if match is not None else text
            notes.append({"reason": "unknownSetting", "blockLine": index + 1, "name": name})
            continue
        key, value = match.group(1), _unquoted(match.group(2))
        given_at[key] = index + 1
        if key in switches:
            lowered = value.strip().lower()
            if lowered in geogebra._TRUE:
                settings[key] = True
            elif lowered in geogebra._FALSE:
                settings[key] = False
            else:
                problems.append({"reason": "trueOrFalseExpected", "blockLine": index + 1,
                                 "name": key, "value": value})
        elif key == "current":
            lowered = value.strip().lower()
            if lowered in currents:
                settings[key] = lowered
            else:
                problems.append({"reason": "currentNotUnderstood", "blockLine": index + 1, "value": value})
        elif key in ("file", "picture"):
            name = _name_given(value)
            if name:
                settings[key] = name
        elif value.strip():
            settings[key] = value.strip()
    if "file" not in settings:
        problems.insert(0, {"reason": "fileNotNamed", "blockLine": given_at.get("file")})
    return {"settings": settings, "problems": problems, "notes": notes, "lines": given_at}


def circuits_on_page(text: str) -> list:
    """The circuit fences on one page, in order: [{"block", "line", "body", "key"}]."""
    found = []
    for block in markdown_code.fenced_blocks_the_site_shows(text):
        if block["lang"] != LANGUAGE or block["nested"]:
            continue
        found.append({"block": len(found) + 1, "line": block["line"], "body": block["body"],
                      "key": figures.key_of(block["body"])})
    return found


def address_query(settings: dict, sliders: bool) -> str:
    """What follows the `?` in the frame's address (circuitFences.address)."""
    parts = list(rules("address", "fixed"))
    parts.append("conventionalCurrent=" + ("false" if settings.get("current") == "electron" else "true"))
    if settings.get("editable", True):
        parts.append("editable=true")
    else:
        parts += ["editable=false", "hideMenu=true"]
        if not sliders:
            parts.append("hideSidebar=true")
    return "&".join(parts)


# ---- The simulator, and a circuit's file ----------------------------------------

def parts_known(vendor_dir=None):
    """The simulator's own list of the parts it has (circuit_engine.py
    parts_known), or None when the simulator is not there."""
    vendor = Path(vendor_dir) if vendor_dir is not None else toolchain_paths.VENDOR_DIR
    folder = vendor / ENGINE
    if not (folder / "circuitjs.js").is_file():
        return None
    try:
        parts = json.loads((folder / "parts.json").read_text(encoding="utf-8"))
        return {"tags": set(parts["tags"]), "lines": set(parts["lines"]), "bytesToOpen": int(parts["bytesToOpen"])}
    except (OSError, ValueError, KeyError, TypeError):
        return None


def _megabytes(count: int) -> str:
    """A size in tenths of a megabyte, never 0.0."""
    return f"{max(1, math.floor(count / 100000 + 0.5)) / 10:.1f}"


def _some(names: list) -> str:
    return ", ".join(names[:NAMED_PARTS])


def circuit_problem(text: str, parts: dict) -> dict:
    """
    What is wrong with a circuit's text, or that nothing is
    (circuitFences.files): {"reason": None or a key of
    words.problems.reasons, "value": the parts not known, "sliders"}.
    """
    text = text.lstrip()
    unknown = []
    sliders = False
    if text.startswith("<cir"):
        try:
            root = ElementTree.fromstring(text)
        except ElementTree.ParseError:
            return {"reason": "notACircuit"}
        if root.tag != "cir" or root.get("lib") == "1" or root.get("sublib") == "1":
            return {"reason": "notACircuit"}
        for part in root:
            if part.tag == "adj":
                sliders = True
            if len(unknown) < NAMED_PARTS and part.tag not in parts["tags"] and part.tag not in unknown:
                unknown.append(part.tag)
    elif text.startswith("$"):
        for line in text.splitlines():
            pieces = re.split(r"[ +\t]+", line.strip())
            if not pieces[0]:
                continue
            if pieces[0] == "38":
                sliders = True
            kind = pieces[0]
            # A line the simulator starts with a letter is known by that letter alone.
            if not kind.isdigit():
                kind = kind[0]
            if len(unknown) < NAMED_PARTS and kind not in parts["lines"] and kind not in unknown:
                unknown.append(kind)
    else:
        return {"reason": "notACircuit"}
    if unknown:
        return {"reason": "partNotKnown", "value": _some(unknown)}
    return {"reason": None, "sliders": sliders}


# ---- What a teacher reads --------------------------------------------------------

def problem_parts(problem: dict, said: dict) -> dict:
    """
    One problem in ruling 306's shape (circuitFences.words.problems):
    {"row", "title", "place", "paragraphs"}. Every value is filled in one
    pass, so a file's name that holds a brace is shown as it is.
    """
    shape = said["problems"]
    # A record that lost its reason is still a row, never a page of errors.
    about = shape["reasons"].get(problem.get("reason")) or shape["reasons"]["notACircuit"]
    line = "" if problem.get("line") is not None else "NoLine"
    paragraphs = []
    for part in ("cause", "fix"):
        if about.get(part):
            paragraphs.append(site_health.filled(about[part], problem))
    return {
        # The short name first: a problem's own `name` is a setting's.
        "row": site_health.filled(shape["row" + line], dict(problem, name=about["name"])),
        "title": site_health.filled(about["title"], problem),
        "place": site_health.filled(shape["place" + line], problem),
        "paragraphs": paragraphs,
    }


def reason_sentence(problem: dict, said: dict) -> str:
    """The whole explanation as one run of sentences: what today's one cell
    and the build's own line say (`oneCell`), or a note's words."""
    if problem.get("reason") in said["notes"]:
        return site_health.filled(said["notes"][problem["reason"]], problem)
    parts = problem_parts(problem, said)
    return said["problems"]["oneCell"].join([parts["title"]] + parts["paragraphs"])


def error_line(problem: dict, said: dict, kind="error") -> str:
    """`plantoir: error: Unit 2/Capacitors.md: circuit block 1, line 12: ...`."""
    where = f"{problem['page']}.md"
    if problem.get("block") is not None:
        where += f": circuit block {problem['block']}"
    if problem.get("line") is not None:
        where += f", line {problem['line']}"
    return f"plantoir: {kind}: {where}: {reason_sentence(problem, said)}"


def health_finding_facts(outcome: dict) -> list:
    """The `circuit_problems` fact for site_health: one entry per problem."""
    return list(outcome.get("problems") or [])


# ---- The whole pass ---------------------------------------------------------------

def pages_students_see(content_root, is_hidden, place_of, source_of, skip=None) -> list:
    return figures.pages_students_see(content_root, is_hidden, place_of, source_of, skip=skip,
                                      must_contain=LANGUAGE)


def _located(found: dict, problem: dict) -> dict:
    line = found.get("fileLine")
    if line is not None and problem.get("blockLine") is not None:
        line += problem["blockLine"]
    located = {"page": found["place"], "block": found["block"], "key": found["key"], "line": line,
               "blockLine": problem.get("blockLine"), "reason": problem["reason"]}
    for name in ("name", "value", "file", "megabytes", "limit"):
        if problem.get(name) is not None:
            located[name] = problem[name]
    return located


def _name_of(data: bytes, suffix: str) -> str:
    return hashlib.sha256(data).hexdigest()[:16] + suffix


def _read_circuit(settings: dict, page: dict, content_root, parts: dict) -> dict:
    """The circuit a fence names: {"problem": …} or {"data", "sliders"}."""
    name = settings["file"]
    at = geogebra.find_in_content(name, page["path"], content_root)
    if at is None:
        return {"problem": {"reason": "fileNotFound", "file": name}}
    path = Path(content_root).joinpath(*at.split("/"))
    largest = rules("files", "largestBytes")
    try:
        size = path.stat().st_size
        if size > largest:
            return {"problem": {"reason": "fileTooLarge", "file": name,
                                "megabytes": _megabytes(size), "limit": _megabytes(largest)}}
        text = path.read_bytes().decode("utf-8-sig")
    except OSError:
        return {"problem": {"reason": "fileNotFound", "file": name}}
    except UnicodeDecodeError:
        return {"problem": {"reason": "notACircuit", "file": name}}
    looked = circuit_problem(text, parts)
    if looked["reason"] is not None:
        return {"problem": dict(looked, file=name)}
    return {"data": text.encode("utf-8"), "sliders": looked["sliders"]}


def _read_picture(settings: dict, page: dict, content_root) -> dict:
    """The teacher's own picture: {"problem": …}, {"data", "suffix"}, or {}."""
    name = settings.get("picture")
    if name is None:
        return {}
    suffix = Path(name.replace("\\", "/")).suffix.lower()
    if suffix.lstrip(".") not in rules("files", "pictures"):
        return {"problem": {"reason": "notAPicture", "file": name}}
    at = geogebra.find_in_content(name, page["path"], content_root)
    if at is None:
        return {"problem": {"reason": "pictureNotFound", "file": name}}
    try:
        data = Path(content_root).joinpath(*at.split("/")).read_bytes()
    except OSError:
        return {"problem": {"reason": "pictureNotFound", "file": name}}
    return {"data": data, "suffix": suffix}


def _write_site_files(output_dir, manifest, files: dict) -> None:
    """quartz/plantoir-circuits/manifest.json and quartz/static/circuit-files/
    - or neither, when no circuit is shown, so the transformer leaves every
    page exactly as it was."""
    workspace = Path(output_dir) / "quartz" / WORKSPACE
    folder = Path(output_dir) / "quartz" / "static" / SITE_FOLDER
    if manifest is None:
        for gone in (workspace, folder):
            if gone.exists():
                shutil.rmtree(gone, ignore_errors=True)
        return
    geogebra._write_if_changed(
        workspace / "manifest.json",
        (json.dumps(manifest, ensure_ascii=False, sort_keys=True, indent=1) + "\n").encode("utf-8"))
    for name, data in files.items():
        geogebra._write_if_changed(folder / name, data)
    for existing in list(folder.iterdir()):
        if existing.name not in files:
            shutil.rmtree(existing, ignore_errors=True) if existing.is_dir() else existing.unlink()


def prepare(pages: list, output_dir, content_root, vendor_dir=None, printer=print) -> dict:
    """
    Every circuit fence on the pages students can see, read, its file found
    and checked, and handed to the site. `pages` is
    figures.pages_students_see's shape. Answers {"counts": {"circuitjs":
    pages with a circuit shown}, "problems", "notes", "circuits": n,
    "shown": n}.
    """
    said = words()
    outcome = {"counts": {ENGINE: 0}, "problems": [], "notes": [], "circuits": 0, "shown": 0}
    entries = {}
    files = {}
    pages_shown = set()
    parts = parts_known(vendor_dir)

    for page in pages:
        found_here = circuits_on_page(page["text"])
        if not found_here:
            continue
        source_found = circuits_on_page(page["source"]) if page.get("source") else []
        for found in found_here:
            outcome["circuits"] += 1
            found["place"] = page["place"]
            found["fileLine"] = geogebra._file_line_of(found, source_found)
            read = read_fence(found["body"])
            settings = read["settings"]
            for note in read["notes"]:
                outcome["notes"].append(_located(found, note))
            if read["problems"]:
                outcome["problems"].append(_located(found, read["problems"][0]))
                continue
            if parts is None:
                outcome["problems"].append(_located(found, {"reason": "engineMissing"}))
                continue
            circuit = _read_circuit(settings, page, content_root, parts)
            if "problem" in circuit:
                outcome["problems"].append(
                    _located(found, dict(circuit["problem"], blockLine=read["lines"]["file"])))
                continue
            picture = _read_picture(settings, page, content_root)
            if "problem" in picture:
                outcome["problems"].append(
                    _located(found, dict(picture["problem"], blockLine=read["lines"]["picture"])))
            if "alt" not in settings:
                outcome["notes"].append(_located(found, {"reason": "missingAlt"}))
            circuit_name = _name_of(circuit["data"], ".txt")
            files[circuit_name] = circuit["data"]
            picture_path = None
            if "data" in picture:
                picture_name = _name_of(picture["data"], picture["suffix"])
                files[picture_name] = picture["data"]
                picture_path = f"static/{SITE_FOLDER}/{picture_name}"
            entries.setdefault(geogebra.page_key(page["path"]), {})[found["key"]] = {
                "ok": True,
                "alt": settings.get("alt") or said["site"]["untitled"],
                "circuit": f"static/{SITE_FOLDER}/{circuit_name}",
                "picture": picture_path,
                "query": address_query(settings, circuit["sliders"]),
            }
            pages_shown.add(page["path"])
            outcome["shown"] += 1

    manifest = None
    if entries:
        size = site_health.filled(said["site"]["size"], {"megabytes": _megabytes(parts["bytesToOpen"])})
        manifest = {"version": 1, "words": said["site"], "size": size, "engine": f"static/{ENGINE}/",
                    "licencePage": rules("licence", "page"), "pages": entries}
    _write_site_files(output_dir, manifest, files)
    outcome["counts"][ENGINE] = len(pages_shown)
    if outcome["circuits"]:
        printer(f"🔌 {outcome['shown']} of {outcome['circuits']} circuit"
                f"{'s' if outcome['circuits'] != 1 else ''} ready to open on the site.")
    for note in outcome["notes"]:
        printer(error_line(note, said, kind="note"))
    for problem in outcome["problems"]:
        printer(error_line(problem, said))
    return outcome
