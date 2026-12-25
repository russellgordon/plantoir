#!/usr/bin/env python3
"""
Statistical plots in a course page (#1093, piece D): the pages themselves.

A course is built with build_site.py, the Quartz and the plot engine that are
really installed, and its pages are read back. A plot is its drawing with a
closed Data line under it; a plot that could not be drawn is the block as the
teacher typed it, and the build finishes; and a plot brings no script and no
outside address.

It needs that Quartz: test_raw_html_pages.py says where it runs and where it
is skipped. verify.sh runs it in the image with no network.

    python3 -B scripts/test_plots_on_the_site.py
"""
import html
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent

BUS = "12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52"
POINTS = "1, 52\n2, 58\n3, 59\n5, 68\n7, 70\n9, 83"
HISTOGRAM = "type: histogram\ntitle: Getting to school\nxLabel: Minutes\nyLabel: Students\ninterval: 10\n---\n" + BUS
BOXES = ("type: boxplot\ntitle: Getting to school\nxLabel: Minutes\n---\nBus: " + BUS
         + "\nWalking: 4, 6, 7, 9, 10, 12, 12, 15, 18")
SCATTER = "type: scatter\ntitle: Study and marks\nxLabel: Hours of study\nyLabel: Mark\n---\n" + POINTS
RESIDUALS = "type: residuals\ntitle: Study and marks\nxLabel: Hours of study\nyLabel: Residual\n---\n" + POINTS
DOTS = "type: dotplot\ntitle: Friday’s quiz\nxLabel: Quiz mark out of 10\n---\n5, 6, 6, 7, 7, 10"

# What each of these pages must keep: the block, as typed.
NOT_DRAWN = {
    "a mistake in the data": HISTOGRAM.replace("15, 17", "fifteen, 17"),
    "a file that is not there": "type: dotplot\nfile: Not There.csv\ncolumn: Minutes",
    "a kind that waits": "type: normal\ntitle: A normal curve",
    "a setting that waits": "type: histogram\n---\n12, 15",
    "a picture that waits": SCATTER.replace("---", "line: best fit\n---"),
    "a slip that asks for a million bars": "type: histogram\ninterval: 5\n---\n12, 15, 15171820, 22",
    "hostile words": "type: dotplot\ntitle: </code></pre><script>alert(1)</script>\n---\nsix",
}


def fence(body: str, language="plot") -> str:
    return f"```{language}\n{body}\n```\n"


def sketch() -> bytes:
    xml = ('<?xml version="1.0"?><geogebra format="5.0" app="classic">'
           '<euclidianView><size width="600" height="400"/></euclidianView></geogebra>')
    held = io.BytesIO()
    with zipfile.ZipFile(held, "w") as file:
        file.writestr("geogebra.xml", xml)
    return held.getvalue()


HOSTILE = '<img src=x onerror="alert(1)"> & "marks" <b>bold</b>'

PAGES = {
    "Histogram": fence(HISTOGRAM),
    "Box plots": fence(BOXES),
    "Scatter": fence(SCATTER),
    "Residuals": fence(RESIDUALS),
    "Dot plot": fence(DOTS),
    "No labels": fence("type: dotplot\n---\n3, 1.50, 2"),
    "One label": fence("type: scatter\nyLabel: Mark\n---\n1, 52\n2, 58"),
    "Hidden data": fence(HISTOGRAM.replace("---", "data: hide\n---")),
    "Two plots": fence(HISTOGRAM) + "\nBetween them.\n\n" + fence(DOTS) + "\n" + fence(HISTOGRAM),
    "From a file": fence("type: dotplot\nxLabel: Minutes\nfile: private/Commute Survey.csv\ncolumn: Minutes"),
    "From a folder left off": fence("type: dotplot\nxLabel: Minutes\nfile: Data/Survey.csv\ncolumn: Minutes"),
    "Hostile": fence(f"type: dotplot\ntitle: {HOSTILE}\nxLabel: {HOSTILE}\n---\n5, 6"),
    "In a callout": "> [!example]- Folded\n" + "\n".join("> " + line for line in fence(DOTS).rstrip().split("\n")) + "\n",
    "In a quiz": "> [!quiz] What is the mode?\n> - [ ] 6\n> - [x] 7\n\n" + fence(DOTS),
    "Everything": (fence(HISTOGRAM) + "\n" + fence("graph TD\n  A[Ask] --> B[Answer]", "mermaid") + "\n"
                   + fence("file: Lines.ggb\nalt: Two lines", "geogebra") + "\n" + fence("y = x", "functionplot")),
    "No plots": "Only words here.\n",
}
NOT_DRAWN_TEXT = ""
for name, block in NOT_DRAWN.items():
    NOT_DRAWN_TEXT += f"\n## {name}\n\n" + fence(block)
PAGES["Not drawn"] = "Before them all.\n" + NOT_DRAWN_TEXT + "\nAfter them all.\n\n" + fence(DOTS)


def toolchain(root: Path) -> dict:
    import test_raw_html_pages
    return test_raw_html_pages.toolchain_environment(root)


def quartz_folder() -> Path:
    import test_raw_html_pages
    return test_raw_html_pages.quartz_folder()


def words_of(markup: str) -> str:
    """What a reader sees of `markup`, on one line."""
    return re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", "", markup))).strip()


class BuiltSite:
    """A course of `pages`, built as a teacher's is, and what came of it."""

    def __init__(self, root: Path, pages: dict, contracts=None):
        root = root.resolve()
        course = root / "courses" / "PLT1H"
        lessons = course / "Lessons"
        lessons.mkdir(parents=True)
        (course / "private").mkdir()
        (course / "section1").mkdir()
        (course / "course_config.json").write_text(json.dumps({
            "course_code": "PLT1H", "course_name": "Plots", "num_sections": 1, "section_numbers": [1],
            "shared_folders": ["Lessons", "private"], "shared_files": [], "per_section_folders": [],
            "per_section_files": [], "hidden": [], "expandable": ["Lessons"],
            "excluded_items": {"shared": ["Data"], "per_section": []},
        }), encoding="utf-8")
        (course / "Data").mkdir()
        (course / "Data" / "Survey.csv").write_text("Minutes\n51\n52\n", encoding="utf-8")
        (course / "section1" / "index.md").write_text("---\ntitle: Welcome\n---\nWelcome.\n", encoding="utf-8")
        (course / "private" / "Commute Survey.csv").write_text(
            "Student,Minutes,How\n1,41,Bus\n2,43,Bus\n3,43,Walk\n", encoding="utf-8")
        (lessons / "Lines.ggb").write_bytes(sketch())
        for name, text in pages.items():
            (lessons / f"{name}.md").write_text(f"---\ntitle: {name}\n---\n{text}", encoding="utf-8")
        environment = toolchain(root)
        if contracts is not None:
            environment["PLANTOIR_CONTRACTS_DIR"] = str(contracts)
        run = subprocess.run(
            [sys.executable, "-B", str(HERE / "build_site.py"), "--course=PLT1H", "--section=1", "--build-only"],
            env=environment, cwd=root, capture_output=True, text=True, encoding="utf-8",
            errors="replace", timeout=540)
        self.said = run.stdout + run.stderr
        self.ended = run.returncode
        self.pages = {}
        self.public = None
        for page in root.rglob("public/Lessons/*.html"):
            self.public = page.parent.parent
            if page.stem != "index":
                self.pages[page.stem.replace("-", " ")] = page.read_text(encoding="utf-8")


class WithQuartz(unittest.TestCase):

    @classmethod
    def a_folder(cls) -> Path:
        if not (quartz_folder() / "node_modules" / "hast-util-raw").is_dir():
            if sys.platform in ("darwin", "win32"):
                raise unittest.SkipTest(f"no Quartz at {quartz_folder()}: verify.sh runs this in the image, "
                                        "and Windows runs it once fetch-runtime.ps1 has been run")
            raise AssertionError(f"no Quartz at {quartz_folder()}")
        temporary = tempfile.TemporaryDirectory(prefix="plantoir-plots-", ignore_cleanup_errors=True)
        cls.addClassCleanup(temporary.cleanup)
        return Path(temporary.name)


class WordsForAPlotThatFailedTests(WithQuartz):
    """The day plotFences.errors has its sentences, with no change to the code."""

    @classmethod
    def setUpClass(cls) -> None:
        folder = cls.a_folder()
        import contracts
        shutil.copytree(contracts.contracts_dir(), folder / "contracts")
        shared = folder / "contracts" / "shared-rules.json"
        rules = json.loads(shared.read_text(encoding="utf-8"))
        for reason in rules["plotFences"]["errors"]["reasons"]:
            reason["words"] = "WORDS FOR " + reason["reason"]
        rules["plotFences"]["errors"]["whatStudentsSee"] = {"words": "WORDS FOR STUDENTS"}
        for check in rules["siteHealth"]["checks"]:
            if check["name"] == "figuresCouldNotBeDrawn":
                check["kinds"]["statplot"] = "KIND"
        shared.write_text(json.dumps(rules), encoding="utf-8")
        cls.site = BuiltSite(folder / "site", {"Lesson": fence(NOT_DRAWN["a mistake in the data"])}, folder / "contracts")

    def test_students_see_the_sentence_and_then_the_block(self) -> None:
        self.assertEqual(self.site.ended, 0, self.site.said[-3000:])
        found = re.search(r'<figure class="pl-figure pl-statplot pl-figure-failed".*</figure>', self.site.pages["Lesson"], re.DOTALL)
        self.assertIsNotNone(found)
        self.assertRegex(found.group(0), r'^<figure[^>]*>\s*<p class="pl-figure-message">WORDS FOR STUDENTS</p>.*<pre')
        self.assertIn("fifteen", found.group(0))

    def test_the_problems_tab_gets_the_kind_the_line_and_the_reason(self) -> None:
        self.assertIn("“Lessons/Lesson”, KIND 1, line 11: WORDS FOR notANumber", self.site.said)


class PlotsOnTheSiteTests(WithQuartz):

    @classmethod
    def setUpClass(cls) -> None:
        site = BuiltSite(cls.a_folder(), PAGES)
        cls.said, cls.ended, cls.pages, cls.public = site.said, site.ended, site.pages, site.public
        keep = os.environ.get("PLANTOIR_KEEP_THE_SITE", "").strip()
        if keep and cls.public is not None:
            shutil.copytree(cls.public, keep, dirs_exist_ok=True)

    def article(self, name: str) -> str:
        self.assertIn(name, self.pages, self.said[-3000:])
        found = re.search(r"<article.*?</article>", self.pages[name], re.DOTALL)
        self.assertIsNotNone(found, name)
        return found.group(0)

    def plots(self, name: str) -> list:
        return re.findall(r'<figure class="pl-figure pl-statplot".*?</figure>', self.article(name), re.DOTALL)

    def data_line(self, plot: str):
        """(rows of the table as lists of (tag, words), the markup), or None."""
        found = re.search(r"<details\b.*?</details>", plot, re.DOTALL)
        if found is None:
            return None
        rows = []
        for row in re.findall(r"<tr>(.*?)</tr>", found.group(0), re.DOTALL):
            cells = []
            for tag, more, inside in re.findall(r"<(th|td)([^>]*)>(.*?)</\1>", row, re.DOTALL):
                scope = re.search(r'scope="(\w+)"', more)
                cells.append((tag + (" " + scope.group(1) if scope else ""), words_of(inside)))
            rows.append(cells)
        return rows, found.group(0)

    # ---- A plot that is drawn

    def test_the_site_builds(self) -> None:
        self.assertEqual(self.ended, 0, self.said[-3000:])
        self.assertEqual(sorted(self.pages), sorted(PAGES), self.said[-3000:])

    def test_each_kind_is_its_drawing_then_the_data_then_the_caption(self) -> None:
        for name, marks, how_many in (("Histogram", "bars_marks", 4), ("Box plots", "boxes_marks", 2),
                                      ("Scatter", "points_marks", 6), ("Residuals", "points_marks", 6),
                                      ("Dot plot", "dots_marks", 6)):
            with self.subTest(kind=name):
                plot, = self.plots(name)
                tags = [tag for tag in re.findall(r"<(svg|details|figcaption|pre)\b", plot)]
                self.assertEqual(tags, ["svg", "details", "figcaption"])
                opening = re.search(r"<svg[^>]*>", plot).group(0)
                self.assertIn('aria-hidden="true"', opening)
                self.assertIn("viewBox=", opening)
                group = re.search(rf'<g[^>]*class="[^"]*\b{marks}\b[^"]*"[^>]*>(.*?)</g>', plot, re.DOTALL)
                self.assertIsNotNone(group, marks)
                self.assertEqual(group.group(1).count("<path"), how_many)

    def test_the_data_line_is_closed_and_its_word_is_the_contracts(self) -> None:
        for name in ("Histogram", "Box plots", "Scatter", "Residuals", "Dot plot"):
            with self.subTest(kind=name):
                _rows, markup = self.data_line(self.plots(name)[0])
                self.assertNotIn(" open", re.match(r"<details[^>]*>", markup).group(0))
                self.assertEqual(re.findall(r"<summary>(.*?)</summary>", markup), ["Data"])

    def test_the_table_is_what_the_teacher_typed(self) -> None:
        points = [line.split(", ") for line in POINTS.split("\n")]
        for name, expected in {
            "Histogram": [[("th col", "Minutes")], [("td", BUS)]],
            "Box plots": [[("td", ""), ("th col", "Minutes")], [("th row", "Bus"), ("td", BUS)],
                          [("th row", "Walking"), ("td", "4, 6, 7, 9, 10, 12, 12, 15, 18")]],
            "Scatter": [[("th col", "Hours of study"), ("th col", "Mark")]] + [[("td", a), ("td", b)] for a, b in points],
            # Never "Residual" over the marks typed: that heading waits.
            "Residuals": [[("th col", "Hours of study"), ("td", "")]] + [[("td", a), ("td", b)] for a, b in points],
            "No labels": [[("td", "3, 1.50, 2")]],
            # No heading over the first column, and its numbers head no row.
            "One label": [[("td", ""), ("th col", "Mark")], [("td", "1"), ("td", "52")], [("td", "2"), ("td", "58")]],
            "From a file": [[("th col", "Minutes")], [("td", "41, 43, 43")]],
            "From a folder left off": [[("th col", "Minutes")], [("td", "51, 52")]],
        }.items():
            with self.subTest(page=name):
                self.assertEqual(self.data_line(self.plots(name)[0])[0], expected)

    def test_the_table_has_the_plots_title_as_its_caption(self) -> None:
        self.assertIn('<caption class="pl-sr-only">Getting to school</caption>', self.plots("Histogram")[0])
        self.assertNotIn("<caption", self.plots("No labels")[0])
        self.assertNotIn("<figcaption", self.plots("No labels")[0])

    def test_data_hide_leaves_no_line_and_no_numbers_anywhere_on_the_site(self) -> None:
        plot, = self.plots("Hidden data")
        self.assertNotIn("<details", plot)
        self.assertNotIn(BUS, self.pages["Hidden data"])

    def test_every_plot_on_a_page_is_drawn_in_its_place(self) -> None:
        plots = self.plots("Two plots")
        self.assertEqual([words_of(re.search(r"<figcaption.*?</figcaption>", plot).group(0)) for plot in plots],
                         ["Getting to school", "Friday’s quiz", "Getting to school"])
        for plot in plots:
            self.assertIn("<svg", plot)
            self.assertEqual(re.findall(r'\sid="', plot), [], "two drawings on a page could share an id")
        self.assertEqual(len(self.plots("In a callout")), 1)

    def test_search_reads_the_title_and_never_the_lettering_or_the_numbers(self) -> None:
        index = json.loads((self.public / "static" / "contentIndex.json").read_text(encoding="utf-8"))
        content = {}
        for entry in index.values():
            content[entry["title"]] = entry["content"]
        for name in ("Histogram", "Hidden data"):
            self.assertIn("Getting to school", content[name])
            self.assertNotIn("12, 15", content[name])
            self.assertNotIn("Students", content[name])
        self.assertIn("Friday’s quiz", content["In a quiz"])
        self.assertNotIn("Quiz mark", content["In a quiz"])

    def test_the_file_of_a_plot_never_reaches_the_site(self) -> None:
        self.assertEqual([path.name for path in self.public.rglob("*.csv")], [])
        self.assertEqual([path.name for path in self.public.rglob("vega*")], [])

    # ---- Beside the other figures

    def test_a_plot_beside_a_diagram_a_sketch_and_a_graph(self) -> None:
        article = self.article("Everything")
        self.assertEqual(len(self.plots("Everything")), 1)
        self.assertRegex(article, r'<code class="[^"]*mermaid')
        self.assertIn("pl-geogebra-card", article)
        self.assertIn("pl-functionplot", article)

    def test_a_plot_brings_no_script_and_no_outside_address(self) -> None:
        scripts = self.pages["No plots"].count("<script")
        for name in ("Histogram", "Box plots", "Scatter", "Residuals", "Dot plot", "Two plots", "Hostile", "Not drawn"):
            with self.subTest(page=name):
                self.assertEqual(self.pages[name].count("<script"), scripts)
                for plot in self.plots(name):
                    addresses = set(re.findall(r"(?:https?:)?//[^\"' <>)]+", plot))
                    self.assertLessEqual(addresses, {"http://www.w3.org/2000/svg", "http://www.w3.org/1999/xlink"})
                    self.assertNotRegex(plot, r"<(link|script|image|foreignObject|use|a)\b")

    def test_a_teachers_words_are_words(self) -> None:
        article = self.article("Hostile")
        plot, = self.plots("Hostile")
        self.assertNotRegex(article, r"<img|<b>")
        self.assertEqual(self.data_line(plot)[0][0], [("th col", HOSTILE)])
        self.assertEqual(words_of(re.search(r"<figcaption.*?</figcaption>", plot, re.DOTALL).group(0)), HOSTILE)

    # ---- A plot that could not be drawn

    def test_the_block_stays_as_typed_and_the_rest_of_the_page_is_there(self) -> None:
        article = self.article("Not drawn")
        self.assertIn("Before them all.", article)
        self.assertIn("After them all.", article)
        shown = []
        for block in re.findall(r"<pre\b.*?</pre>", article, re.DOTALL):
            lines = []
            for line in re.split(r"<span data-line[^>]*>", block)[1:]:
                lines.append(html.unescape(re.sub(r"<[^>]+>", "", line)).strip("\n"))
            shown.append("\n".join(lines))
        self.assertEqual(shown, list(NOT_DRAWN.values()))
        self.assertEqual(len(self.plots("Not drawn")), 1, "the plot after them was lost")
        self.assertNotIn("pl-figure-message", article)

    def test_the_build_names_each_ones_line_and_reason(self) -> None:
        said = re.findall(r"^plantoir: error: Lessons/Not drawn\.md: plot block (\d), line (\d+): (\w+)$",
                          self.said, re.MULTILINE)
        typed = ("---\ntitle: Not drawn\n---\n" + PAGES["Not drawn"]).split("\n")
        opens = []
        for number, line in enumerate(typed, start=1):
            if line == "```plot":
                opens.append(number)
        reasons = [("notANumber", 7), ("fileNotFound", 2), ("drawingStopped", 0), ("drawingStopped", 0),
                   ("drawingStopped", 0), ("tooManyParts", 0), ("notANumber", 4)]
        expected = []
        for index, (reason, line) in enumerate(reasons):
            expected.append((str(index + 1), str(opens[index] + line), reason))
        self.assertEqual(said, expected)

    # ---- Light, dark and paper

    def test_the_styles_for_a_dark_page_and_for_paper(self) -> None:
        css = (self.public / "index.css").read_text(encoding="utf-8")
        # Lettering: Quartz greys every svg <text>, whatever the drawing says.
        self.assertRegex(css, r"\.pl-figure\.pl-statplot\s*>?\s*svg text\{[^}]*fill:var\(--dark\)")
        self.assertRegex(css, r"\.pl-figure\.pl-statplot[^{}]*\.yLabel_marks text\{[^}]*fill:var\(--darkgray\)")
        paper = re.findall(r"@media print\{(?:[^{}]*\{[^{}]*\})*?[^{}]*\.pl-figure\.pl-statplot\{([^}]*)\}", css)
        self.assertTrue(paper, "no style for a plot on paper")
        self.assertIn("--secondary:var(--dark)", "".join(paper))
        # What nobody sees has no box on paper, or a handout is refused when a
        # plot falls at the end of a sheet (print_handout.mjs prints one there).
        self.assertRegex(css, r"@media print\{(?:[^{}]*\{[^{}]*\})*?\.pl-figure\.pl-statplot\s*>\s*\.pl-sr-only,"
                              r"\s*\.pl-statplot-data:not\(\[open\]\)\s*>\s*:not\(summary\)\{display:none\}")
        # The Data line is as wide as the drawing, so it begins under it, on
        # paper too.
        self.assertRegex(css, r"\.pl-statplot-data\{[^}]*max-width:min\(100%, ?400px\)")
        self.assertRegex(css, r"\.pl-statplot-data\{[^}]*margin:[^;}]*auto")
        # No colour of its own in a drawing: each follows the page.
        for name in ("Histogram", "Box plots", "Scatter", "Residuals", "Dot plot"):
            for colour in re.findall(r'(?:fill|stroke)="([^"]+)"', self.plots(name)[0]):
                self.assertRegex(colour, r"^(none|transparent|var\(--\w+\)|color-mix\(.*var\(--\w+\).*\))$")


if __name__ == "__main__":
    unittest.main()
