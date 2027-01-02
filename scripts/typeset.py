#!/usr/bin/env python3
"""
Turns one `.tex` file into a PDF, or one page of a PDF into a picture, with
what the website builder carries and nothing else (#1254).

    python3 typeset.py pdf <folder> <file> [--shown-folder <folder>]
    python3 typeset.py picture <folder> <file> <page>

<folder> is the course's folder for materials and is only READ: the PDF, or
the PNG, comes out on standard output, and the launcher puts it where it
belongs. What happened is said on standard error, in words for the assistant
that asked, each line beginning PLANTOIR_MATERIALS:. The words are
`contracts/assist-cases.json` -> outsideAssistantTools.materials.says.

Exit 0: made. 1: not made, and why was said. 4: the file is not in the folder
as this program sees it (the launcher knows whether it is on the computer).

Typesetting never reaches the network: Tectonic is told to use only the files
it already has (`--only-cached`), and on a Mac the program runs with no
network at all.

On a Mac this runs in a container of its own, started by setup.sh. On a PC
there is no container: plantoir-mcp.exe runs it on Plantoir's own Python, with
the same programs in Plantoir's runtime folder (AssistMaterialsProgram.cs).
"""
import argparse
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

# The Python a PC has in its runtime folder does not look beside the script.
sys.path.insert(0, str(Path(__file__).resolve().parent))
import contracts  # noqa: E402
import toolchain_paths  # noqa: E402
import typesetting_files  # noqa: E402

ON_A_PC = os.name == "nt"
# /opt/vendor in the website builder, runtime\vendor on a PC.
CARRIED = toolchain_paths.VENDOR_DIR / "typesetting"
POPPLER = toolchain_paths.VENDOR_DIR / "poppler" / "bin"
# A page that never ends (a loop in a macro) is stopped here.
SECONDS_AT_MOST = 300
WARNINGS_AT_MOST = 20
PICTURE_DOTS_PER_INCH = 110
# Poppler is quick; a PDF it cannot finish with in this time is a broken one.
POPPLER_SECONDS = 60

# What TeX calls a page that came on standard input.
JOB = "texput"

# What Tectonic says when it stops for a reason it gives on another line.
SAYS_NOTHING = ("something bad happened inside", "had an unrecoverable error", "halted on potentially-recoverable error")


def words() -> dict:
    return contracts.load("assist-cases.json")["outsideAssistantTools"]["materials"]["says"]


def say(text: str) -> None:
    for line in text.splitlines():
        print(f"PLANTOIR_MATERIALS: {line}", file=sys.stderr)


def poppler(program: str) -> str:
    """One of Poppler's programs: in the website builder Debian's own, found
    by its name; on a PC the one Plantoir carries, and never another that
    happens to be on the computer."""
    return str(POPPLER / f"{program}.exe") if ON_A_PC else program


def file_in(folder: Path, name: str, ending: str):
    """The file, when it is in `folder` (or a folder inside it) and has the
    right ending; None otherwise."""
    place = folder / name
    inside = folder.resolve() in place.resolve().parents
    if inside and place.suffix.lower() == ending and place.is_file():
        return place
    return None


def what_went_wrong(said: str) -> str:
    """The one line of Tectonic's that says what stopped it."""
    cause = ""
    last = ""
    for line in said.splitlines():
        if line.startswith("error: "):
            last = line[len("error: "):].strip()
            if not any(empty in last for empty in SAYS_NOTHING):
                return last
        elif line.startswith("caused by: ") and not cause:
            cause = line[len("caused by: "):].strip()
    return cause or last


def warnings_in(said: str, name: str) -> list:
    """Tectonic's warnings an assistant can act on: something too wide or too
    tall for its place in this file, or a character the font does not have."""
    found = []
    for line in said.splitlines():
        if not line.startswith("warning: "):
            continue
        warning = line[len("warning: "):].strip()
        too_big = warning.startswith(name + ":") and ": Overfull " in warning
        if (too_big or warning.startswith("could not represent character")) and warning not in found:
            found.append(warning)
    return found


def number_of_pages(pdf: Path) -> int:
    """How many pages a PDF has; 0 when it cannot be read as one."""
    try:
        run = subprocess.run(
            [poppler("pdfinfo"), str(pdf)], capture_output=True, text=True, errors="replace", timeout=POPPLER_SECONDS,
        )
    except subprocess.TimeoutExpired:
        return 0
    count = re.search(r"^Pages:\s+(\d+)$", run.stdout, re.M)
    return int(count.group(1)) if run.returncode == 0 and count else 0


def make_pdf(folder: Path, name: str, shown_folder: str, work: Path) -> int:
    says = words()
    page = file_in(folder, name, ".tex")
    if page is None:
        say(says["noSuchTexFile"].format(file=name, folder=shown_folder))
        return 4
    command = [
        str(typesetting_files.tectonic_in(CARRIED)), "--only-cached",
        # minted has Pygments colour the code, by running it from the page.
        "-Z", "shell-escape", "-Z", f"shell-escape-cwd={work}",
        "--outdir", str(work), "-",
    ]
    # Handed over on standard input, so TeX's name for the job is JOB and never
    # the file's: minted stops on a name with a space, TeX on one with a % or #.
    try:
        run = subprocess.run(
            command, cwd=page.parent, env=typesetting_files.surroundings(CARRIED, work),
            input=page.read_bytes(), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=SECONDS_AT_MOST,
        )
    except subprocess.TimeoutExpired:
        say(says["tookTooLong"].format(file=name, minutes=SECONDS_AT_MOST // 60))
        return 1
    printed = run.stdout.decode("utf-8", "replace").replace(JOB + ".tex:", page.name + ":")
    pdf = work / (JOB + ".pdf")
    if run.returncode != 0 or not pdf.is_file():
        line = what_went_wrong(printed)
        if run.returncode == -9:  # ended by the system, for its memory
            say(says["neededTooMuchMemory"].format(file=name))
        elif line:
            say(says["texError"].format(file=name, line=line))
        else:
            say(says["couldNotFinish"].format(file=name))
        return 1
    pages = number_of_pages(pdf)
    key = "madeOnePage" if pages == 1 else "made"
    say(says[key].format(pdf=str(Path(name).with_suffix(".pdf")), folder=shown_folder, pages=pages))
    warnings = warnings_in(printed, page.name)
    if warnings:
        say(says["warningsLead"])
        for warning in warnings[:WARNINGS_AT_MOST]:
            say(says["warningLine"].format(warning=warning))
    with pdf.open("rb") as made:
        shutil.copyfileobj(made, sys.stdout.buffer)
    return 0


def make_picture(folder: Path, name: str, asked_page: str, shown_folder: str, work: Path) -> int:
    says = words()
    pdf = file_in(folder, name, ".pdf")
    if pdf is None:
        say(says["noSuchPdf"].format(file=name, folder=shown_folder))
        return 4
    pages = number_of_pages(pdf)
    if pages == 0:
        say(says["notReadAsAPdf"].format(file=name))
        return 1
    if not asked_page.isdecimal() or not 1 <= int(asked_page) <= pages:
        key = "noSuchPageOfOne" if pages == 1 else "noSuchPage"
        say(says[key].format(file=name, pages=pages, page=asked_page))
        return 1
    try:
        subprocess.run(
            [poppler("pdftoppm"), "-png", "-r", str(PICTURE_DOTS_PER_INCH), "-f", asked_page, "-l", asked_page,
             "-singlefile", str(pdf), str(work / "page")],
            check=True, stdout=sys.stderr, timeout=POPPLER_SECONDS,
        )
    except (subprocess.CalledProcessError, subprocess.TimeoutExpired):
        say(says["noPictureOfPage"].format(file=name, page=int(asked_page)))
        return 1
    say(says["pageOf"].format(file=name, page=int(asked_page), pages=pages))
    with (work / "page.png").open("rb") as made:
        shutil.copyfileobj(made, sys.stdout.buffer)
    return 0


def main(arguments: list) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("what", choices=("pdf", "picture"))
    parser.add_argument("folder")
    parser.add_argument("file")
    parser.add_argument("page", nargs="?", default="")
    parser.add_argument("--shown-folder", default="")
    asked = parser.parse_args(arguments)
    shown = asked.shown_folder or asked.folder
    with tempfile.TemporaryDirectory() as work:
        if asked.what == "pdf":
            return make_pdf(Path(asked.folder), asked.file, shown, Path(work))
        return make_picture(Path(asked.folder), asked.file, asked.page, shown, Path(work))


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
