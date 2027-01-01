#!/usr/bin/env python3
"""
3D models a student can turn, from a page's own embed or block (#691).

A teacher writes, on a page, the file as they would a picture:

    ![[phone-stand.stl]]

or, with more to say, the block the Obsidian add-on "3D Codeblocks" draws:

    ```3d
    file: phone-stand.stl
    title: Phone stand
    alt: A phone stand with a slot for the cable.
    colour: "#d35400"
    ```

Students get a card with a button that says the size; a press opens the model
in place, served by the class site itself (ruling 289: a built site loads
nothing from another website).

This module is the build's half, and does two things. First, in the BUILD's
copy of the pages only, each embed of a model becomes the block (with
pasted_frames.with_blocks_in_place, as a pasted GeoGebra frame does), so that
from there a model has one shape (modelFences.embeds). Then every ```3d block
on the pages students can see is read, its file found, looked into and handed
to the site's transformer (support/quartz/plugins/transformers/
plantoirModels.ts) in `quartz/plantoir-models/manifest.json`. The site's
loader (support/quartz/components/scripts/models.inline.ts) loads the viewer
only when a student presses.

**A file is looked into before a page promises it.** A binary STL whose first
word is "solid" is still read as binary; a GLB that names a file outside
itself, or is packed in a way the viewer has no reader for, is a Problem with
its page and line, never a button that fails in front of a class.

**Each model is published ONCE**, by the site's own emitter, as a GeoGebra
sketch's file is: the manifest records where it is in content/, and nothing is
copied here.

Every rule a case can pin is in contracts/shared-rules.json -> modelFences,
and scripts/test_models.py runs them. The reasons are in
documentation/05-build-pipeline.md -> "3D models: what the build does".
"""

import json
import re
import shutil
import struct
import urllib.parse
from pathlib import Path, PurePosixPath

import contracts
import figures
import geogebra
import markdown_code
import pasted_frames
import site_health
import toolchain_paths

LANGUAGE = "3d"
# The viewer's folder under VENDOR_DIR and under the site's quartz/static
# (page_features.GATED_ASSETS).
ENGINE = "three"
WORKSPACE = "plantoir-models"
# A GLB's own description is read, never past this many bytes.
LARGEST_JSON_BYTES = 64 * 1024 * 1024


def rules(*keys):
    return contracts.section("shared-rules", "modelFences", *keys)


def words() -> dict:
    return rules("words")


def _kind_of(name: str) -> str:
    """A file name's ending, in small letters, without the dot."""
    return PurePosixPath(name.replace("\\", "/")).suffix.lower().lstrip(".")


# ---- An embed becomes the block ------------------------------------------------

_WIKI_EMBED = re.compile(r"!\[\[([^\[\]|#\n]+)(?:#[^\[\]|\n]*)?((?:\|[^\[\]|\n]*)*)\]\]")
_MARKDOWN_EMBED = re.compile(r"!\[([^\[\]\n]*)\]\((?:<([^<>\n]+)>|([^()\s]+))\)")
_HEIGHT_PART = re.compile(r"^(?:[0-9]+[ \t]*x[ \t]*)?([0-9]{1,5})$")


def _block_body(name: str, parts: list) -> str:
    """What an embed says, as the block's lines: a number is the height, as
    the Obsidian add-on reads it, and any words are the description, as a
    picture's are (modelFences.embeds)."""
    lines = [f"file: {name}"]
    height = None
    said = []
    for part in parts:
        text = " ".join(part.split())
        number = _HEIGHT_PART.match(text)
        if number is not None:
            height = number.group(1)
        elif text:
            said.append(text)
    if said:
        lines.append(f"alt: {' '.join(said)}")
    if height is not None:
        lines.append(f"height: {height}")
    return "\n".join(lines)


def embeds_on_page(text: str) -> list:
    """The model embeds a page shows, in order, in the shape
    pasted_frames.with_blocks_in_place takes. One in code, in a %% note, in
    an HTML comment, in the page's settings or in a table's row is not one."""
    named = rules("embeds", "named")
    if not any("." + kind in text.lower() for kind in named):
        return []
    matches = []
    for match in _WIKI_EMBED.finditer(text):
        matches.append((match, match.group(1).strip(), match.group(2).split("|")))
    for match in _MARKDOWN_EMBED.finditer(text):
        address = match.group(2) or match.group(3)
        if "://" in address:
            continue
        name = urllib.parse.unquote(address.split("#")[0]).strip()
        matches.append((match, name, match.group(1).split("|")))
    matches.sort(key=lambda found: found[0].start())
    left_out = None
    found = []
    for match, name, parts in matches:
        if _kind_of(name) not in named:
            continue
        if left_out is None:
            left_out = pasted_frames.ranges_left_out(text)
        if any(start <= match.start() < end for start, end in left_out):
            continue
        line_start = text.rfind("\n", 0, match.start()) + 1
        if text[line_start:match.start()].lstrip(" \t>").startswith("|"):
            # A block cannot stand in a table: put there, it would end it.
            continue
        body = _block_body(name, parts)
        found.append({"start": match.start(), "end": match.end(),
                      "line": text.count("\n", 0, match.start()) + 1,
                      "language": LANGUAGE, "body": body, "key": figures.key_of(body)})
    return found


def with_embeds_as_blocks(text: str) -> tuple:
    """(the page with every model embed replaced by its block, how many)."""
    embeds = embeds_on_page(text)
    return pasted_frames.with_blocks_in_place(text, embeds), len(embeds)


def embeds_become_blocks_in_the_builds_copy(content_root, skip=None) -> int:
    """Every page of the build's copy (never the teacher's folder), outside
    any folder `skip(first part of its path)` leaves out."""
    root = Path(content_root)
    replaced = 0
    for page in sorted(root.rglob("*.md")):
        if skip is not None and skip(page.relative_to(root).parts[0]):
            continue
        try:
            text = page.read_text(encoding="utf-8")
        except (OSError, UnicodeDecodeError):
            continue
        changed, count = with_embeds_as_blocks(text)
        if count:
            page.write_text(changed, encoding="utf-8")
            replaced += count
    return replaced


# ---- Reading a block -------------------------------------------------------------

_COLOUR = re.compile(r"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")
_VIEW_NUMBERS = re.compile(r"^(-?[0-9]+(?:\.[0-9]+)?)[ \t]*,[ \t]*(-?[0-9]+(?:\.[0-9]+)?)[ \t]*,"
                           r"[ \t]*([0-9]+(?:\.[0-9]+)?)$")


def _file_name(value: str) -> str:
    """`file:`'s or `picture:`'s value; an Obsidian link's brackets, and the
    words after its |, are taken off."""
    text = value.strip()
    if text.startswith("!"):
        text = text[1:]
    if text.startswith("[[") and text.endswith("]]"):
        text = text[2:-2].split("|", 1)[0]
    return text.strip()


def view_of(value: str):
    """{"azimuth", "elevation", "distance"} for a view's name or its three
    numbers (modelFences.view), or None."""
    text = value.strip().lower()
    named = rules("view", "named")
    if text in named:
        return dict(named[text])
    match = _VIEW_NUMBERS.match(text)
    if match is None:
        return None
    azimuth, elevation, distance = (float(part) for part in match.groups())
    if not 0 <= azimuth < 360 or not -89 <= elevation <= 89 or distance <= 0:
        return None
    return {"azimuth": azimuth, "elevation": elevation, "distance": distance}


def read_block(body: str) -> dict:
    """
    One block's settings (modelFences.settings): {"settings": {...},
    "problems": [...], "notes": [...], "lines": {setting: its line}}, each
    problem and note {"reason", "blockLine", and "name" / "value" where they
    apply}. `blockLine` is the line within the block, from 1. A setting that
    cannot be read is a problem and is left out, so the model still opens
    with what that setting is when it is not written.
    """
    spec = rules("settings")
    settings = {}
    problems = []
    notes = []
    given_at = {}
    for number, line in enumerate(body.replace("\r\n", "\n").replace("\r", "\n").split("\n"), start=1):
        text = figures.js_trim(line)
        if not text or text == "---":
            continue
        found = geogebra._setting_of(text)
        if found is None:
            # A line on its own is the file, as the Obsidian add-on reads it.
            if "file" not in settings:
                settings["file"] = _file_name(text)
                given_at["file"] = number
            else:
                notes.append({"reason": "unknownSetting", "blockLine": number, "name": text})
            continue
        key, raw = found
        key = spec["alsoWritten"].get(key, key)
        if key not in spec["known"]:
            notes.append({"reason": "unknownSetting", "blockLine": number, "name": key})
            continue
        value = figures.js_trim(geogebra._unquoted(raw))
        problem = None
        if key in ("file", "picture"):
            value = _file_name(value)
        elif key == "height":
            match = geogebra._NUMBER.match(value)
            if match is None or int(match.group(1)) <= 0:
                problem = "numberExpected"
            else:
                value = int(match.group(1))
        elif key == "download":
            if value.lower() in geogebra._TRUE:
                value = True
            elif value.lower() in geogebra._FALSE:
                value = False
            else:
                problem = "trueOrFalseExpected"
        elif key == "view":
            view = view_of(value)
            if view is None:
                problem = "viewNotKnown"
            else:
                value = view
        elif key == "colour":
            if _COLOUR.match(value) is None:
                problem = "colourNotKnown"
        if problem is not None:
            problems.append({"reason": problem, "blockLine": number, "name": key, "value": value})
            continue
        if value == "":
            # A setting with nothing after it says nothing.
            continue
        settings[key] = value
        given_at[key] = number
    return {"settings": settings, "problems": problems, "notes": notes, "lines": given_at}


def models_on_page(text: str) -> list:
    """The ```3d blocks on one page, in order: [{"block" (from 1), "line"
    (the opening fence's line), "body", "key"}] (modelFences.fences)."""
    found = []
    for block in markdown_code.fenced_blocks_the_site_shows(text):
        if block["lang"] != LANGUAGE or block["nested"]:
            continue
        found.append({"block": len(found) + 1, "line": block["line"], "body": block["body"],
                      "key": figures.key_of(block["body"])})
    return found


# ---- The model's file --------------------------------------------------------------

class CourseFiles:
    """Finds the files a page's models name (modelFences.files). The course's
    list of files is made once, and only when a name is not in one of the
    three places geogebraFences.files looks."""

    def __init__(self, content_root):
        self.root = Path(content_root)
        self._places = None

    def find(self, value: str, page_path: str):
        """The file, as a path in the site's content, or None."""
        found = geogebra.find_file(value, page_path, self.root)
        if found is not None or "/" in value or "\\" in value:
            return found
        return self._anywhere(value)

    def _anywhere(self, name: str):
        """A bare name anywhere in the course, the nearest to the top first:
        the file Obsidian itself opens for it."""
        if self._places is None:
            places = []
            for path in self.root.rglob("*"):
                if path.suffix.lower() != ".md" and path.is_file():
                    place = path.relative_to(self.root).as_posix()
                    if geogebra.is_published(place):
                        places.append(place)
            places.sort(key=lambda place: (place.count("/"), place))
            self._places = places
        for place in self._places:
            if geogebra._same_name(place.rsplit("/", 1)[-1], name):
                return place
        return None


def _read_stl(data: bytes) -> dict:
    """
    An STL's kind and its triangles. The binary kind is known by its LENGTH
    (84 bytes, then 50 for each triangle), never by its first word: many
    programs begin a binary file with "solid", the text kind's own first word.
    """
    triangles = struct.unpack_from("<I", data, 80)[0] if len(data) >= 84 else 0
    exact = len(data) == 84 + 50 * triangles
    if exact and triangles > 0:
        return {"ok": True, "kind": "stl", "triangles": triangles}
    start = data[:5].lstrip(b"\xef\xbb\xbf") + data[5:4096]
    if start.lstrip()[:5] == b"solid" and b"endsolid" in data:
        # The text kind: `triangles` is None, which is how the viewer knows.
        if data.count(b"endfacet") == 0:
            return {"ok": False, "reason": "emptyModel"}
        return {"ok": True, "kind": "stl", "triangles": None}
    if exact:
        return {"ok": False, "reason": "emptyModel"}
    if triangles > 0 and len(data) > 84 + 50 * triangles:
        return {"ok": True, "kind": "stl", "triangles": triangles}
    return {"ok": False, "reason": "notAModel"}


def _outside(entries) -> bool:
    for entry in entries or []:
        if isinstance(entry, dict) and entry.get("uri") and not str(entry["uri"]).startswith("data:"):
            return True
    return False


def _read_glb(data: bytes) -> dict:
    """A GLB's own description, looked into for what the site cannot give it."""
    not_a_model = {"ok": False, "reason": "notAModel"}
    if len(data) < 20:
        return not_a_model
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    size, kind = struct.unpack_from("<I4s", data, 12)
    if magic != b"glTF" or version != 2 or length > len(data) or kind != b"JSON":
        return not_a_model
    if size > LARGEST_JSON_BYTES or 20 + size > len(data):
        return not_a_model
    try:
        said = json.loads(data[20:20 + size].decode("utf-8"))
    except (ValueError, RecursionError):
        return not_a_model
    if not isinstance(said, dict):
        return not_a_model
    for name in ("buffers", "images", "meshes", "extensionsUsed", "extensionsRequired"):
        if name in said and not isinstance(said[name], list):
            # Read as a list below, and a fault there would take every model
            # off the site (build_site._prepare_models).
            return not_a_model
    if _outside(said.get("buffers")) or _outside(said.get("images")):
        return {"ok": False, "reason": "pointsOutside"}
    packed = rules("files", "packedBy")
    used = said.get("extensionsUsed") or []
    required = said.get("extensionsRequired") or []
    for name in packed["used"]:
        if name in used or name in required:
            return {"ok": False, "reason": "packed"}
    for name in packed["required"]:
        if name in required:
            return {"ok": False, "reason": "packed"}
    if not said.get("meshes"):
        return {"ok": False, "reason": "emptyModel"}
    return {"ok": True, "kind": "glb", "triangles": None}


def read_model(path: Path) -> dict:
    """{"ok": True, "kind", "triangles", "bytes"}, or {"ok": False,
    "reason"} (modelFences.words.reasons)."""
    kind = _kind_of(path.name)
    if kind not in rules("files", "kinds"):
        return {"ok": False, "reason": "notAKind"}
    try:
        data = path.read_bytes()
    except OSError:
        return {"ok": False, "reason": "notAModel"}
    read = _read_stl(data) if kind == "stl" else _read_glb(data)
    if read["ok"]:
        read["bytes"] = len(data)
    return read


# ---- Which pages count -----------------------------------------------------------

def pages_students_see(content_root, is_hidden, place_of, source_of, skip=None) -> list:
    """The pages students can see whose text holds the block's word at all
    (geogebra.pages_students_see's rule, and why)."""
    return figures.pages_students_see(content_root, is_hidden, place_of, source_of,
                                      skip=skip, must_contain=LANGUAGE)


# ---- The words ---------------------------------------------------------------------

def problem_parts(problem: dict, said: dict) -> dict:
    """One problem in ruling 306's parts, filled: {"name", "place",
    "wentWrong", "likelyCause" (None when there is none), "whatToDo"}
    (modelFences.words)."""
    reasons = said["reasons"]
    chosen = reasons.get(problem.get("reason") or "") or reasons["nothingToShow"]
    values = {"file": problem.get("file") or "", "name": problem.get("name") or "",
              "value": problem.get("value") or "", "block": problem.get("block", 1)}
    place = said["placeNoLine"]
    if problem.get("line") is not None:
        values["line"] = problem["line"]
        place = said["place"]
    parts = {"place": site_health.filled(place, values)}
    for part in ("name", "wentWrong", "likelyCause", "whatToDo"):
        parts[part] = None if chosen[part] is None else site_health.filled(chosen[part], values)
    return parts


def reason_sentence(problem: dict, said: dict) -> str:
    """The parts as the one run of today's cell and of the build's own line
    (modelFences.words.composed)."""
    note = said["notes"].get(problem.get("reason") or "")
    if note is not None:
        return site_health.filled(note, {"name": problem.get("name") or ""})
    parts = problem_parts(problem, said)
    sentences = []
    for part in ("wentWrong", "likelyCause", "whatToDo"):
        if parts[part] is not None:
            sentences.append(parts[part])
    return " ".join(sentences)


def error_line(problem: dict, said: dict, kind="error") -> str:
    """`plantoir: error: Unit 4/Printing.md: model 1, line 8: ...`."""
    where = problem_parts(problem, said)["place"]
    return f"plantoir: {kind}: {problem['page']}.md: {where}: {reason_sentence(problem, said)}"


def health_finding_facts(outcome: dict) -> list:
    """The `model_problems` fact for site_health: one entry a model."""
    return list(outcome.get("problems") or [])


# ---- The whole pass ---------------------------------------------------------------

def _located(model: dict, problem: dict) -> dict:
    """A problem with its page, model and line in the teacher's file: the
    setting's own line when there is one, the opening fence's otherwise. An
    embed has one line, its own."""
    line = model.get("embedLine")
    if model.get("fileLine") is not None:
        line = model["fileLine"]
        if problem.get("blockLine") is not None:
            line += problem["blockLine"]
    located = {"page": model["place"], "block": model["block"], "key": model["key"], "line": line,
               "blockLine": problem.get("blockLine"), "reason": problem["reason"]}
    for name in ("file", "name", "value"):
        if problem.get(name) is not None:
            located[name] = problem[name]
    return located


def viewer_present(vendor_dir=None) -> bool:
    vendor = Path(vendor_dir) if vendor_dir is not None else toolchain_paths.VENDOR_DIR
    return (vendor / ENGINE / "three.module.js").is_file()


def _entry_for(model: dict, page: dict, read: dict, files: CourseFiles, reads: dict, said: dict):
    """(the manifest's entry for one model or None, its problems)."""
    settings = read["settings"]
    lines = read["lines"]
    name = settings.get("file")
    if not name:
        return None, [{"reason": "nothingToShow", "blockLine": None}]
    where = {"file": name, "blockLine": lines.get("file")}
    if _kind_of(name) not in rules("files", "kinds"):
        # Said before the file is looked for: a kind the site cannot show is
        # not put right by moving the file.
        return None, [dict(where, reason="notAKind")]
    found = files.find(name, page["path"])
    if found is None:
        return None, [dict(where, reason="fileNotFound")]
    if found not in reads:
        reads[found] = read_model(files.root / found)
    looked = reads[found]
    if not looked["ok"]:
        return None, [dict(where, reason=looked["reason"])]

    problems = list(read["problems"])
    picture = None
    if settings.get("picture"):
        asked = {"file": settings["picture"], "blockLine": lines.get("picture")}
        if _kind_of(settings["picture"]) not in rules("files", "pictureKinds"):
            problems.append(dict(asked, reason="pictureNotAPicture"))
        else:
            picture = files.find(settings["picture"], page["path"])
            if picture is None:
                problems.append(dict(asked, reason="pictureNotFound"))
    defaults = rules("settings", "defaults")
    first_load = int(rules("viewer", "firstLoadBytes", "gzipped"))
    shown_name = PurePosixPath(found).stem
    entry = {
        "ok": True,
        "title": settings.get("title"),
        # The words under the title and on paper; without any, the
        # file's name without its ending (ruling 349.8).
        "alt": settings.get("alt") or (None if settings.get("title") else shown_name),
        "kind": looked["kind"],
        "triangles": looked["triangles"],
        "height": settings.get("height", defaults["height"]),
        "view": settings.get("view") or view_of(defaults["view"]),
        "colour": settings.get("colour", defaults["colour"]),
        "colourAsked": "colour" in settings,
        "download": bool(settings.get("download", False)),
        "model": found,
        "picture": picture,
        "size": site_health.filled(said["site"]["modelSize"],
                                   {"megabytes": geogebra._megabytes(looked["bytes"] + first_load)}),
    }
    return entry, problems


def _write_manifest(output_dir, manifest) -> None:
    """quartz/plantoir-models/manifest.json, or nothing at all when there is
    no model to show, so the transformer leaves every page as it was."""
    workspace = Path(output_dir) / "quartz" / WORKSPACE
    if manifest is None:
        shutil.rmtree(workspace, ignore_errors=True)
        return
    geogebra._write_if_changed(
        workspace / "manifest.json",
        (json.dumps(manifest, ensure_ascii=False, sort_keys=True, indent=1) + "\n").encode("utf-8"))


def prepare(pages: list, output_dir, content_root, vendor_dir=None, printer=print) -> dict:
    """
    Every ```3d block on the pages students can see (figures.
    pages_students_see's shape), read, its file found and looked into, and
    handed to the site. Answers {"counts": {"three": pages with a model that
    can be shown}, "problems": [...], "notes": [...], "models": n, "shown": n}.
    At most one problem a model: what stops it being shown before what does not.
    """
    said = words()
    viewer_ready = viewer_present(vendor_dir)
    outcome = {"counts": {ENGINE: 0}, "problems": [], "notes": [], "models": 0, "shown": 0}
    files = CourseFiles(content_root)
    reads = {}
    entries = {}
    pages_shown = set()
    for page in pages:
        models = models_on_page(page["text"])
        if not models:
            continue
        source = page.get("source") or ""
        in_the_source = models_on_page(source)
        embed_lines = {}
        for embed in embeds_on_page(source):
            embed_lines.setdefault(embed["key"], embed["line"])
        for model in models:
            outcome["models"] += 1
            model["place"] = page["place"]
            model["fileLine"] = geogebra._file_line_of(model, in_the_source)
            if model["fileLine"] is None:
                model["embedLine"] = embed_lines.get(model["key"])
            read = read_block(model["body"])
            for note in read["notes"]:
                outcome["notes"].append(_located(model, note))
            if viewer_ready:
                entry, problems = _entry_for(model, page, read, files, reads, said)
            else:
                entry, problems = None, [{"reason": "viewerMissing", "blockLine": None}]
            if problems:
                outcome["problems"].append(_located(model, problems[0]))
            if entry is None:
                continue
            entries.setdefault(geogebra.page_key(page["path"]), {})[model["key"]] = entry
            pages_shown.add(page["path"])
            outcome["shown"] += 1

    manifest = None
    if entries:
        manifest = {"version": 1, "words": said["site"], "steps": rules("view", "steps"), "pages": entries}
    _write_manifest(output_dir, manifest)
    outcome["counts"][ENGINE] = len(pages_shown)
    if outcome["models"]:
        printer(f"🧊 {outcome['shown']} of {outcome['models']} 3D model"
                f"{'s' if outcome['models'] != 1 else ''} ready to open on the site.")
    for note in outcome["notes"]:
        printer(error_line(note, said, kind="note"))
    for problem in outcome["problems"]:
        printer(error_line(problem, said))
    return outcome
