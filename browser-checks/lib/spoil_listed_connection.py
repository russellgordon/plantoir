#!/usr/bin/env python3
"""
The page Printable Listed of a COPY of the verify site, broken one way at a
time, so verify.sh can show that `print_handout.mjs --only-listed` sees each
fault for its own reason (#1070, ruling 234.3).

    python3 browser-checks/lib/spoil_listed_connection.py list
    python3 browser-checks/lib/spoil_listed_connection.py apply <built page> <copied site> <fault>

`list` prints one line per fault: its name, a tab, and the words the check must
say. `apply` reads the page as it was built and writes the broken one into the
copy; it exits 1 when it finds nothing to break.
"""
import sys
from pathlib import Path

MARK = "<div data-plantoir-curriculum-end hidden></div>"
PAGE = "Printable-Listed.html"

# What the check must say of each fault, on both ways of printing or on the handout.
REASONS = {
    "first mark gone": "his sentence and smaller heading after a connection's end mark are not printed",
    "second mark gone": "his list straight under a connection's end mark is not printed",
    "heading not known": "a Curriculum connection listed in full is printed",
    "handout refused": "nothing was printed - the page said",
}


def spoiled(page: str, fault: str) -> str:
    if page.count(MARK) != 2:
        return page
    before, between, after = page.split(MARK)
    if fault == "first mark gone":
        return before + between + MARK + after
    if fault == "second mark gone":
        return before + MARK + between + after
    if fault == "heading not known":
        # The words the page's own print code looks for, in its settings.
        return page.replace("&quot;curriculum connection&quot;", "&quot;no such heading&quot;")
    if fault == "handout refused":
        # Something of the teacher's that cannot be laid out whole.
        tall = '<table><tbody><tr><td>' + "<br>".join(["A row taller than a page"] * 90) + "</td></tr></tbody></table>"
        return before + MARK + tall + between + MARK + after
    raise SystemExit(f"no fault called {fault!r}")


def main() -> int:
    if sys.argv[1:] == ["list"]:
        for fault, reason in REASONS.items():
            print(f"{fault}\t{reason}")
        return 0
    if len(sys.argv) != 5 or sys.argv[1] != "apply":
        print(__doc__)
        return 2
    built, copy = Path(sys.argv[2]), Path(sys.argv[3]) / PAGE
    if copy.resolve() == built.resolve():
        print("refuses the built site itself: give it a copy")
        return 2
    page = built.read_text(encoding="utf-8")
    broken = spoiled(page, sys.argv[4])
    copy.write_text(broken, encoding="utf-8")
    return 0 if broken != page else 1


if __name__ == "__main__":
    sys.exit(main())
