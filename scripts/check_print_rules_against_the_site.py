#!/usr/bin/env python3
"""
The printing rules in the contract, run against what the SITE runs (#454).

NOT named `test_*.py` on purpose, like `check_visibility_against_the_site.py`:
it needs the image's Node and esbuild and python-frontmatter, so it can only
run inside the container, and Windows' `PythonToolchainTests` discovers every
`scripts/test_*.py`. `verify.sh` runs it in the image:

    docker run --rm \
      -v "$(pwd)/scripts/check_print_rules_against_the_site.py:/opt/scripts/check_print_rules_against_the_site.py:ro" \
      quartz-teacher:dev-test python3 /opt/scripts/check_print_rules_against_the_site.py

Three parts:

1. `support/quartz/components/scripts/printRules.ts` - the file the page's
   own print code imports - is bundled with the scaffold's esbuild and every
   case in `contracts/shared-rules.json` -> `printablePages` (answerCallouts,
   labels, titleCleaning, pageLabels, curriculumConnection, since #499
   questionItems, paper, footer, paperLook, completeness, and since #576
   printRequest) is run through it in Node. The Python
   tests cannot reach these: the rule lives in the browser.
2. Every typed line in `contracts/file-formats.json` -> `pageOptIns` is put
   through the build's own reader (python-frontmatter, after
   `build_site.process_frontmatter`), and what comes out must be the parsed
   value the case states. So a PyYAML raise that changed what `printable: yes`
   or an unquoted `[[x.pdf]]` means fails here.
3. Every page in `printablePages.curriculumConnection.theMark` is put through
   the build (#1070, ruling 234.3).
"""
import json
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import build_site  # noqa: E402
import contracts  # noqa: E402
import toolchain_paths  # noqa: E402

RULES_TS = toolchain_paths.SUPPORT_DIR / "quartz" / "components" / "scripts" / "printRules.ts"
ESBUILD = toolchain_paths.QUARTZ_DIR / "node_modules" / "esbuild" / "bin" / "esbuild"

RUNNER = r"""
const rules = require(process.argv[2])
const pages = JSON.parse(require("fs").readFileSync(process.argv[3], "utf-8"))
const failures = []
const words = pages.words
const kinds = pages.answerCallouts.answerKinds
const titleWords = pages.answerCallouts.answerTitleWords
for (const c of pages.answerCallouts.cases) {
  const got = rules.role(c.kind, c.folded, c.title, kinds, titleWords)
  if (got !== c.role) failures.push(`answerCallouts ${JSON.stringify(c.title)}: ${got} != ${c.role}`)
}
for (const c of pages.labels.cases) {
  const got = rules.label(c.title, c.kind, c.listItem, c.heading, c.printedNumber ?? null, c.answerNumber, words, titleWords, c.firstLine ?? null)
  if (got !== c.label) failures.push(`labels ${JSON.stringify(c.title)}: ${JSON.stringify(got)} != ${JSON.stringify(c.label)}`)
}
for (const c of pages.titleCleaning.cases) {
  const got = rules.cleanTitle(c.title)
  if (got !== c.cleaned) failures.push(`titleCleaning ${JSON.stringify(c.title)}: ${JSON.stringify(got)}`)
}
for (const c of pages.pageLabels.cases) {
  const got = rules.pageLabel(c.part, c.n, c.total, words)
  if (got !== c.label) failures.push(`pageLabels ${c.part} ${c.n}/${c.total}: ${got}`)
}
const curriculum = pages.curriculumConnection
for (const c of curriculum.headings) {
  const got = rules.isCurriculumHeading(c.heading, curriculum.headingWords)
  if (got !== c.curriculum) failures.push(`curriculumConnection.headings ${JSON.stringify(c.heading)}: ${got} != ${c.curriculum}`)
}
for (const c of curriculum.callouts) {
  const got = rules.leftOffPaper([{ heading: null, level: 0, callout: c.title }], curriculum.headingWords)[0]
  if (got !== c.curriculum) failures.push(`curriculumConnection.callouts ${JSON.stringify(c.title)}: ${got} != ${c.curriculum}`)
}
for (const c of curriculum.sections) {
  const blocks = c.blocks.map((text) => {
    if (text === "the footnotes") return { heading: null, level: 1 }
    if (text === "the mark that ends it") return { heading: null, level: 0, endsConnection: true }
    const callout = /^> \[![^\]]+\][+-]? (.*)$/.exec(text)
    if (callout) return { heading: null, level: 0, callout: callout[1] }
    const heading = /^(#{1,6}) (.*)$/.exec(text)
    return heading ? { heading: heading[2], level: heading[1].length } : { heading: null, level: 0 }
  })
  const leftOff = rules.leftOffPaper(blocks, curriculum.headingWords)
  const printed = c.blocks.filter((text, index) => !leftOff[index])
  if (JSON.stringify(printed) !== JSON.stringify(c.printed)) failures.push(`curriculumConnection.sections ${c.name}: prints ${JSON.stringify(printed)}`)
}
// #499: question numbers, part letters and columns, the paper, the footer,
// which callouts keep a box, and when a laid-out handout may print.
const items = pages.questionItems
for (const c of items.numbering) {
  const got = rules.numberQuestions(c.titles, [], words.questionLabel)
  if (JSON.stringify(got) !== JSON.stringify(c.numbers)) failures.push(`questionItems.numbering ${JSON.stringify(c.titles)}: ${JSON.stringify(got)}`)
}
for (const c of items.noNumberTyped) {
  const got = rules.noNumberTyped ? rules.noNumberTyped(c.heading, words.questionLabel) : null
  if (got !== c.noNumberTyped) failures.push(`questionItems.noNumberTyped ${JSON.stringify(c.heading)}: ${got}`)
}
// #511 (rulings 313.7, 313.8): a self-check quiz among the page's questions,
// and the letters its line in the answer key names.
for (const c of pages.quizzes.numbering) {
  const titles = c.items.map((item) => item.title)
  const straightUnder = c.items.map((item) => item.straightUnder === true)
  const got = rules.numberQuestions(titles, straightUnder, words.questionLabel)
  if (JSON.stringify(got) !== JSON.stringify(c.numbers)) failures.push(`quizzes.numbering ${JSON.stringify(titles)}: ${JSON.stringify(got)}`)
}
for (const c of pages.quizzes.keyLetters) {
  const got = rules.keyLetters ? rules.keyLetters(c.correct) : null
  if (JSON.stringify(got) !== JSON.stringify(c.letters)) failures.push(`quizzes.keyLetters ${JSON.stringify(c.correct)}: ${JSON.stringify(got)}`)
}
for (const c of items.partLetters) {
  const got = rules.partLetter(c.n)
  if (got !== c.letter) failures.push(`questionItems.partLetters ${c.n}: ${got}`)
}
for (const c of items.columns) {
  const got = rules.partColumns(c.lengths, c.anyBlock)
  if (got !== c.columns) failures.push(`questionItems.columns ${JSON.stringify(c.lengths)} ${c.anyBlock}: ${got}`)
}
const margins = pages.paper.margins
if (rules.MARGINS_IN.top !== margins.topIn || rules.MARGINS_IN.side !== margins.sideIn || rules.MARGINS_IN.bottom !== margins.bottomIn) {
  failures.push(`paper.margins: the site uses ${JSON.stringify(rules.MARGINS_IN)}`)
}
for (const c of pages.paper.cases) {
  const got = rules.paperBox(c.paper)
  if (got.size !== c.size || got.contentWidthIn !== c.contentWidthIn || got.contentHeightIn !== c.contentHeightIn) {
    failures.push(`paper ${c.paper}: ${JSON.stringify(got)}`)
  }
}
for (const c of pages.footer.cases) {
  const got = rules.footerLeft(c.title, c.settingsText, c.part, words)
  if (got !== c.footer) failures.push(`footer ${JSON.stringify(c)}: ${JSON.stringify(got)}`)
}
for (const c of pages.paperLook.cases) {
  const got = rules.boxedOnPaper(c.kind)
  if (got !== c.boxed) failures.push(`paperLook ${c.kind}: ${got}`)
}
if (rules.MIN_FORMULA_SCALE !== pages.paperLook.formulas.minScale) failures.push(`paperLook.formulas.minScale: the site uses ${rules.MIN_FORMULA_SCALE}`)
for (const c of pages.paperLook.formulas.cases) {
  const got = rules.fitFormula(c.room, c.wide)
  if (got.scale !== c.scale || got.wraps !== c.wraps) failures.push(`paperLook.formulas ${c.room}/${c.wide}: ${JSON.stringify(got)}`)
}
if (rules.WIDE_TABLE_COLUMNS !== pages.paperLook.tables.wideColumns) failures.push(`paperLook.tables.wideColumns: the site uses ${rules.WIDE_TABLE_COLUMNS}`)
for (const c of pages.paperLook.tables.cases) {
  if (rules.isWideTable(c.columns) !== c.wide) failures.push(`paperLook.tables ${c.columns}`)
}
const code = pages.paperLook.code
if (rules.CODE_BOX.border !== code.border || rules.CODE_BOX.paddingPt !== code.paddingPt) {
  failures.push(`paperLook.code: the site draws ${JSON.stringify(rules.CODE_BOX)}`)
}
for (const c of pages.completeness.cases) {
  const got = rules.mayPrint(c.expected, c.found, c.overflowing)
  if (got !== c.print) failures.push(`completeness ${JSON.stringify(c)}: ${got}`)
}
if (rules.PRINT_BUDGET_MS !== pages.printRequest.budgetMs) failures.push(`printRequest.budgetMs: the site waits ${rules.PRINT_BUDGET_MS} ms`)
if (rules.PRINT_LAST_WAIT_MS !== pages.printRequest.lastWaitMs) failures.push(`printRequest.lastWaitMs: the site waits ${rules.PRINT_LAST_WAIT_MS} ms`)
if (JSON.stringify(rules.PRINT_BUDGET_STAGES) !== JSON.stringify(pages.printRequest.budgetStages)) failures.push(`printRequest.budgetStages: the site's are ${JSON.stringify(rules.PRINT_BUDGET_STAGES)}`)
for (const c of pages.printRequest.beforePrintCases) {
  const got = rules.outOfTimeBeforePrint(c.stage)
  if (got !== c.outcome) failures.push(`printRequest.beforePrintCases ${c.stage}: ${got}`)
}
for (const c of pages.printRequest.cases) {
  const got = rules.printOutcome(c.moment, c.sawBefore, c.sawAfter)
  if (got !== c.outcome) failures.push(`printRequest ${JSON.stringify(c)}: ${got}`)
}
const count = pages.answerCallouts.cases.length + pages.labels.cases.length +
  pages.titleCleaning.cases.length + pages.pageLabels.cases.length +
  curriculum.headings.length + curriculum.callouts.length + curriculum.sections.length +
  pages.quizzes.numbering.length + pages.quizzes.keyLetters.length +
  items.numbering.length + items.noNumberTyped.length + items.partLetters.length + items.columns.length +
  1 + pages.paper.cases.length + pages.footer.cases.length + pages.paperLook.cases.length +
  pages.completeness.cases.length + pages.paperLook.formulas.cases.length + pages.paperLook.tables.cases.length +
  3 + pages.printRequest.cases.length + pages.printRequest.beforePrintCases.length
console.log(JSON.stringify({ count, failures }))
"""


def run_the_rules_in_node(folder: Path) -> list:
    bundle = folder / "printRules.cjs"
    subprocess.run([str(ESBUILD), str(RULES_TS), "--bundle", "--format=cjs", "--platform=node",
                    f"--outfile={bundle}", "--log-level=warning"], check=True)
    pages = folder / "printablePages.json"
    pages.write_text(json.dumps(contracts.section("shared-rules", "printablePages")), encoding="utf-8")
    runner = folder / "runner.js"
    runner.write_text(RUNNER, encoding="utf-8")
    output = subprocess.run(["node", str(runner), str(bundle), str(pages)],
                            check=True, capture_output=True, text=True).stdout
    result = json.loads(output.strip().splitlines()[-1])
    print(f"printRules.ts: {result['count']} contract cases run in Node")
    return result["failures"]


def read_through_the_build(folder: Path, lines: list, key: str):
    """What the site will read for `key` after the build has processed the page."""
    page = folder / "page.md"
    page.write_text("---\n" + "\n".join(lines) + "\n---\nBody.\n", encoding="utf-8")
    build_site.process_frontmatter(page, 1)
    return build_site.frontmatter.load(page).get(key)


def run_the_typed_lines(folder: Path) -> list:
    failures = []
    reading = contracts.section("file-formats", "pageOptIns", "readingCases", "cases")
    for case in reading:
        got = read_through_the_build(folder, case["lines"], "printable")
        if got != case["printable"] or type(got) is not type(case["printable"]):
            failures.append(f"readingCases {case['lines']}: the build reads {got!r}, the contract says {case['printable']!r}")
    pdf_cases = contracts.section("file-formats", "pageOptIns", "printPdfCases", "cases")
    typed = 0
    for case in pdf_cases:
        if "typed" not in case:
            continue
        typed += 1
        got = read_through_the_build(folder, [case["typed"]], "printPdf")
        if got != case["printPdf"]:
            failures.append(f"printPdfCases {case['typed']}: the build reads {got!r}, the contract says {case['printPdf']!r}")
    print(f"pageOptIns: {len(reading)} reading cases and {typed} typed printPdf lines read through the build")
    return failures


def run_the_end_marks(folder: Path) -> list:
    """Each theMark case as a whole page through the build, twice, as a page in
    a folder that is both shared and per-section goes."""
    failures = []
    cases = contracts.section("shared-rules", "printablePages", "curriculumConnection", "theMark", "cases")
    for case in cases:
        page = folder / "marked.md"
        opts_in = "printable: true\n" if case["printable"] else ""
        page.write_text(f"---\ntitle: Lab\n{opts_in}---\n{case['text']}", encoding="utf-8")
        for time in ("once", "twice"):
            build_site.process_frontmatter(page, 1)
            got = build_site.frontmatter.load(page).content
            if got != case["built"].strip():
                failures.append(f"theMark {case['name']}, built {time}: {got!r}")
    print(f"theMark: {len(cases)} pages read through the build")
    return failures


def main() -> int:
    with tempfile.TemporaryDirectory() as name:
        folder = Path(name)
        failures = run_the_rules_in_node(folder) + run_the_typed_lines(folder) + run_the_end_marks(folder)
    for failure in failures:
        print("FAIL " + failure)
    if failures:
        return 1
    print("OK: the printing rules in the contract hold in the site and in the build")
    return 0


if __name__ == "__main__":
    sys.exit(main())
