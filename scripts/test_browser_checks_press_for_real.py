"""No browser check presses a control by a script (#761).

`element.click()` runs a control's handler wherever the control lies: covered,
off the page or with no size. Two controls no pointer could reach passed that
way (#755, #759). Every check now presses with a real pointer: the DevTools
ones through browser-checks/lib/real_press.mjs, the Playwright one through
Playwright's own click, which asks first that the control can be reached.

This reads the checks' sources and fails on a new scripted press. One that is
right where it stands goes in ALLOWED, with the reason. A Playwright click is
told from a scripted one by its argument, so give it one: `click({ timeout })`.

    python3 scripts/test_browser_checks_press_for_real.py
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CHECKS = ROOT / "browser-checks"
QUOTE = "[\"'`]"
PRESS_EVENTS = "(?:click|dblclick|mousedown|mouseup|pointerdown|pointerup|touchstart|touchend|change|submit)"

# What each scripted press looks like, by the name a failure gives it.
SCRIPTED_PRESSES = {
    "a scripted click": re.compile(
        # A dot that belongs to something, on its line or the one before: the
        # words "a scripted .click()" in a message are not a press.
        r"(?:(?<=[\w)\]?])|(?<=\n)[ \t]*)\.\s*click\s*(?:\?\.\s*)?\(\s*\)"
        r"|\.\s*click\s*\.\s*(?:call|apply|bind)\b"
        r"|\[\s*" + QUOTE + "click" + QUOTE + r"\s*\]"),
    "a made-up pointer event": re.compile(
        r"\bnew\s+(?:Mouse|Pointer|Touch)Event\s*\("
        r"|\bnew\s+(?:Custom)?Event\s*\(\s*" + QUOTE + PRESS_EVENTS + QUOTE +
        r"|\bdispatchEvent\s*\(\s*" + QUOTE + PRESS_EVENTS + QUOTE),
    "a box ticked or a fold opened by a script": re.compile(
        r"\.\s*(?:checked|open)\s*=(?![=>])"
        r"|\b(?:set|toggle)Attribute\s*\(\s*" + QUOTE + "(?:checked|open)" + QUOTE),
    "a form sent by a script": re.compile(r"\.\s*(?:requestSubmit|submit)\s*\("),
    "a Playwright press told not to look first": re.compile(
        r"\.\s*(?:click|dblclick|tap|check|uncheck|setChecked)\s*\([^()]*\bforce\s*:\s*true"),
}

# (file, the whole line, stripped) -> why a scripted press is right there.
ALLOWED = {
    ("browser-checks/lib/test_real_press.mjs",
     'await evaluate(`window.pressed = []; document.getElementById("under").click(); true`)'):
        "the press test itself: shows that a scripted click does press the covered "
        "button which the real press must refuse",
    ("browser-checks/rendered_features.mjs",
     "for (const greyedForReader of greyedForReaders) greyedForReader.click()"):
        "a PhET simulation's greyed controls in its hidden list for screen readers "
        "(#1230): no pointer reaches one (0 of 10 in either browser, measured "
        "2026-12-28), and what the row proves is that a click sent by a script, as "
        "assistive technology sends it, does nothing",
}


def without_comment_lines(source):
    """The source with each whole-line comment blanked, line numbers kept."""
    kept = []
    for line in source.split("\n"):
        kept.append("" if line.lstrip().startswith(("//", "#")) else line)
    return "\n".join(kept)


def scripted_presses(source):
    """(line number, the line stripped, what it is) for each one found."""
    code = without_comment_lines(source)
    lines = code.split("\n")
    found = []
    for what, pattern in SCRIPTED_PRESSES.items():
        for match in pattern.finditer(code):
            number = code.count("\n", 0, match.start()) + 1
            found.append((number, lines[number - 1].strip(), what))
    return sorted(found)


def files_scanned():
    """Every source of the browser checks, and verify.sh, which runs them."""
    files = [ROOT / "verify.sh"]
    for path in sorted(CHECKS.rglob("*")):
        if "node_modules" in path.relative_to(CHECKS).parts:
            continue
        if path.suffix in (".mjs", ".cjs", ".js", ".ts", ".py", ".sh"):
            files.append(path)
    return files


class BrowserChecksPressForReal(unittest.TestCase):

    def test_no_check_presses_by_a_script(self):
        problems = []
        used = set()
        for path in files_scanned():
            name = path.relative_to(ROOT).as_posix()
            for number, line, what in scripted_presses(path.read_text(encoding="utf-8")):
                if (name, line) in ALLOWED:
                    used.add((name, line))
                else:
                    problems.append(f"{name}:{number}: {what}: {line[:160]}")
        self.assertEqual(problems, [], (
            "a scripted press works on a control nobody could reach; press with "
            "browser-checks/lib/real_press.mjs, or list it in ALLOWED with the reason"))
        self.assertEqual(set(ALLOWED) - used, set(), "ALLOWED names a line that is no longer there")

    def test_the_scan_reaches_the_checks(self):
        names = {path.name for path in files_scanned()}
        for name in ("verify.sh", "quiz_check.mjs", "rendered_features.mjs", "real_press.mjs"):
            self.assertIn(name, names)

    def test_each_kind_of_scripted_press_is_seen(self):
        for line in (
            'button.click()',
            'button?.click()',
            'button.click?.()',
            'button.click(\n)',
            'document.querySelector("button")\n  .click()',
            'HTMLElement.prototype.click.call(button)',
            'button["click"]()',
            'icon.dispatchEvent(new MouseEvent("click", { bubbles: true }))',
            'icon.dispatchEvent(new Event("click"))',
            'await box.dispatchEvent("click")',
            'input.checked = true',
            'details.open = true',
            'details.setAttribute("open", "")',
            'form.requestSubmit()',
            'await run.click({ timeout: 10, force: true })',
        ):
            with self.subTest(line=line):
                self.assertEqual(len(scripted_presses(line)), 1)

    def test_a_real_press_is_let_through(self):
        for line in (
            '// never a scripted .click()',
            'problems.push("a scripted .click() did not press it")',
            'await pointer.press(node, "Run")',
            'await run.click({ timeout: 15000 })',
            'await page.mouse.click(aim.x, aim.y)',
            'if (box.checked === true && fold.open == false) return',
            'window.dispatchEvent(new Event("beforeprint"))',
            'rmSync(work, { recursive: true, force: true })',
        ):
            with self.subTest(line=line):
                self.assertEqual(scripted_presses(line), [])


if __name__ == "__main__":
    unittest.main()
