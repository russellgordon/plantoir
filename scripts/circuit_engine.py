#!/usr/bin/env python3
"""
The circuit simulator a class website carries (#487): the ONE recipe that
turns CircuitJS1's own source into the files a site serves.

    python3 circuit_engine.py adapt <circuitjs1.tar.gz> <out folder> <support/circuits> <node_modules>
    python3 circuit_engine.py version     # the pinned commit, which the
                                          # Dockerfile checks against its own
    python3 circuit_engine.py spare-copy <the author's file> <new file> <support/circuits>
                                          # the copy of the source Plantoir hands on

Run by the Dockerfile into /opt/vendor/circuitjs, and by Windows'
fetch-runtime.ps1 into runtime\\vendor\\circuitjs. Standard library only,
plus the bundler Quartz's own node_modules already holds (esbuild), so
nothing is downloaded but the source itself.

What it does, and refuses, following GeoGebra's recipe (geogebra_engine.py):

1. checks the source's SHA-256 against TARBALL_SHA256 (the author's file) and
   COPY_SHA256 (Plantoir's own copy of it, without the icon font: ruling
   315.1), both in contracts/toolchain.json -> pins -> circuitjs, which
   test_circuit_engine.py holds to these; and refuses any other file. The
   simulator made from either is the same, byte for byte;
2. keeps what the simulator is made from (`ts/`, `war/lz-string.min.js`, the
   licence and the read-me), and leaves out what a website never uses (LEFT_OUT);
3. makes the exact changes in CHANGES, each of which must match EXACTLY ONCE:
   none or two means the author changed the file and the reason for the change
   no longer holds, so the step refuses rather than guessing;
4. puts a dated notice at the top of every file it changed, as the licence
   asks (GPL 2, section 2a), and a README.txt saying what was changed and why;
5. builds the program (support/circuits/build-engine.mjs);
6. puts the changed source, whole, beside it as `source.zip`, with the
   licence: a site that carries the program carries its source at the same
   place, which is what the licence asks of whoever hands it on (section 3);
7. writes `parts.json`, the parts this copy knows, which circuits.py reads to
   say that a file uses a part this simulator does not have;
8. writes everything into a temporary folder beside <out> and renames it into
   place only when every step has succeeded, so a refusal writes nothing.

WHY IT IS CHANGED AT ALL (read in the source, 2026-12-28): the simulator's own
page loads a file from dropbox.com every time it opens, and a class website
loads nothing from another website (ruling 289); its program installs a helper
that stays in the reader's browser and answers for the site from then on; and
its icon font holds four icons from Flaticon, which may not be ours to pass on.
REJECTED: the author's own build (Vite, some 90 packages more, for the same
bundler underneath); his published copy (war/circuitjs1 is the older Java
program, and holds no source beside it); a build with no changes and a policy
that refuses Dropbox (the page still asks, and says so in the console).
documentation/02-docker-image.md -> "/opt/vendor/circuitjs" has the numbers.
"""

from __future__ import annotations

import gzip
import hashlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import zipfile
from pathlib import Path, PurePosixPath

VERSION = "602b43ac2c3b17ca7afcd6a2649ead84bec6054f"
NAME = "5.0.6ts"
TARBALL_SHA256 = "95e78ab10cf8fa1401983dd11cab4bd3038c239627c9eff2573360a369062400"
CHANGED_ON = "2026-12-28"

# What plantoir.app and Plantoir's page on GitHub hand on (ruling 315.1): the
# author's file less this folder, whose Flaticon icons may not be ours to pass on.
COPY_SHA256 = "88e53de4bb4e257c456e10959600e1de4641ab9d6051ac3872630306a92e3ab0"
ICON_FONT = "ts/public/circuitjs/font/"
COPY_NOTICE = "ICON-FONT-LEFT-OUT.txt"
COPY_NOTICE_FROM = "spare-copy.txt"

MAX_FILE_BYTES = 4 * 1024 * 1024
MAX_TOTAL_BYTES = 40 * 1024 * 1024

# What of the source is kept: everything the program is built from.
KEPT_FOLDERS = ("ts/",)
KEPT_FILES = ("COPYING.txt", "README.md", "INTERNALS.md", "war/lz-string.min.js")

# Left out of ts/: the author's own tests, the pages that show how to embed
# the simulator, the helper that stays in the browser, Dropbox, links to the
# author's address shortener, and the icon font.
LEFT_OUT_FOLDERS = ("ts/ui-tests/", "ts/public/circuitjs/")
LEFT_OUT = ("ts/iframe.html", "ts/jsinterface.html", "ts/service-worker.template.js",
            "ts/ImportFromDropboxDialog.ts", "ts/ExportAsUrlDialog.ts", "ts/TestManager.ts")

# (file, what it is for, from, to, put instead). `to` of None: `from` is
# replaced. Otherwise everything from `from` up to, not including, `to` is.
CHANGES = (
    ("ts/main.ts", "no Dropbox", 'import "./ImportFromDropboxDialog";\n', None, ""),
    ("ts/main.ts", "no link to share", 'import "./ExportAsUrlDialog";\n', None, ""),
    ("ts/main.ts", "nothing installed in the reader's browser, and none of the author's own tests",
     "// Registered only in production builds", "const app = new CirSim();", ""),
    ("ts/main.ts", "none of the author's own tests",
     "// the UI tests (ui-tests/) reach into the app through this\n", "// load circuit\n", ""),
    ("ts/UIManager.ts", "nothing asked for in the empty frame below the sliders, which showed the author's own page",
     "        this.iFrame.src = 'iframe.html';\n", None, "        this.iFrame.style.border = '0';\n"),
    ("ts/CirSim.ts", "no circuit fetched from an address in the page's own address",
     "                (window as any).ImportFromDropboxDialog?.setSim(this);\n",
     "            } else {\n                this.loader.readCircuit(\"\");\n                if", ""),
    ("ts/Menus.ts", "no Dropbox in the File menu",
     "        fileMenu.addMenuItem(this.importFromDropboxItem,\n", "\n        if (this.isElectron()) {\n            fileMenu", ""),
    ("ts/Menus.ts", "no link to share in the File menu",
     "        fileMenu.addMenuItem(this.exportAsUrlItem,\n", "        fileMenu.addMenuItem(this.exportAsTextItem,\n", ""),
    # A circuit's file names the parts it brings with it, and anybody may have
    # made the file: a name written as HTML ran in the course's own page.
    ("ts/Menus.ts", "a part's name from a circuit's file is shown as text, never read as HTML",
     '<span class="itemLabel">${Locale.LS(label)}</span>', None,
     '<span class="itemLabel">${Locale.LS(label).replace(/&/g, "&amp;").replace(/</g, "&lt;")}</span>'),
    ("ts/EditInfo.ts", "no links to the simulator's help pages, which are not carried",
     'return `<a href="${file}" target="_blank">${text}</a>`;', None, "return text;"),
    ("ts/CommandPaletteRegistry.ts", "no Dropbox in the search of commands",
     '        CommandPaletteRegistry.add("file:importfromdropbox", "Import From Dropbox...", "File", '
     '"import dropbox", "file", "importfromdropbox");\n', None, ""),
    ("ts/CommandPaletteRegistry.ts", "no link to share in the search of commands",
     '        CommandPaletteRegistry.add("file:exportasurl", "Export As Link...", "File", '
     '"export url link share", "file", "exportasurl");\n', None, ""),
    ("ts/CommandManager.ts", "no Dropbox, and no link to share",
     '        if (item == "importfromdropbox")\n', '        if (item == "exportaslocalfile") {\n', ""),
    ("ts/CommandManager.ts", "no link to share",
     "    doExportAsUrl(): void {\n", "    doExportAsText(): void {\n", ""),
    ("ts/CommandManager.ts", "a circuit a page locks cannot be unlocked by searching the commands",
     '        if (item == "search" || item == "commandpalette") {\n', None,
     '        if ((item == "search" || item == "commandpalette") &&\n'
     "                !(this.app.ui?.hideMenu && this.app.ui?.isReadOnly())) {\n"),
    ("ts/CommandManager.ts", "KiCad's symbols are fetched only when they are asked for",
     '        const { exportKicadProject } = await import("./KicadExporter");\n', None,
     '        const { exportKicadProject, useSymbols } = await import("./KicadExporter");\n'
     '        useSymbols((await import("./KicadSymbols")).KICAD_SYMBOLS);\n'),
    ("ts/KicadExporter.ts", "KiCad's symbols are fetched only when they are asked for",
     'import { KICAD_SYMBOLS, type KicadSymbol } from "./KicadSymbols";\n', None,
     'import type { KicadSymbol } from "./KicadSymbols";\n'),
    ("ts/KicadExporter.ts", "KiCad's symbols are fetched only when they are asked for",
     'import type { SevenSegElm } from "./SevenSegElm";\n', None,
     'import type { SevenSegElm } from "./SevenSegElm";\n'
     "\nlet KICAD_SYMBOLS: Record<string, KicadSymbol> = {};\n"
     "export function useSymbols(symbols: Record<string, KicadSymbol>): void {\n"
     "    KICAD_SYMBOLS = symbols;\n"
     "}\n\n"),
    ("ts/circuitjs/about.html", "the icons' own licence",
     'href="font/webfontlicense.html"', None, 'href="icons-licence.txt"'),
)

# Text that must be in no file a site serves: what the changes took out.
NEVER_SERVED = ("dropbox.com", "serviceWorker", "shortrelay")

# What Plantoir adds to the source, from support/circuits, and where it goes.
OWN_PAGE = "index.html"
OWN_FILES = (OWN_PAGE, "start.js", "licence.html", "icons.css", "icons-licence.txt")
RECIPE_FILES = ("build-engine.mjs",)

# Tags and lines of a circuit file that are not parts (CircuitXMLDeserializer.ts
# readElements, CircuitLoader.ts readCircuitText at this commit).
NOT_PARTS_XML = ("o", "dm", "rlm", "tm", "mm", "clm", "plm", "ccm", "h", "adj", "test", "switchevent", "scopedata")
NOT_PARTS_TEXT = ("o", "h", "$", "&", "!", "%", "?", "B", ".", "34", "32", "38")


class Refusal(Exception):
    """The source is not what was measured; nothing is written."""


def sha256_of(path: Path) -> str:
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def is_kept(relative: str) -> bool:
    if relative in KEPT_FILES:
        return True
    if not relative.startswith(KEPT_FOLDERS) or relative.startswith(LEFT_OUT_FOLDERS):
        return False
    return relative not in LEFT_OUT and not relative.endswith(".test.ts")


def source_files(tarball: Path) -> dict:
    """What is kept of the source, by its path under the source's own folder."""
    files = {}
    total = 0
    with tarfile.open(tarball, "r:gz") as bundle:
        for member in bundle:
            pure = PurePosixPath(member.name)
            if pure.is_absolute() or ".." in pure.parts or "\\" in member.name or ":" in member.name:
                raise Refusal(f"the source names a file outside its own folder: {member.name}")
            relative = "/".join(pure.parts[1:])
            if not member.isfile() or not is_kept(relative):
                continue
            if member.size > MAX_FILE_BYTES:
                raise Refusal(f"{relative} is {member.size} bytes, more than any measured file.")
            total += member.size
            if total > MAX_TOTAL_BYTES:
                raise Refusal("the source unpacks to more than what was measured.")
            files[relative] = bundle.extractfile(member).read()
    return files


def spare_copy(source, copy, support_dir, expected_source: str = TARBALL_SHA256,
               expected_copy: str | None = COPY_SHA256) -> dict:
    """
    Write Plantoir's copy of the source at `copy`: every file of the author's
    but the icon font, and a note that says so. The same bytes each time, and
    no file at all when they are not the pinned ones. Answers {"sha256",
    "bytes", "leftOut"}.
    """
    source, copy = Path(source), Path(copy)
    actual = sha256_of(source)
    if actual != expected_source:
        raise Refusal(f"{source.name} has SHA-256 {actual}, not the pinned {expected_source}.")
    notice = (Path(support_dir) / COPY_NOTICE_FROM).read_bytes().replace(b"\r\n", b"\n")
    held = io.BytesIO()
    left_out = 0
    # No date and no name in the outer file, so that two runs give one file.
    with tarfile.open(source, "r:gz") as before, \
            gzip.GzipFile(filename="", fileobj=held, mode="wb", compresslevel=9, mtime=0) as squeezed, \
            tarfile.open(fileobj=squeezed, mode="w", format=tarfile.GNU_FORMAT) as after:
        folder = ""
        written = 0
        for member in before:
            parts = PurePosixPath(member.name).parts
            folder = parts[0]
            written = member.mtime
            if ("/".join(parts[1:]) + "/").startswith(ICON_FONT):
                left_out += member.isfile()
                continue
            member.pax_headers = {}
            after.addfile(member, before.extractfile(member) if member.isfile() else None)
        note = tarfile.TarInfo(f"{folder}/{COPY_NOTICE}")
        note.size = len(notice)
        note.mtime = written
        after.addfile(note, io.BytesIO(notice))
    if not left_out:
        raise Refusal(f"{source.name} has no {ICON_FONT} to leave out.")
    made = held.getvalue()
    digest = hashlib.sha256(made).hexdigest()
    if expected_copy is not None and digest != expected_copy:
        raise Refusal(f"the copy made here has SHA-256 {digest}, not the pinned {expected_copy}.")
    copy.write_bytes(made)
    return {"sha256": digest, "bytes": len(made), "leftOut": left_out}


def notice_for(file: str, purposes: list) -> str:
    said = f"Changed for Plantoir on {CHANGED_ON}: " + "; ".join(purposes) + ". README.txt says why."
    if file.endswith(".html"):
        return f"<!-- {said} -->\n"
    return f"// {said}\n"


def apply_changes(files: dict) -> dict:
    """`files` with every change made and every changed file marked."""
    changed = dict(files)
    purposes: dict = {}
    for file, purpose, start, end, put in CHANGES:
        if file not in changed:
            raise Refusal(f"the source has no {file}, so '{purpose}' could not be done.")
        text = changed[file].decode("utf-8") if isinstance(changed[file], bytes) else changed[file]
        found = text.count(start)
        if found != 1:
            raise Refusal(f"'{purpose}' expects its text once in {file}, and found it {found} times.")
        at = text.index(start)
        until = at + len(start)
        if end is not None:
            until = text.find(end, until)
            if until < 0:
                raise Refusal(f"'{purpose}' did not find where it ends in {file}.")
        changed[file] = text[:at] + put + text[until:]
        said = purposes.setdefault(file, [])
        if purpose not in said:
            said.append(purpose)
    for file, said in purposes.items():
        changed[file] = (notice_for(file, said) + changed[file]).encode("utf-8")
    return changed


_LAZY = re.compile(r'dumpType:\s*(\d+),\s*xmlDumpType:\s*"([^"]*)"')
_NUMBER = re.compile(r"getDumpType\(\):\s*number\s*\{\s*return\s+(?:(\d+)|'(.)'\.charCodeAt\(0\));")
_TAG = re.compile(r'getXmlDumpType\(\):\s*string\s*\{\s*return\s+"([^"]+)";')
_EAGER = re.compile(r'registerClass\("(\w+)"')
_CLASS = re.compile(r"^export (?:abstract )?class (\w+)", re.MULTILINE)


def _classes(files: dict) -> dict:
    """The text of each class in the simulator's part files, by its name (one file can hold several)."""
    held = {}
    for file, data in files.items():
        if not re.fullmatch(r"ts/\w+Elms?\.ts", file):
            continue
        text = data.decode("utf-8")
        starts = list(_CLASS.finditer(text))
        for index, start in enumerate(starts):
            end = starts[index + 1].start() if index + 1 < len(starts) else len(text)
            held[start.group(1)] = text[start.start():end]
    return held


def parts_known(files: dict) -> dict:
    """
    Every part this copy of the simulator knows, as a circuit file names it:
    the tag of a file saved now, and the letter or number that begins a line
    of an older one. Read from the simulator's own list
    (registerElements.ts) and, for the parts it always loads, from each
    part's own file.
    """
    listed = files["ts/registerElements.ts"].decode("utf-8")
    numbers = {403, ord("n")}  # the scope, and CirSim.ts createCe's noise source of old files
    tags = {"Scope"}
    for number, tag in _LAZY.findall(listed):
        numbers.add(int(number))
        if tag:
            tags.add(tag)
    classes = _classes(files)
    for name in _EAGER.findall(listed):
        text = classes.get(name, "")
        number = _NUMBER.search(text)
        code = 0
        if number:
            code = int(number.group(1)) if number.group(1) else ord(number.group(2))
            numbers.add(code)
        tag = _TAG.search(text)
        if tag:
            tags.add(tag.group(1))
        elif name.endswith("GateElm"):
            tags.add(name.replace("GateElm", ""))  # GateElm.ts getXmlDumpType
        elif 64 < code < 127:
            tags.add(chr(code))
        else:
            tags.add(name.replace("Elm", ""))
    numbers.discard(0)
    lines = set()
    for number in numbers:
        lines.add(str(number))
        if 64 < number < 127:
            lines.add(chr(number))
    return {
        "version": VERSION,
        "tags": sorted(tags | set(NOT_PARTS_XML)),
        "lines": sorted(lines | set(NOT_PARTS_TEXT)),
    }


def readme_text() -> str:
    lines = [
        "CircuitJS1, a circuit simulator",
        "",
        f"Version {NAME}, commit {VERSION}",
        "https://github.com/pfalstad/circuitjs1",
        "Original by Paul Falstad. JavaScript conversion by Iain Sharp.",
        "about.html names everyone else who worked on it.",
        "",
        "Free software under the GNU General Public License, version 2 or, at your",
        "option, any later version. It comes with NO WARRANTY. COPYING.txt is the",
        "licence.",
        "",
        "THE SOURCE of the very program in this folder, with everything that builds",
        "it, is source.zip in this folder.",
        "",
        "Pages of this website show the simulator in a frame, as a separate program.",
        "",
        f"CHANGED FOR PLANTOIR on {CHANGED_ON} (https://plantoir.app). Each changed file",
        "says so in its first line. What was changed:",
        "",
    ]
    for file, purpose, _start, _end, _put in CHANGES:
        lines.append(f"- {file}: {purpose}")
    lines += [
        "- ts/circuitjs.html: replaced by index.html, which loads nothing from another",
        "  website, and start.js, which takes the circuit from the page that shows it",
        "- licence.html: added",
        "- the icon font: left out, four of its icons being Flaticon's, and replaced by",
        "  icons.css (icons-licence.txt)",
        "",
        "Left out of the source, because this program is not made from them: the",
        "author's tests, his pages about embedding, the helper that stays in a",
        "browser, and the dialogs of the commands taken out.",
        "",
        "TO BUILD IT from source.zip, with Node and esbuild installed in a folder:",
        "  node plantoir/build-engine.mjs <ts, whole path> <out, whole path> <node_modules, whole path>",
        "and copy ts/style.css, ts/public/*, ts/circuitjs/about.html and the files in",
        "plantoir/ beside the two files it writes.",
        "",
        "kicad-symbols.js: symbols from the KiCad libraries, CC-BY-SA 4.0 with an",
        "exception for designs that use them. https://www.kicad.org/libraries/license/",
        "canvas2svg: Copyright (c) 2014 Gliffy Inc., MIT. LZString (c) 2013 pieroxy, MIT.",
        "",
    ]
    return "\n".join(lines)


def source_zip(files: dict) -> bytes:
    """The changed source as one file, the same bytes for the same files."""
    held = io.BytesIO()
    with zipfile.ZipFile(held, "w", zipfile.ZIP_DEFLATED) as bundle:
        for name in sorted(files):
            entry = zipfile.ZipInfo("circuitjs1/" + name, date_time=(2026, 12, 28, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_DEFLATED
            entry.create_system = 3
            entry.external_attr = 0o644 << 16
            bundle.writestr(entry, files[name])
    return held.getvalue()


def size_to_open(folder: Path) -> int:
    """How much a browser fetches to open a circuit, compressed as a web host sends it."""
    total = 0
    for name in ("index.html", "start.js", "circuitjs.js", "style.css", "icons.css",
                 "setuplist.txt", "locale/locale_en.txt"):
        path = folder.joinpath(*name.split("/"))
        if path.is_file():
            total += len(gzip.compress(path.read_bytes(), 6))
    return total


def run_bundler(recipe: Path, source: Path, out: Path, modules: Path) -> None:
    outcome = subprocess.run(["node", str(recipe), str(source), str(out), str(modules)],
                             capture_output=True, text=True, encoding="utf-8", errors="replace")
    if outcome.returncode != 0:
        raise Refusal("the program could not be built: " + (outcome.stderr or outcome.stdout).strip()[-2000:])


def adapt(tarball, out_dir, support_dir, modules, expected_sha256: str | None = None, build=run_bundler) -> dict:
    """
    Make the site's copy of the simulator at `out_dir`. Answers {"files",
    "bytes", "toOpen"}. Raises Refusal, and writes nothing, when the source or
    a change is not what was measured.
    """
    tarball, out_dir, support_dir = Path(tarball), Path(out_dir), Path(support_dir).resolve()
    actual = sha256_of(tarball)
    expected = (TARBALL_SHA256, COPY_SHA256) if expected_sha256 is None else (expected_sha256,)
    if actual not in expected:
        raise Refusal(f"{tarball.name} has SHA-256 {actual}, not the pinned {' or '.join(expected)}.")
    files = apply_changes(source_files(tarball))
    files.pop("ts/circuitjs.html", None)
    for name in OWN_FILES + RECIPE_FILES:
        path = support_dir / name
        if not path.is_file():
            raise Refusal(f"{name} is missing from {support_dir.name}.")
        # Line endings as the repository keeps them, whatever Windows checked out.
        files["plantoir/" + name] = path.read_bytes().replace(b"\r\n", b"\n")
    readme = readme_text().encode("utf-8")
    files["README-PLANTOIR.txt"] = readme
    parts = parts_known(files)

    out_dir.parent.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix=".circuitjs-work-", dir=str(out_dir.parent))).resolve()
    staging = Path(tempfile.mkdtemp(prefix=".circuitjs-staging-", dir=str(out_dir.parent))).resolve()
    try:
        for name, data in files.items():
            path = work.joinpath(*name.split("/"))
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        build(work / "plantoir" / "build-engine.mjs", work / "ts", staging, Path(modules).resolve())

        served = {"README.txt": readme, "COPYING.txt": files["COPYING.txt"],
                  "style.css": files["ts/style.css"], "about.html": files["ts/circuitjs/about.html"],
                  "source.zip": source_zip(files)}
        for name in OWN_FILES:
            served[name] = files["plantoir/" + name]
        for name, data in files.items():
            if name.startswith("ts/public/"):
                served[name[len("ts/public/"):]] = data
        for name, data in served.items():
            path = staging.joinpath(*name.split("/"))
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        if not (staging / "circuitjs.js").is_file():
            raise Refusal("the program was not built.")
        for path in staging.rglob("*"):
            if path.suffix in (".js", ".html", ".css"):
                text = path.read_text(encoding="utf-8")
                for never in NEVER_SERVED:
                    if never in text:
                        raise Refusal(f"{path.name} still names {never}.")
        to_open = size_to_open(staging)
        parts["bytesToOpen"] = to_open
        (staging / "parts.json").write_text(json.dumps(parts, ensure_ascii=False, indent=1) + "\n",
                                            encoding="utf-8", newline="\n")
        count = 0
        total = 0
        for path in staging.rglob("*"):
            if path.is_file():
                count += 1
                total += path.stat().st_size

        # mkdtemp makes the folder 0700, and the rename keeps that (geogebra_engine.py).
        os.chmod(staging, 0o755)
        previous = None
        if out_dir.exists():
            previous = out_dir.with_name(out_dir.name + ".previous")
            if previous.exists():
                shutil.rmtree(previous)
            os.replace(out_dir, previous)
        os.replace(staging, out_dir)
        if previous is not None:
            shutil.rmtree(previous, ignore_errors=True)
        return {"files": count, "bytes": total, "toOpen": to_open}
    finally:
        shutil.rmtree(work, ignore_errors=True)
        if staging.exists():
            shutil.rmtree(staging, ignore_errors=True)


def main(argv) -> int:
    if len(argv) == 2 and argv[1] == "version":
        print(VERSION)
        return 0
    if len(argv) == 5 and argv[1] == "spare-copy":
        try:
            made = spare_copy(argv[2], argv[3], argv[4])
        except Refusal as refusal:
            print(f"The copy was not made: {refusal}", file=sys.stderr)
            return 1
        print(f"{argv[3]}: {made['bytes']} bytes, SHA-256 {made['sha256']}, "
              f"{made['leftOut']} files of the icon font left out.")
        return 0
    if len(argv) != 6 or argv[1] != "adapt":
        print("Usage: circuit_engine.py adapt <circuitjs1.tar.gz> <out folder> <support/circuits> <node_modules>",
              file=sys.stderr)
        return 2
    try:
        outcome = adapt(argv[2], argv[3], argv[4], argv[5])
    except Refusal as refusal:
        print(f"The circuit simulator was not set up: {refusal}", file=sys.stderr)
        return 1
    print(f"CircuitJS1 {NAME}: {outcome['files']} files, {outcome['bytes']:,} bytes "
          f"({outcome['toOpen']:,} compressed to open a circuit).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
