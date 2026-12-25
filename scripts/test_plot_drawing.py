#!/usr/bin/env python3
"""
Statistical plots (#1093, piece C): the picture shows exactly the numbers
scripts/plots.py worked out, and nothing is fetched.

Two halves. The DESCRIPTION, plain data and no Node: nothing in it lets
Vega-Lite count, and what a teacher typed is only ever a value. The DRAWING:
each kind goes through the real helper and the real engine, and the bars,
boxes, points and leaves are read back OUT of the SVG by the axis drawn beside
them, then compared with plots.py's numbers.

The drawing half needs a node of 22 or later on PATH and Vega's two files in
toolchain_paths.VENDOR_DIR (PLANTOIR_VENDOR_DIR names it), and SKIPS without
them. verify.sh runs it inside the image, with no network, where
PLANTOIR_PLOT_ENGINE_REQUIRED turns a skip into a failure.

Stdlib only. Run with:

    python3 -B scripts/test_plot_drawing.py
"""
import json
import math
import os
import re
import shutil
import subprocess
import tempfile
import unittest
import xml.etree.ElementTree as ElementTree
from pathlib import Path

import contracts
import figures
import plot_drawing
import plots
import toolchain_paths

ROOT = Path(__file__).resolve().parent.parent
GOLDENS = Path(__file__).resolve().parent / "testdata" / "plot-drawing"
RULES_JS = ("quartz", "plugins", "transformers", "figureRules.js")

BUS = "12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52"
PAIRS = "1, 52\n2, 58\n3, 59\n5, 68\n7, 70\n9, 83"

# One of each kind, as page seventeen typed them.
PAGE = {
    "histogram": "type: histogram\ntitle: Getting to school\nxLabel: Minutes\nyLabel: Students\ninterval: 10\n---\n" + BUS,
    "boxplot": ("type: boxplot\ntitle: Getting to school\nxLabel: Minutes\n---\nBus: " + BUS
                + "\nWalking: 4, 6, 7, 9, 10, 12, 12, 15, 18"),
    "scatter": "type: scatter\ntitle: Study and marks\nxLabel: Hours of study\nyLabel: Mark\n---\n" + PAIRS,
    "residuals": "type: residuals\ntitle: Study and marks\nxLabel: Hours of study\nyLabel: Residual\n---\n" + PAIRS,
    "dotplot": ("type: dotplot\ntitle: Friday’s quiz\nxLabel: Quiz mark out of 10\n---\n"
                "5, 6, 6, 7, 7, 7, 7, 8, 8, 8, 9, 9, 10"),
    "stemleaf": "type: stemleaf\ntitle: Getting to school\n---\n" + BUS,
}

# Awkward numbers: tenths, below 0, one value, wide values, many bars.
AWKWARD = {
    "tenths": "type: histogram\ninterval: 0.1\n---\n0.1, 0.2, 0.3, 0.7",
    "bars below 0": "type: histogram\ninterval: 2.5\n---\n-15, -10, -1, 0, 4",
    "forty-one bars": "type: histogram\ninterval: 1\n---\n" + BUS,
    "one bar": "type: histogram\ninterval: 10\n---\n12, 13",
    "one number in a box": "type: boxplot\n---\n7",
    "outliers on both sides": "type: boxplot\n---\nA: 4, 5, 5, 5, 5, 5, 8\nB: 1, 2, 3, 4",
    "outliers: no": "type: boxplot\noutliers: no\n---\n" + BUS,
    "millions": "type: scatter\nxLabel: Year\n---\n2015, 1200000\n2019, 1300000.5\n2024, 1450000",
    "one point": "type: scatter\n---\n0, 0",
    "all on the line": "type: residuals\n---\n0, 1\n1, 3\n2, 5",
    "dots close together": "type: dotplot\nyLabel: Students in the class\n---\n-1.1, -1.2, -1.2, 9",
    "stems of two digits": "type: stemleaf\nxLabel: Below\nyLabel: Beside\n---\n100, 131, 131, 9",
}



def _dense() -> dict:
    """An ordinary large sample of each kind that draws points, in order, with
    points far closer together than a dot is wide."""
    days, marks, late = [], [], []
    for day in range(1, 366):
        days.append(f"{day}, {12 + 3 * math.sin(2 * math.pi * (day - 80) / 365):.3f}")
    for index in range(300):
        marks.append(f"{70 + 12 * math.sin(index * index):.1f}")
    for index in range(121):
        late.append(f"{40 + index / 4}")
    return {
        "scatter": "type: scatter\n---\n" + "\n".join(days),
        "residuals": "type: residuals\n---\n" + "\n".join(days),
        "dotplot": "type: dotplot\n---\n" + ", ".join(marks),
        "boxplot": "type: boxplot\n---\n" + ", ".join(["10", "11", "12"] * 200 + late),
    }


DENSE = _dense()

LONG = "along the river path " * 40 + "x" * 300
HOSTILE = [
    "\" + datum.count + \"",
    "' }}, {\"signal\": \"width\"}",
    "{\"signal\": \"1+1\"}",
    "datum.words",
    "datum['count']",
    "</text></svg><script>alert(1)</script>",
    "<img src=x onerror=alert(1)>",
    "&lt;b&gt; &amp; \\n \\",
    "${process.exit(1)}",
    "https://example.org/a.png",
    "url(#clip)",
    "['a', 'b']",
    "null",
    "2026-12-25",
    "Durée à l’école, 学校まで何分",
    LONG,
]


def use_the_repository():
    toolchain_paths.CONTRACTS_DIR = ROOT / "contracts"
    toolchain_paths.SUPPORT_DIR = ROOT / "support"
    contracts.reset_cache()


def worked_out(body: str) -> dict:
    answer = plots.work_out(body, "Lesson.md", "/nowhere")
    if answer["state"] != "plot":
        raise AssertionError(answer)
    return answer


def with_words(body: str, words: str) -> str:
    """`body` with its title and both labels, and a box plot's names, `words`."""
    settings, data = body.split("---\n", 1)
    kept = [line for line in settings.splitlines() if line.split(":")[0] not in ("title", "xLabel", "yLabel")]
    for name in ("title", "xLabel", "yLabel"):
        kept.append(f"{name}: {words}")
    if "type: boxplot" in kept:
        data = f"{words}: {BUS}\nB {words}: 1, 2, 3"
    return "\n".join(kept) + "\n---\n" + data


def squeezed(text: str) -> str:
    return re.sub(r"\s+", "", text)


# ---- The description ------------------------------------------------------------

class DescriptionTests(unittest.TestCase):

    def setUp(self):
        use_the_repository()

    def everything_in(self, thing, path=()):
        yield path, thing
        if isinstance(thing, dict):
            for key, item in thing.items():
                yield from self.everything_in(item, path + (key,))
        elif isinstance(thing, list):
            for item in thing:
                yield from self.everything_in(item, path + ("[]",))

    def test_vega_lite_is_given_nothing_to_work_out(self):
        for name, body in list(PAGE.items()) + list(AWKWARD.items()):
            with self.subTest(name):
                for path, thing in self.everything_in(plot_drawing.describe(worked_out(body))):
                    if path:
                        self.assertNotIn(path[-1], (
                            "bin", "aggregate", "transform", "stack", "timeUnit", "sort", "url", "href",
                            "signal", "expr", "labelExpr", "condition", "params", "impute", "tooltip"), path)
                    if path and path[-1] == "type" and "mark" in path:
                        self.assertIn(thing, ("rect", "rule", "text", "circle"))

    def test_what_a_teacher_typed_is_only_ever_a_value(self):
        """With hostile words and with plain ones, the description is the same
        thing with other text in the `words` of its rows."""
        for kind, body in PAGE.items():
            for words in HOSTILE:
                with self.subTest(kind=kind, words=words[:40]):
                    held = []
                    description = plot_drawing.describe(worked_out(with_words(body, words)))
                    for path, thing in self.everything_in(description):
                        self.assertNotIn(words, path)
                        if path[-2:] == ("words", "[]"):
                            self.assertIsInstance(thing, str)
                            self.assertEqual(path[:-2], ("layer", "[]", "data", "values", "[]"))
                            held.append(thing)
                        elif isinstance(thing, str):
                            self.assertNotIn(words, thing)
                    typed = 5 if kind == "boxplot" else 3
                    self.assertEqual(squeezed("".join(held)).count(squeezed(words)), typed)

    def test_every_colour_is_one_of_the_sites_names(self):
        """No fixed black or white: a part given no colour would be black."""
        for name, body in PAGE.items():
            with self.subTest(name):
                description = plot_drawing.describe(worked_out(body))
                for path, thing in self.everything_in(description):
                    if path and (path[-1] == "stroke" or path[-1].lower().endswith("color")) and "view" not in path:
                        self.assertRegex(thing, r"var\(--", path)
                for layer in description["layer"]:
                    self.assertIn("color", layer["mark"])

    def test_the_axes_of_page_seventeen(self):
        """The numbers written along each axis are the ones the page drew."""
        expected = {
            "histogram": ([10, 20, 30, 40, 50, 60], [0, 2, 4, 6]),
            "boxplot": ([0, 10, 20, 30, 40, 50, 60], None),
            "scatter": ([0, 2, 4, 6, 8, 10], [40, 50, 60, 70, 80, 90]),
            "residuals": ([0, 2, 4, 6, 8, 10], [-6, -4, -2, 0, 2, 4, 6]),
            "dotplot": ([4, 5, 6, 7, 8, 9, 10], None),
            "stemleaf": (None, None),
        }
        for kind, both in expected.items():
            with self.subTest(kind):
                layer = plot_drawing.describe(worked_out(PAGE[kind]))["layer"][-1]
                if kind == "boxplot":
                    layer = plot_drawing.describe(worked_out(PAGE[kind]))["layer"][-2]
                found = []
                for channel in ("x", "y"):
                    axis = layer["encoding"][channel]["axis"]
                    found.append(axis["values"] if axis else None)
                self.assertEqual(tuple(found), both)

    def test_an_axis_holds_every_number_and_never_passes_0_for_nothing(self):
        for low, high in ((0, 0), (7, 7), (0.001, 0.0013), (-3, -1), (-5, 0), (0, 9), (1e6, 5e6),
                          (999999, 1000001), (10 ** 20, 10 ** 20), (-0.5, 1200.25)):
            with self.subTest(low=low, high=high):
                axis = plot_drawing._axis(low, high, room=300, below=True)
                self.assertLessEqual(axis.low, low)
                self.assertGreaterEqual(axis.high, high)
                self.assertGreater(axis.high, axis.low)
                self.assertGreaterEqual(len(axis.ticks), 2)
                self.assertLessEqual(len(axis.ticks), 9)
                if low >= 0:
                    self.assertGreaterEqual(axis.low, 0)

    def test_a_label_goes_on_to_another_line_and_loses_nothing(self):
        lines = plot_drawing._lines(LONG, 150)
        self.assertEqual(squeezed("".join(lines)), squeezed(LONG))
        for line in lines:
            self.assertLessEqual(plot_drawing._wide(line), 150)
        self.assertEqual(plot_drawing._lines("one\ttwo\x07", 150), ["one two"])
        self.assertEqual(plot_drawing._lines(None, 150), [])

    def test_a_setting_the_owner_has_now_settled_stops_the_code(self):
        fitted = worked_out(PAGE["scatter"].replace("---", "line: best fit\n---"))
        plot_drawing.describe(fitted)
        for plot in (fitted, worked_out(PAGE["stemleaf"])):
            settled = dict(plot, leftOut=[])
            with self.subTest(plot["type"]), self.assertRaises(plots.NotBuilt):
                plot_drawing.describe(settled)
        with self.assertRaises(plots.NotBuilt):
            plot_drawing.describe({"type": "normal"})

    def test_a_picture_that_waits_for_the_owner_is_never_a_job(self):
        """The line of best fit and the key are not drawn yet, so a build cannot
        place such a picture by accident. Nothing else is refused."""
        fitted = worked_out(PAGE["scatter"].replace("---", "line: best fit\n---"))
        for plot in (fitted, worked_out(PAGE["stemleaf"])):
            with self.subTest(plot["type"]), self.assertRaises(plots.NotBuilt):
                plot_drawing.job(plot, 1)
        for kind in ("histogram", "boxplot", "scatter", "residuals", "dotplot"):
            self.assertEqual(plot_drawing.job(worked_out(PAGE[kind]), 4)["id"], 4)

    def test_a_histograms_edges_have_no_more_decimals_than_they_need(self):
        for body, expected in (
                ("interval: 0.05\n---\n0.1, 100", ".0f"), ("interval: 0.1\n---\n0.1, 7.5", ".0f"),
                ("interval: 2.5\n---\n0, 9", ".1f"), ("interval: 0.1\n---\n0.1, 0.3", ".1f")):
            with self.subTest(body):
                layer = plot_drawing.describe(worked_out("type: histogram\n" + body))["layer"][-1]
                self.assertEqual(layer["encoding"]["x"]["axis"]["format"], expected)

    def test_a_drawing_is_kept_by_everything_it_shows(self):
        plot = worked_out(PAGE["histogram"])
        first = plot_drawing.job(plot, 1)
        self.assertEqual(first["engine"], "statplot")
        self.assertRegex(first["key"], r"^[0-9a-f]{64}$")
        self.assertEqual(plot_drawing.job(worked_out(PAGE["histogram"]), 9)["key"], first["key"])
        for other in (PAGE["histogram"].replace("52", "42"), PAGE["histogram"].replace("Minutes", "Hours")):
            self.assertNotEqual(plot_drawing.job(worked_out(other), 1)["key"], first["key"])


# ---- Reading a drawing back ---------------------------------------------------------

def local(element) -> str:
    return element.tag.split("}")[-1]


def moved(element) -> tuple:
    found = re.match(r"translate\(([-\d.e]+),([-\d.e]+)\)", element.get("transform") or "")
    return (float(found.group(1)), float(found.group(2))) if found else (0.0, 0.0)


class Drawing:
    """The marks of one SVG, and the axes to read them by."""

    def __init__(self, svg: str):
        self.root = ElementTree.fromstring(svg)
        self.across = None
        self.up = None
        for group in self.root.iter():
            if "role-axis" in (group.get("class") or "").split():
                self._read_axis(group)

    def _read_axis(self, group) -> None:
        inner = group[0]
        base = moved(inner)
        labels = []
        for text in inner.iter():
            if local(text) == "text":
                x, y = moved(text)
                value = float("".join(text.itertext()).replace("\u2212", "-").replace(",", ""))
                labels.append((value, base[0] + x, base[1] + y, text.get("text-anchor")))
        if not labels:
            return
        first, last = labels[0], labels[-1]
        if first[3] == "end":
            # The number stands 4 below its line, and Vega puts axes on the half.
            self.up = (first[0], first[2] - 4.5, last[0], last[2] - 4.5)
        else:
            self.across = (first[0], first[1] - 0.5, last[0], last[1] - 0.5)

    @staticmethod
    def _read(axis, place: float) -> float:
        value, at, other, other_at = axis
        return value + (place - at) * (other - value) / (other_at - at)

    def x(self, place: float) -> float:
        return self._read(self.across, place)

    def y(self, place: float) -> float:
        return self._read(self.up, place)

    def marks(self, name: str) -> list:
        for group in self.root.iter():
            if name + "_marks" in (group.get("class") or "").split():
                return list(group)
        return []

    def rectangles(self, name: str) -> list:
        """[(left, right, top, bottom)] in the drawing's own places."""
        found = []
        for path in self.marks(name):
            x, y, wide, tall = re.fullmatch(
                r"M([-\d.e]+),([-\d.e]+)h([-\d.e]+)v([-\d.e]+)h[-\d.e]+Z", path.get("d")).groups()
            left, top = float(x) + moved(path)[0], float(y) + moved(path)[1]
            found.append((left, left + float(wide), top, top + float(tall)))
        return found

    def rules(self, name: str) -> list:
        found = []
        for line in self.marks(name):
            x, y = moved(line)
            found.append((x, x + float(line.get("x2")), y, y + float(line.get("y2"))))
        return found

    def places(self, name: str) -> list:
        return [moved(mark) for mark in self.marks(name)]

    def discs(self) -> list:
        """[(x, y, radius painted, fill, stroke)] of every circle, in the order
        they are painted: a later one covers an earlier one."""
        found = []
        for group in self.root.iter():
            if "mark-symbol" not in (group.get("class") or "").split():
                continue
            for path in group:
                radius = float(re.match(r"M([-\d.e]+),0A", path.get("d")).group(1))
                stroke = path.get("stroke")
                if stroke not in (None, "none"):
                    radius += float(path.get("stroke-width")) / 2
                found.append(moved(path) + (radius, path.get("fill"), stroke))
        return found

    def words(self, name: str) -> list:
        return ["".join(text.itertext()) for text in self.marks(name)]


def node_of_22_or_later():
    node = shutil.which("node")
    if node is None:
        return False
    try:
        said = subprocess.run([node, "--version"], capture_output=True, text=True, timeout=60).stdout
    except (OSError, subprocess.SubprocessError):
        return False
    version = re.match(r"v(\d+)\.", said)
    return version is not None and int(version.group(1)) >= 22


class DrawingTests(unittest.TestCase):
    """Through figures.run_jobs, the helper and the engine, as a build does."""

    @classmethod
    def setUpClass(cls):
        use_the_repository()
        cls.drawn = {}
        carried = toolchain_paths.VENDOR_DIR / figures.PLOT_ENGINE / "vega.min.js"
        cls.missing = None
        if not carried.is_file():
            cls.missing = f"no Vega at {carried}"
        elif not node_of_22_or_later():
            cls.missing = "no node 22 or later on PATH"

    def setUp(self):
        if self.missing is not None:
            if os.environ.get("PLANTOIR_PLOT_ENGINE_REQUIRED"):
                self.fail(self.missing)
            self.skipTest(self.missing + "; verify.sh runs this inside the image")
        self.section = Path(tempfile.mkdtemp(prefix="plantoir-plot-drawing-"))
        self.addCleanup(shutil.rmtree, self.section, ignore_errors=True)
        (self.section / "package.json").write_text('{"type": "module"}\n', encoding="utf-8")
        rules_js = self.section.joinpath(*RULES_JS)
        rules_js.parent.mkdir(parents=True)
        shutil.copyfile(toolchain_paths.SUPPORT_DIR.joinpath(*RULES_JS), rules_js)

    def answers(self, bodies: list, command=None) -> list:
        jobs = []
        for number, body in enumerate(bodies, 1):
            # Not `job`, which refuses a stem-and-leaf plot until it has its key.
            jobs.append(plot_drawing.job_of(plot_drawing.describe(worked_out(body)), number))
        said = []
        results = figures.run_jobs(jobs, command or figures.helper_command(self.section), printer=said.append)
        self.assertEqual(said, [])
        return [results[job["id"]] for job in jobs]

    def drawings(self, bodies: list) -> list:
        svgs = []
        for answer in self.answers(bodies):
            self.assertTrue(answer["ok"], answer)
            svgs.append(answer["svg"])
        return svgs

    def near(self, found: list, expected: list, why=""):
        self.assertEqual(len(found), len(expected), why)
        for one, other in zip(found, expected):
            for value, wanted in zip(one, other):
                self.assertAlmostEqual(value, wanted, delta=1e-9 * max(1, abs(wanted)) * 1000, msg=why)

    def check(self, plot: dict, drawing: Drawing, why: str) -> None:
        numbers = plot["drawn"]
        kind = plot["type"]
        if kind == "histogram":
            expected = []
            for bar in numbers["bars"]:
                if bar["count"]:
                    expected.append((bar["from"], bar["to"], bar["count"], 0))
            found = []
            for left, right, top, bottom in drawing.rectangles("bars"):
                found.append((drawing.x(left), drawing.x(right), drawing.y(top), drawing.y(bottom)))
            self.near(found, expected, why)
        elif kind == "boxplot":
            self.check_boxes(numbers["boxes"], drawing, why)
        elif kind in ("scatter", "residuals"):
            found = []
            for x, y in drawing.places("points"):
                found.append((drawing.x(x), drawing.y(y)))
            self.near(found, numbers["points"], why)
        elif kind == "dotplot":
            stacks = {}
            for x, y in drawing.places("dots"):
                stacks.setdefault(round(x, 6), []).append(y)
            found = []
            for x in sorted(stacks):
                found.append((drawing.x(x), len(stacks[x])))
                self.assertEqual(len(set(stacks[x])), len(stacks[x]), "a dot is hidden behind another")
            self.near(found, numbers["stacks"], why)
        else:
            rows = {}
            for mark, stem in zip(drawing.marks("stems"), drawing.words("stems")):
                rows[moved(mark)[1]] = [int(stem), []]
            leaves = sorted(zip(drawing.places("leaves"), drawing.words("leaves")),
                            key=lambda pair: (pair[0][1], pair[0][0]))
            for (_, y), leaf in leaves:
                rows[y][1].append(int(leaf))
            self.assertEqual([rows[y] for y in sorted(rows)], numbers["stems"], why)

    def check_boxes(self, boxes: list, drawing: Drawing, why: str) -> None:
        expected, middles, lines, ends, outliers = [], [], [], [], []
        for box in boxes:
            expected.append((box["q1"], box["q3"]))
            middles.append((box["median"], box["median"]))
            low, high = box["whiskers"]
            lines += [(low, box["q1"]), (box["q3"], high)]
            ends += [(low, low), (high, high)]
            outliers += [(value,) for value in box["outliers"]]
        across = lambda parts: [(drawing.x(part[0]), drawing.x(part[1])) for part in parts]
        found = drawing.rectangles("boxes")
        self.near(across(found), expected, why)
        self.near(across(drawing.rules("medians")), middles, why)
        self.near(across(drawing.rules("whiskers")), lines, why)
        self.near(across(drawing.rules("whiskerEnds")), ends, why)
        self.near([(drawing.x(x),) for x, _ in drawing.places("outliers")], outliers, why)
        # The first is at the top, and each line runs through the middle of its box.
        tops = [part[2] for part in found]
        self.assertEqual(tops, sorted(tops), why)
        for index, part in enumerate(found):
            self.assertAlmostEqual(drawing.rules("whiskers")[2 * index][2], (part[2] + part[3]) / 2)

    def test_every_kind_shows_exactly_the_numbers_worked_out(self):
        cases = list(PAGE.items()) + list(AWKWARD.items())
        svgs = self.drawings([body for _, body in cases])
        for (name, body), svg in zip(cases, svgs):
            with self.subTest(name):
                self.check(worked_out(body), Drawing(svg), name)

    def seen(self, drawing: Drawing, name: str) -> int:
        """How many dots are wholly in the dots' own colour once everything has
        been painted: at the middle and round the edge, the last thing painted
        there is a dot, never the page's colour."""
        painted = drawing.discs()
        count = 0
        for x, y in drawing.places(name):
            places = [(x, y)]
            for eighth in range(8):
                angle = eighth * math.pi / 4
                places.append((x + 2 * math.cos(angle), y + 2 * math.sin(angle)))
            whole = True
            for across, down in places:
                top = None
                for centre, middle, radius, fill, stroke in painted:
                    away = math.hypot(across - centre, down - middle)
                    if away <= radius:
                        # The outline is the last 1.5 of the circle.
                        top = stroke if stroke and away > radius - 1.5 else fill
                whole = whole and top == plot_drawing.COLOUR
            if whole:
                count += 1
        return count

    def test_no_point_is_hidden_however_close_they_stand(self):
        names = {"scatter": "points", "residuals": "points", "dotplot": "dots", "boxplot": "outliers"}
        svgs = self.drawings(list(DENSE.values()))
        for (kind, body), svg in zip(DENSE.items(), svgs):
            with self.subTest(kind):
                drawing = Drawing(svg)
                self.check(worked_out(body), drawing, kind)
                there = len(drawing.marks(names[kind]))
                self.assertGreater(there, 100)
                self.assertEqual(self.seen(drawing, names[kind]), there)

    def test_an_outline_never_rubs_out_a_line(self):
        """The whiskers, and the line at 0, are painted after every outline."""
        for kind in ("residuals", "boxplot"):
            with self.subTest(kind):
                layers = plot_drawing.describe(worked_out(DENSE[kind]))["layer"]
                lines, papers = [], []
                for index, layer in enumerate(layers):
                    if layer["mark"]["type"] == "rule":
                        lines.append(index)
                    if plot_drawing.PAPER in (layer["mark"]["color"], layer["mark"].get("stroke")):
                        papers.append(index)
                self.assertTrue(papers)
                self.assertLess(max(papers), min(lines))

    def test_the_pages_box_plot_by_hand(self):
        """15 and 28 (ruling 232.7), never Vega-Lite's 16 and 26.5; the line
        stops at 31 and 52 is a point of its own (232.8)."""
        drawing = Drawing(self.drawings([PAGE["boxplot"]])[0])
        bus, walking = drawing.rectangles("boxes")
        self.near([(drawing.x(bus[0]), drawing.x(bus[1])), (drawing.x(walking[0]), drawing.x(walking[1]))],
                  [(15, 28), (6.5, 13.5)])
        self.near([(drawing.x(x),) for x, _ in drawing.places("outliers")], [(52,)])
        self.near([(drawing.x(drawing.rules("whiskers")[1][1]),)], [(31,)])
        self.assertEqual(drawing.words("names"), ["Bus", "Walking"])

    def test_the_words_are_there_as_text(self):
        svgs = self.drawings([PAGE["histogram"], PAGE["residuals"], AWKWARD["stems of two digits"]])
        first, second, third = [Drawing(svg) for svg in svgs]
        self.assertEqual((first.words("title"), first.words("xLabel"), first.words("yLabel")),
                         (["Getting to school"], ["Minutes"], ["Students"]))
        self.assertEqual(second.words("yLabel"), ["Residual"])
        self.near([(second.y(second.rules("zero")[0][2]),)], [(0,)])
        self.assertEqual((third.words("title"), third.words("xLabel"), third.words("yLabel")),
                         ([], ["Below"], ["Beside"]))

    def test_the_same_plot_gives_the_same_bytes(self):
        """In another process, and after other plots in the same one."""
        bodies = list(PAGE.values())
        first = self.drawings(bodies)
        again = self.drawings(list(AWKWARD.values()) + bodies[::-1])
        self.assertEqual(first, again[len(AWKWARD):][::-1])

    def test_one_of_each_kind_byte_for_byte(self):
        """scripts/testdata/plot-drawing: drawn once, looked at, and its numbers
        checked by hand. When a drawing is meant to change, draw them again:
        PLANTOIR_WRITE_PLOT_DRAWINGS=1 python3 -B scripts/test_plot_drawing.py"""
        for kind, svg in zip(PAGE, self.drawings(list(PAGE.values()))):
            kept = GOLDENS / f"{kind}.svg"
            if os.environ.get("PLANTOIR_WRITE_PLOT_DRAWINGS"):
                kept.parent.mkdir(parents=True, exist_ok=True)
                kept.write_text(svg + "\n", encoding="utf-8", newline="\n")
            with self.subTest(kind):
                self.assertEqual(svg, kept.read_text(encoding="utf-8").rstrip("\n"))

    def test_hostile_words_are_drawn_as_the_words_they_are(self):
        bodies, expected = [], []
        for kind, body in PAGE.items():
            for words in HOSTILE:
                bodies.append(with_words(body, words))
                expected.append((kind, words))
        for (kind, words), svg in zip(expected, self.drawings(bodies)):
            with self.subTest(kind=kind, words=words[:40]):
                drawing = Drawing(svg)
                for name in ("title", "xLabel", "yLabel"):
                    self.assertEqual(squeezed("".join(drawing.words(name))), squeezed(words))
                if kind == "boxplot":
                    self.assertEqual([squeezed(name) for name in drawing.words("names")],
                                     [squeezed(words), squeezed("B " + words)])
                self.check_safe(drawing, svg)

    def check_safe(self, drawing: Drawing, svg: str) -> None:
        self.assertNotIn("<script", svg.lower())
        for element in drawing.root.iter():
            self.assertIn(local(element), ("svg", "g", "path", "line", "text", "tspan"))
            for name, value in element.attrib.items():
                self.assertNotIn("href", name)
                self.assertFalse(name.lower().startswith("on"), name)
                self.assertNotIn("http", value)
                self.assertNotIn("url(", value)

    def test_nothing_in_a_drawing_points_outside_it_or_is_fixed_black(self):
        for name, svg in zip(PAGE, self.drawings(list(PAGE.values()))):
            with self.subTest(name):
                self.check_safe(Drawing(svg), svg)
                # The two names every SVG file declares are not addresses.
                bare = svg.replace('xmlns="http://www.w3.org/2000/svg"', "")
                bare = bare.replace('xmlns:xlink="http://www.w3.org/1999/xlink"', "")
                self.assertNotIn("http", bare)
                for colour in re.findall(r'(?:fill|stroke)="([^"]*)"', svg):
                    self.assertTrue(colour == "none" or "var(--" in colour, colour)
                self.assertNotIn("aria-label", svg)

    def test_a_plot_that_cannot_be_drawn_is_a_code(self):
        helper = figures.helper_command(self.section)
        good = plot_drawing.job(worked_out(PAGE["dotplot"]), 1)
        outside = {"id": 2, "engine": "statplot", "body": json.dumps(
            {"data": {"url": "https://example.org/a.csv"}, "mark": "point", "encoding": {}})}
        broken = {"id": 3, "engine": "statplot", "body": "{"}
        results = figures.run_jobs([outside, broken, good], helper, printer=lambda _: None)
        self.assertEqual([results[2]["reason"], results[3]["reason"]], ["drawingStopped", "drawingStopped"])
        self.assertTrue(results[1]["ok"], "the plot after a failed one is drawn")
        at = helper.index("--plot-engine")
        empty = helper[:at + 1] + [str(self.section)] + helper[at + 2:]
        self.assertEqual(self.answers([PAGE["dotplot"]], empty)[0]["reason"], "engineMissing")
        self.assertIn("engineMissing", figures.NOT_CACHED)


if __name__ == "__main__":
    unittest.main()
