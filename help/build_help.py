#!/usr/bin/env python3
"""Builds Plantoir Help from help/: checks it, writes the Mac Help book, writes
the web copy, writes the Windows app's Help, or serves a built web copy. help/README.md explains the format.

    /usr/bin/python3 -I -B help/build_help.py --check
    /usr/bin/python3 -I -B help/build_help.py --mac <out>/Plantoir.help [--app-version 2.0.0]
    /usr/bin/python3 -I -B help/build_help.py --web <out>
    /usr/bin/python3 -I -B help/build_help.py --release-web <out>
    /usr/bin/python3 -I -B help/build_help.py --windows <out>
    /usr/bin/python3 -I -B help/build_help.py --release-windows <out>
    /usr/bin/python3 -I -B help/build_help.py --serve <out>

Every command but --serve runs every check first and exits 1 on any failure;
warnings are printed and never fail a build.
"""

from __future__ import annotations

import sys
from pathlib import Path

# -I takes this script's folder off sys.path, so put it back explicitly. The
# repository is this folder's parent, never the current directory: the Xcode
# build phase runs this script from elsewhere.
HELP_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(HELP_DIR))
# Never leave a __pycache__ in help/ (or in the app bundle's copy), even when
# run without -B.
sys.dont_write_bytecode = True

import argparse  # noqa: E402
from typing import List, Optional  # noqa: E402

from helpbook.checks import run_structural_checks  # noqa: E402
from helpbook.macbook import build_mac  # noqa: E402
from helpbook.problems import HelpError, Problems  # noqa: E402
from helpbook.render import HelpSource, PageRenderer, pages_in_form  # noqa: E402
from helpbook.serve import serve  # noqa: E402
from helpbook.web import build_web, web_page_ids  # noqa: E402
from helpbook.webswitch import pc_page_ids, pc_writer, render_pc, what_the_pc_set_owes  # noqa: E402
from helpbook.windowsbook import build_windows, render_windows, what_windows_owes  # noqa: E402


def parse_arguments(arguments: List[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Build Plantoir Help.")
    commands = parser.add_mutually_exclusive_group(required=True)
    commands.add_argument("--check", action="store_true", help="run every check; write nothing")
    commands.add_argument("--mac", metavar="OUT", help="write the Help book (…/Plantoir.help)")
    commands.add_argument("--web", metavar="OUT", help="write the web copy")
    commands.add_argument("--release-web", metavar="OUT", help="write the web copy, refusing any stub or placeholder")
    commands.add_argument("--windows", metavar="OUT", help="write the Windows app's Help folder")
    commands.add_argument("--release-windows", metavar="OUT", help="write the Windows app's Help folder, refusing any name with no Windows words, any Mac word and any stub")
    commands.add_argument("--serve", metavar="OUT", help="serve a built web copy on 127.0.0.1 and print the address")
    parser.add_argument("--app-version", default="0", help="the app's version, for the book's Info.plist")
    # For the tests: another help folder and repository (fixtures).
    parser.add_argument("--help-dir", default=str(HELP_DIR), help=argparse.SUPPRESS)
    parser.add_argument("--repo", default=None, help=argparse.SUPPRESS)
    parser.add_argument("--today", default=None, help=argparse.SUPPRESS)
    return parser.parse_args(arguments)


def print_findings(problems: Problems) -> None:
    for warning in problems.warnings:
        print("warning: " + warning)
    if len(problems.review_notes) > 0:
        print("For the page's reviewer: publish and deploy (" + str(len(problems.review_notes)) + "). "
              "Deploy sends a site somewhere; publish marks a page for inclusion. Read each:")
        for note in problems.review_notes:
            print("review: " + note)
    for failure in problems.failures:
        print("FAILED: " + failure)


def check_windows_pages(source: HelpSource) -> None:
    """Renders the pages that are for Windows and not for the Mac, and keeps
    nothing: it is how report_windows_gaps, which is about the passages the
    PAGES mark as Windows', hears of a gap on one. The whole Windows form is
    rendered after it (helpbook/windowsbook.py), with its own list of gaps."""
    renderer = PageRenderer(source, "windows", pages_in_form(source, "windows"))
    for page in source.pages:
        if page.words_platform == "windows":
            renderer.render_page(page)


def report_windows_gaps(source: HelpSource) -> None:
    """A token in a Windows passage whose Windows column is empty is a warning
    while no reader sees the passage (a run is hidden on the web copy, and
    --release-windows refuses the gap), and a failure on a page the web copy
    shows."""
    shown_files: List[str] = []
    for page in source.pages:
        if page.words_platform == "windows" and page.in_form("web"):
            shown_files.append(source.page_file_label(page))
    for file, line, message in source.registries.windows_gaps:
        if file in shown_files:
            source.problems.fail(file, line, message + ", and the web copy shows this page")
        else:
            source.problems.warn(file, line, message + ": Windows fills its column before a Windows form shows it")


def main(arguments: Optional[List[str]] = None) -> int:
    options = parse_arguments(sys.argv[1:] if arguments is None else arguments)
    if options.serve is not None:
        try:
            serve(Path(options.serve).resolve())
        except HelpError as error:
            print("FAILED: " + str(error))
            return 1
        return 0

    help_dir: Path = Path(options.help_dir).resolve()
    repo: Path = Path(options.repo).resolve() if options.repo is not None else help_dir.parent
    problems = Problems()
    try:
        today = None
        if options.today is not None:
            import datetime

            today = datetime.date.fromisoformat(options.today)
        source = HelpSource(repo, help_dir, problems, today)
        run_structural_checks(source)
        mac_renderer = PageRenderer(source, "mac", pages_in_form(source, "mac"))
        mac_renderer.render_all()
        web_renderer = PageRenderer(source, "web", web_page_ids(source))
        # The website's Mac and Windows switch (#840): each Mac page of the web
        # copy links to the same page of the PC set.
        web_renderer.other_set_ids = pc_page_ids(source)
        web_renderer.render_all()
        check_windows_pages(source)
        report_windows_gaps(source)
        # Rendered whatever is being built, so a page can never ship to one
        # platform with the other platform's form of it broken (#886).
        windows_renderer, windows_gaps = render_windows(source)
        source.registries.report_unused(problems)
        # What only the web copy may not say stops --web and --release-web, and
        # is a warning elsewhere, so the Xcode build is never failed by it.
        building_the_web: bool = options.web is not None or options.release_web is not None
        pc_renderer = None
        pc_owed: List[str] = []
        if building_the_web:
            # The PC pages of the web copy, rendered only when it is built.
            pc_renderer, pc_gaps = render_pc(source, web_renderer.included_ids)
            pc_owed = what_the_pc_set_owes(source, pc_renderer, pc_gaps)
        findings_seen: set = set()
        for file, line, message in source.web_findings:
            # A sentence both sets show is found once in each: say it once.
            if (file, line, message) in findings_seen:
                continue
            findings_seen.add((file, line, message))
            if building_the_web:
                problems.fail(file, line, "on the web copy: " + message)
            else:
                problems.warn(file, line, "on the web copy: " + message)
    except HelpError as error:
        print_findings(problems)
        print("FAILED: " + str(error))
        return 1

    print_findings(problems)
    stubs: int = 0
    for page in source.pages:
        if page.is_stub:
            stubs += 1
    awaiting: int = 0
    for scene_id in source.registries.scenes:
        if source.registries.scenes[scene_id].get("awaiting_capture") is True:
            awaiting += 1
    summary: str = (
        "Help: " + str(len(source.pages) - stubs) + " pages written, " + str(stubs) + " stubs, "
        + str(awaiting) + " scenes awaiting capture, " + str(len(problems.warnings)) + " warnings, "
        + str(len(problems.review_notes)) + " publish/deploy notes, "
        + str(len(problems.failures)) + " failures"
    )
    print(summary)
    windows_owed: List[str] = what_windows_owes(source, windows_renderer, windows_gaps)
    if options.mac is None and not building_the_web and len(windows_owed) > 0:
        print("Windows' Help: " + str(len(windows_owed)) + " things to finish before a release (--release-windows lists them)")
    if problems.has_failures():
        return 1

    try:
        if options.mac is not None:
            print(build_mac(source, mac_renderer, Path(options.mac).resolve(), options.app_version))
        elif options.web is not None:
            web_out: Path = Path(options.web).resolve()
            print(build_web(source, web_renderer, web_out, False, pc_writer(source, pc_renderer, web_out), pc_owed))
            if len(pc_owed) > 0:
                print("The PC pages of the web copy: " + str(len(pc_owed)) + " things to finish before a release (--release-web lists them)")
        elif options.release_web is not None:
            web_out = Path(options.release_web).resolve()
            print(build_web(source, web_renderer, web_out, True, pc_writer(source, pc_renderer, web_out), pc_owed))
        elif options.windows is not None:
            print(build_windows(source, windows_renderer, Path(options.windows).resolve(), []))
        elif options.release_windows is not None:
            print(build_windows(source, windows_renderer, Path(options.release_windows).resolve(), windows_owed))
    except HelpError as error:
        print("FAILED: " + str(error))
        return 1
    return 0


def write_output_as_utf8() -> None:
    """Prints UTF-8 whatever the console's code page (#886).

    The checks' messages carry "▸" and "…". On Windows, Python's stdout to a
    pipe uses the ANSI code page (cp1252), so the first such message raised
    UnicodeEncodeError and the build ended in a traceback instead of saying
    what was wrong. PYTHONIOENCODING cannot fix it: every caller runs this
    script with -I, which ignores PYTHON* variables. Where stdout is already
    UTF-8 (the Mac: a UTF-8 locale, and Python 3.7+ coerces the C locale to
    UTF-8) nothing is reconfigured, so that output is unchanged byte for byte.
    Errors stay strict: a character that cannot be written is a failure, never
    a silent "?".
    """
    for stream in (sys.stdout, sys.stderr):
        if stream is None or not hasattr(stream, "reconfigure"):
            continue
        encoding: str = (stream.encoding or "").lower().replace("-", "").replace("_", "")
        if encoding != "utf8":
            stream.reconfigure(encoding="utf-8", errors="strict")


if __name__ == "__main__":
    write_output_as_utf8()
    sys.exit(main())
