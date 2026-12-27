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
    "stemleaf": "type: stemleaf\ntitle: Getting to school\nunit: minutes\n---\n" + BUS,
    "bestfit": ("type: scatter\ntitle: Study and marks\nxLabel: Hours of study\nyLabel: Mark\nline: best fit\n---\n"
                + PAIRS),
    "polygon": ("type: histogram\ntitle: Getting to school\nxLabel: Minutes\nyLabel: Students\ninterval: 10\n"
                "polygon: yes\n---\n" + BUS),
    "normal": ("type: normal\ntitle: Seedlings\nxLabel: Height of a seedling (cm)\nmean: 32\n"
               "standard deviation: 10.2\nshade: 24 to 38"),
    "bar": "type: bar\ntitle: Getting to school\nyLabel: Students\n---\nBus: 11\nWalk: 9\nCar: 5\nBike: 3",
    "sidebyside": ("type: bar\ntitle: Getting to school\nyLabel: Students\nbars: Bus, Walk, Car\n---\n"
                   "Grade 9: 11, 9, 5\nGrade 12: 6, 4, 10"),
    "stacked": ("type: bar\ntitle: Getting to school\nyLabel: Percent\nbars: Bus, Walk, Car\nstacked: yes\n---\n"
                "Grade 9: 11, 9, 5\nGrade 12: 6, 4, 10"),
    "probability": ("type: probability\nxLabel: Heads in 4 tosses\nyLabel: Probability\n---\n"
                    "0: 1/16\n1: 4/16\n2: 6/16\n3: 4/16\n4: 1/16"),
}

# Six bars in each group, as page twenty-five drew them (ruling 239.6).
SIX = ("type: bar\ntitle: Getting to school\nyLabel: Students\nbars: Bus, Walk, Car, Bike, Train, Skateboard\n---\n"
       "Grade 9: 11, 9, 5, 3, 6, 4\nGrade 12: 6, 4, 10, 2, 5, 7")
SIX_STACKED = SIX.replace("Students", "Percent").replace("\n---", "\nstacked: yes\n---")

WIDEST = {"Monday": 3940, "Tuesday": 4052, "Wednesday": 5553, "Thursday": 4598, "September": 5215,
          "Skateboard": 5419, "Mathematics": 6316, "Walking": 4028, "Grade 12": 4265}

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
    "a line that falls": "type: scatter\nline: best fit\n---\n-3, 9.5\n0, 2\n8, -40",
    "a line past the numbers on the axis": "type: scatter\nline: best fit\n---\n0, 0\n10, 100",
    "a polygon in tenths": "type: histogram\ninterval: 0.1\npolygon: yes\n---\n0.1, 0.2, 0.3, 0.7",
    "a polygon of one bar": "type: histogram\ninterval: 5\npolygon: yes\n---\n12, 13",
    "nothing shaded": "type: normal\nmean: 0\nstandard deviation: 1",
    "shaded below": "type: normal\nmean: 100\nstandard deviation: 15\nshade: below 85",
    "shaded above": "type: normal\nmean: -4.5\nstandard deviation: 0.25\nshade: above -4.25",
    "shaded past the end of the curve": "type: normal\nmean: 32\nstandard deviation: 10.2\nshade: 38 to 500",
    "one bar in tenths": "type: bar\n---\nBus: 2.5",
    "the school days": "type: bar\nxLabel: Day\n---\nMonday: 14\nTuesday: 9\nWednesday: 12\nThursday: 8\nFriday: 17",
    "six in a group": SIX,
    "six in a stack": SIX_STACKED,
    "a bar of nothing": "type: bar\n---\nBus: 11\nWalk: 0\nCar: 5",
    "three groups in thirds": "type: bar\nbars: Yes, No\nstacked: yes\n---\nA: 1, 2\nB: 0, 3\nC: 5, 5",
    "thousands of students": "type: bar\nbars: Bus, Walk, Car\n---\nLakefield: 1200, 850, 1\nNorwood: 90, 3, 1640",
    "chances out of order": "type: probability\n---\n2: 1/3\n0: 1/6\n1: 0\n-1: 0.5",
    "chances by halves": "type: probability\n---\n0.5: 1/2\n1: 1/4\n1.5: 1/4",
    "one chance": "type: probability\n---\n3: 1",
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


def in_a_name(words: str) -> str:
    """`words` as the name of one bar in `bars:`, where a comma ends a name."""
    return words.replace(",", "")


def with_words(body: str, words: str) -> str:
    """`body` with its title and both labels, a box plot's names, a bar chart's
    names and the unit of a stem-and-leaf plot, `words`."""
    settings, _, data = body.partition("---\n")
    kept = [line for line in settings.splitlines()
            if line.split(":")[0] not in ("title", "xLabel", "yLabel", "unit", "bars")]
    for name in ("title", "xLabel", "yLabel"):
        kept.append(f"{name}: {words}")
    if "type: boxplot" in kept:
        data = f"{words}: {BUS}\nB {words}: 1, 2, 3"
    if "type: bar" in kept and "bars: " in settings:
        kept.append(f"bars: {in_a_name(words)}, B {in_a_name(words)}, Car")
        data = f"{words}: 11, 9, 5\nB {words}: 6, 4, 10"
    elif "type: bar" in kept:
        data = f"{words}: 11\nB {words}: 9"
    if "type: stemleaf" in kept:
        kept.append(f"unit: {words}")
    return "\n".join(kept) + ("\n---\n" + data if data else "")


def squeezed(text: str) -> str:
    return re.sub(r"\s+", "", text)


class HandedOverTests(unittest.TestCase):

    def test_what_plots_works_out_can_be_drawn(self):
        """Every case the contract gives of what is handed to the drawing, and
        every kind it has."""
        use_the_repository()
        for case in contracts.section("shared-rules", "plotFences", "workedOut", "cases"):
            with self.subTest(case["name"]):
                self.assertTrue(plot_drawing.job(worked_out(case["body"]), 1)["key"])
        kinds = [kind["type"] for kind in contracts.section("shared-rules", "plotFences", "kinds")]
        self.assertEqual(sorted(kinds), sorted(plot_drawing._DESCRIBE))

    def test_a_bar_chart_from_a_file_is_the_one_typed(self):
        use_the_repository()
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, "Survey.csv").write_text("How\nBus\nWalking\nBus\n\nBus\n", encoding="utf-8")
            read = plots.work_out("type: bar\nfile: Survey.csv\ncolumn: How\nyLabel: Students", "Lesson.md", folder)
        self.assertEqual(plot_drawing.describe(read),
                         plot_drawing.describe(worked_out("type: bar\nyLabel: Students\n---\nBus: 3\nWalking: 1")))


    def test_two_groups_from_a_file_are_the_ones_typed(self):
        """The page's survey: 45 students in two grades (ruling 239.8)."""
        use_the_repository()
        rows = ["Student,Grade,How"]
        for grade, counts in (("Grade 9", (11, 9, 5)), ("Grade 12", (6, 4, 10))):
            for how, count in zip(("Bus", "Walk", "Car"), counts):
                rows += [f"{len(rows) + index},{grade},{how}" for index in range(count)]
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, "Commute Survey.csv").write_text("\n".join(rows) + "\n", encoding="utf-8")
            for typed in ("sidebyside", "stacked"):
                settings, _, _ = PAGE[typed].partition("\n---\n")
                body = settings.replace("bars: Bus, Walk, Car", "file: Commute Survey.csv\ncolumn: How\ngroupColumn: Grade")
                read = plots.work_out(body, "Lesson.md", folder)
                self.assertEqual(plot_drawing.describe(read), plot_drawing.describe(worked_out(PAGE[typed])), typed)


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
                        self.assertIn(thing, ("rect", "rule", "text", "circle", "line", "area"))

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
                    typed = {"boxplot": 5, "stemleaf": 4, "bar": 5, "sidebyside": 7, "stacked": 7}.get(kind, 3)
                    if typed == 7 and "," in words:
                        self.assertEqual(squeezed("".join(held)).count(squeezed(in_a_name(words))), 2)
                        typed = 5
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

    def test_the_axes_of_the_two_pages(self):
        """The numbers written along each axis are the ones pages seventeen and
        twenty-two drew, and `axes` gives the first and the last of them."""
        expected = {
            "histogram": ([10, 20, 30, 40, 50, 60], [0, 2, 4, 6]),
            "boxplot": ([0, 10, 20, 30, 40, 50, 60], None),
            "scatter": ([0, 2, 4, 6, 8, 10], [40, 50, 60, 70, 80, 90]),
            "residuals": ([0, 2, 4, 6, 8, 10], [-6, -4, -2, 0, 2, 4, 6]),
            "dotplot": ([4, 5, 6, 7, 8, 9, 10], None),
            "stemleaf": (None, None),
            "bestfit": ([0, 2, 4, 6, 8, 10], [40, 50, 60, 70, 80, 90]),
            "polygon": ([0, 10, 20, 30, 40, 50, 60, 70], [0, 2, 4, 6]),
            "normal": ([12, 22, 32, 42, 52], None),
            "bar": (None, [0, 4, 8, 12]),
            "sidebyside": (None, [0, 4, 8, 12]),
            "stacked": (None, [0, 25, 50, 75, 100]),
            "probability": ([0, 1, 2, 3, 4], [0, 0.1, 0.2, 0.3, 0.4]),
        }
        self.assertEqual(list(expected), list(PAGE))
        for kind, (across, up) in expected.items():
            with self.subTest(kind):
                plot = worked_out(PAGE[kind])
                found = {"x": None, "y": None}
                for layer in plot_drawing.describe(plot)["layer"]:
                    for channel in found:
                        axis = layer["encoding"][channel].get("axis")
                        if axis:
                            self.assertIn(found[channel], (None, axis["values"]))
                            found[channel] = axis["values"]
                self.assertEqual((found["x"], found["y"]), (across, up))
                self.assertEqual(plot_drawing.axes(plot), {
                    "x": [across[0], across[-1]] if across else None, "y": [up[0], up[-1]] if up else None})

    def test_the_lettering_is_the_contracts(self):
        """Every number, label, name and key. The title is larger, and so are
        the digits of a stem-and-leaf plot."""
        size = contracts.section("shared-rules", "plotFences", "look", "lettering", "size")
        larger = {"title": plot_drawing.TITLE, "stems": 15, "leaves": 15}
        for kind, body in PAGE.items():
            for layer in plot_drawing.describe(worked_out(body))["layer"]:
                with self.subTest(kind=kind, part=layer["name"]):
                    if layer["mark"]["type"] == "text":
                        self.assertEqual(layer["mark"]["fontSize"], larger.get(layer["name"], size))
                    for channel in ("x", "y"):
                        axis = layer["encoding"].get(channel, {}).get("axis")
                        if axis:
                            self.assertEqual(axis["labelFontSize"], size)

    def test_lines_of_words_stand_clear_of_one_another(self):
        """Above and below the plot, with long words too: no line reaches into
        the next, or past the edge of the drawing."""
        for kind, body in PAGE.items():
            for words in ("Minutes", LONG):
                with self.subTest(kind=kind, words=words[:10]):
                    description = plot_drawing.describe(worked_out(with_words(body, words)))
                    bottom = description["height"] + description["padding"]["bottom"]
                    lines = []
                    for layer in description["layer"]:
                        if layer["name"] in ("title", "xLabel", "key"):
                            mark = layer["mark"]
                            for index in range(len(layer["data"]["values"][0]["words"])):
                                at = layer["encoding"]["y"]["value"] + index * mark["lineHeight"]
                                lines.append((at - 0.95 * mark["fontSize"], at + 0.25 * mark["fontSize"]))
                    lines.sort()
                    self.assertGreaterEqual(lines[0][0], -description["padding"]["top"])
                    self.assertLessEqual(lines[-1][1], bottom)
                    for one, other in zip(lines, lines[1:]):
                        self.assertLessEqual(one[1], other[0] + 0.01)

    def test_the_words_of_a_bar_chart_stand_clear_of_one_another(self):
        """The key is under the title and above the plot, on more lines when the
        names are long; the names of the groups are under the plot and above the
        label, each within its own place."""
        for kind in ("bar", "sidebyside", "stacked"):
            for words in ("Bus", "By the number 12 bus from Lakefield", LONG):
                with self.subTest(kind=kind, words=words[:10]):
                    description = plot_drawing.describe(worked_out(with_words(PAGE[kind], words)))
                    room = description["padding"]
                    lines, across = [], []
                    parts = {}
                    for layer in description["layer"]:
                        parts[layer["name"]] = layer
                        size = layer["mark"].get("fontSize")
                        if layer["name"] == "title":
                            count = len(layer["data"]["values"][0]["words"])
                            for index in range(count):
                                lines.append(layer["encoding"]["y"]["value"] + index * layer["mark"]["lineHeight"])
                        if layer["name"] == "barNames":
                            for row in layer["data"]["values"]:
                                for index, line in enumerate(row["words"]):
                                    across.append((row["y"] + index * plot_drawing.LINE, row["x"],
                                                   row["x"] + plot_drawing._wide(line, size)))
                    self.assertEqual("barNames" in parts, kind != "bar")
                    if across:
                        self.assertGreaterEqual(min(across)[0] - 13, max(lines) + 3, "the title is above the key")
                        self.assertLessEqual(max(across)[0] + 4, -8, "the key is above the plot")
                        for down, left, right in across:
                            self.assertGreaterEqual(left, -room["left"])
                            self.assertLessEqual(right, description["width"] + room["right"])
                        for one in across:
                            for other in across:
                                if one < other and abs(one[0] - other[0]) < plot_drawing.LINE:
                                    self.assertTrue(one[2] < other[1] or other[2] < one[1], (one, other))
                    names = parts["names"]
                    slot = description["width"] / len(names["data"]["values"])
                    most = 0
                    if names["mark"].get("angle"):
                        self.on_end(description, parts, words)
                        continue
                    for row in names["data"]["values"]:
                        most = max(most, len(row["words"]))
                        for line in row["words"]:
                            self.assertLess(plot_drawing._snug(line), slot)
                    first = names["encoding"]["y"]["value"]
                    self.assertGreaterEqual(first - 13, description["height"] + 4, "the marks under the axis")
                    last = first + (most - 1) * plot_drawing.LINE
                    self.assertLessEqual(last + 4, parts["xLabel"]["encoding"]["y"]["value"] - 11)

    def on_end(self, description: dict, parts: dict, words: str) -> None:
        """Names on end: every line is whole words, the lines of one name stand
        within its own place, and all end above the label."""
        names = parts["names"]
        slot = description["width"] / len(names["data"]["values"])
        self.assertEqual((names["mark"]["angle"], names["mark"]["align"]), (270, "right"))
        top = names["encoding"]["y"]["value"]
        self.assertGreaterEqual(top, description["height"] + 6, "the marks under the axis")
        whole = set(words.split()) | {"B"}
        for index, row in enumerate(names["data"]["values"]):
            middle = (index + 0.5) * slot
            self.assertAlmostEqual(row["across"] + (len(row["words"]) - 1) * plot_drawing.LINE / 2, middle, delta=0.01)
            self.assertLessEqual(len(row["words"]) * plot_drawing.LINE, slot)
            for line in row["words"]:
                self.assertLessEqual(set(line.split()), whole, "a word is broken")
                self.assertLessEqual(top + plot_drawing._wide(line), parts["xLabel"]["encoding"]["y"]["value"] - 11)

    def test_which_names_stand_on_end(self):
        """Ruling 239.7. All of them, or none, and no word is ever broken."""
        for case in contracts.section("shared-rules", "plotFences", "look", "namesUnderTheBars", "cases"):
            with self.subTest(case["name"]):
                plot = worked_out(case["body"])
                for layer in plot_drawing.describe(plot)["layer"]:
                    if layer["name"] == "names":
                        self.assertEqual(layer["mark"].get("angle") == 270, case["onEnd"])
                        for row, group in zip(layer["data"]["values"], plot["drawn"]["groups"]):
                            self.assertEqual(" ".join(row["words"]), group["name"])

    def test_the_tight_measure_is_no_narrower_than_the_fonts(self):
        """In thousandths of the size, each word's width in the widest of the
        body fonts Plantoir offers (support/fonts), measured 2026-12-25."""
        for word, widest in WIDEST.items():
            self.assertGreaterEqual(plot_drawing._snug(word, 1000), widest, word)
            self.assertLessEqual(plot_drawing._snug(word, 1000), widest * 1.12, word)

    def test_the_bars_of_a_group_differ_with_no_colour(self):
        """Solid, slanted lines, pale: in every group, and in the key in the
        same order. On paper --secondary is black, so no two may be one look."""
        self.assertEqual(len({plot_drawing.COLOUR, plot_drawing.PAPER, plot_drawing.WASH}), 3)
        for kind in ("sidebyside", "stacked"):
            with self.subTest(kind):
                looks = {}
                for layer in plot_drawing.describe(worked_out(PAGE[kind]))["layer"]:
                    looks[layer["name"]] = layer
                for start, each in (("key", 1), ("bars", 2)):
                    for look, fill, edge in (("Solid", plot_drawing.COLOUR, plot_drawing.PAPER),
                                             ("Lined", plot_drawing.PAPER, plot_drawing.COLOUR),
                                             ("Pale", plot_drawing.WASH, plot_drawing.COLOUR)):
                        layer = looks[start + look]
                        self.assertEqual((layer["mark"]["color"], layer["mark"]["stroke"]), (fill, edge))
                        self.assertEqual(len(layer["data"]["values"]), each)
                    self.assertEqual(looks[start + "Lines"]["mark"]["color"], plot_drawing.COLOUR)
                    names = list(looks)
                    self.assertLess(names.index(start + "Lined"), names.index(start + "Lines"))

    def test_there_is_a_look_for_every_bar_a_group_may_have(self):
        """Six (ruling 239.6), in the contract's order. The four with the page's
        own colour behind them are told apart by which way their lines run."""
        most = contracts.section("shared-rules", "plotFences", "twoGroups", "mostBars", "most")
        self.assertEqual([look[0] for look in plot_drawing.LOOKS],
                         ["Solid", "Lined", "Pale", "Back", "Level", "Crossed"])
        self.assertEqual(len(plot_drawing.LOOKS), most)
        plot = worked_out(SIX)
        plot["drawn"]["names"].append("One more")
        for group in plot["drawn"]["groups"]:
            group["heights"].append(1)
        with self.assertRaises(plots.NotBuilt):
            plot_drawing.describe(plot)
        for body in (SIX, SIX_STACKED):
            ways = {}
            for layer in plot_drawing.describe(worked_out(body))["layer"]:
                if layer["mark"]["type"] == "rule" and layer["name"].endswith("Lines"):
                    self.assertEqual(layer["mark"]["color"], plot_drawing.COLOUR)
                    found = set()
                    for line in layer["data"]["values"]:
                        across, down = line["toX"] - line["x"], line["toY"] - line["y"]
                        found.add("level" if abs(down) < 0.001 else "back" if across * down > 0 else "slant")
                    ways[layer["name"]] = found
            wanted = {}
            for start in ("key", "bars"):
                wanted.update({start + "Lines": {"slant"}, start + "BackLines": {"back"},
                               start + "LevelLines": {"level"}, start + "CrossedLines": {"slant", "back"}})
            self.assertEqual(ways, wanted)

    def test_the_numbers_under_a_probability_histogram(self):
        """Each value while they fit, then every 2nd, 5th, 10th and so on."""
        for values, expected in ((range(2, 13), list(range(2, 13))), (range(0, 41), list(range(0, 41, 5))),
                                 (range(1, 61), list(range(5, 61, 5))), ([0.5, 1.5, 2.5], [0.5, 1.5, 2.5]),
                                 ([3], [3]), ([1234567, 1234568, 1234569, 1234570, 1234571, 1234572, 1234573],
                                              [1234568, 1234570, 1234572]), ([7, 6, 5], [5, 6, 7])):
            with self.subTest(values=values):
                rows = "\n".join(f"{value}: 0.1" for value in values)
                description = plot_drawing.describe(worked_out("type: probability\n---\n" + rows))
                axis = description["layer"][-1]["encoding"]["x"]
                self.assertEqual(axis["axis"]["values"], expected)
                low, high = axis["scale"]["domain"]
                self.assertEqual((low, high), (min(values) - 0.5, max(values) + 0.5))

    def test_the_numbers_under_a_curve(self):
        """The mean is in the middle, with round steps to each side of it, and
        fewer of them when they are wide."""
        for mean, deviation, expected in (
                ("0", "1", [-2, -1, 0, 1, 2]), ("100", "15", [60, 80, 100, 120, 140]),
                ("32.5", "10.2", [12.5, 22.5, 32.5, 42.5, 52.5]), ("0.3", "0.02", [0.26, 0.28, 0.3, 0.32, 0.34]),
                ("1234567.25", "1", [1234565.25, 1234567.25, 1234569.25]),
                ("5000000000000.123456", "1", [5000000000000.123456])):
            with self.subTest(mean=mean, deviation=deviation):
                plot = worked_out(f"type: normal\nmean: {mean}\nstandard deviation: {deviation}")
                axis = plot_drawing.describe(plot)["layer"][-1]["encoding"]["x"]
                self.assertEqual(axis["axis"]["values"], expected)
                low, high = axis["scale"]["domain"]
                self.assertAlmostEqual(high - low, 6 * float(deviation), delta=0.01)
                widest = max(plot_drawing._wide(format(value, axis["axis"]["format"])) for value in expected)
                if len(expected) > 1:
                    step = (expected[1] - expected[0]) / (high - low) * plot_drawing.describe(plot)["width"]
                    self.assertGreaterEqual(step, widest)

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

    def test_a_picture_that_lacks_its_key_or_its_line_is_never_drawn(self):
        for kind, part in (("stemleaf", "key"), ("bestfit", "line")):
            plot = worked_out(PAGE[kind])
            lacking = dict(plot, drawn=dict(plot["drawn"]))
            if part == "line":
                lacking["drawn"]["line"] = {"slope": 1, "intercept": 0}
            else:
                del lacking["drawn"][part]
            with self.subTest(kind), self.assertRaises(KeyError):
                plot_drawing.job(lacking, 1)
        # Two names, and one height in each group.
        short = worked_out(PAGE["bar"])
        short["drawn"]["names"] = ["Bus", "Walk"]
        for plot in (short, {"type": "pie"}):
            with self.subTest(plot["type"]), self.assertRaises(plots.NotBuilt):
                plot_drawing.describe(plot)
        for kind, body in PAGE.items():
            self.assertEqual(plot_drawing.job(worked_out(body), 4)["id"], 4, kind)

    def test_the_axes_hold_both_ends_of_the_line_of_best_fit(self):
        """Up and down as well as across. An end a little past the last number
        lengthens the axis and writes no new number; a whole step past does."""
        for body in (PAGE["bestfit"], AWKWARD["a line that falls"], AWKWARD["a line past the numbers on the axis"]):
            plot = worked_out(body)
            line = plot["drawn"]["line"]
            encoding = plot_drawing.describe(plot)["layer"][-1]["encoding"]
            for channel, place in (("x", 0), ("y", 1)):
                low, high = encoding[channel]["scale"]["domain"]
                for end in (line["from"], line["to"]):
                    with self.subTest(body=body, channel=channel, end=end):
                        self.assertTrue(low <= end[place] <= high, (low, high))
        self.assertEqual(plot_drawing.axes(plot), {"x": [0, 15], "y": [0, 150]})
        self.assertEqual(encoding["x"]["scale"]["domain"], [-0.5, 15])
        axis = plot_drawing._axis(0, 10)
        self.assertEqual(axis.ticks, [0, 5, 10])
        longer = plot_drawing._holding(axis, -7, 14.5)
        self.assertEqual((longer.ticks, longer.low, longer.high), ([-5, 0, 5, 10], -7, 14.5))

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

    def path(self, name: str) -> list:
        """The corners of the one line or shape called `name`."""
        marks = self.marks(name)
        if len(marks) != 1:
            raise AssertionError(f"{len(marks)} of {name}")
        corners = re.fullmatch(r"M([-\d.e]+,[-\d.e]+(?:L[-\d.e]+,[-\d.e]+)*)Z?", marks[0].get("d")).group(1)
        base = moved(marks[0])
        found = []
        for corner in corners.split("L"):
            x, y = corner.split(",")
            found.append((base[0] + float(x), base[1] + float(y)))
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
            jobs.append(plot_drawing.job(worked_out(body), number))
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

    def near_on_a_path(self, found: list, expected: list, read, why="") -> None:
        """As `near`, for the corners of a path, which the engine writes to a
        thousandth of a place. `read` is the axis that gave the numbers."""
        self.assertEqual(len(found), len(expected), why)
        within = 0.0011 * abs(read(1) - read(0))
        for value, wanted in zip(found, expected):
            self.assertAlmostEqual(value, wanted, delta=within, msg=why)

    def check(self, plot: dict, drawing: Drawing, why: str) -> None:
        numbers = plot["drawn"]
        kind = plot["type"]
        if kind == "histogram" and numbers.get("polygon"):
            for read, which in ((drawing.x, 0), (drawing.y, 1)):
                wanted = [corner[which] for corner in numbers["polygon"]]
                self.near_on_a_path([read(corner[which]) for corner in drawing.path("polygon")], wanted, read, why)
                self.near([(read(corner[which]),) for corner in drawing.places("corners")],
                          [(one,) for one in wanted], why)
            self.assertEqual(drawing.marks("bars"), [], "the polygon is in place of the bars")
        elif kind == "normal":
            self.check_curve(numbers, drawing, why)
        elif kind == "bar":
            self.check_bars(numbers, drawing, why)
        elif kind == "probability":
            expected = []
            for bar in numbers["bars"]:
                if bar["height"]:
                    expected.append((bar["from"], bar["to"], bar["height"], 0))
            found = []
            for left, right, top, bottom in drawing.rectangles("bars"):
                if len(numbers["bars"]) > 1:
                    left, right = drawing.x(left), drawing.x(right)
                else:
                    left, right = numbers["bars"][0]["from"], numbers["bars"][0]["to"]
                found.append((left, right, drawing.y(top), drawing.y(bottom)))
            self.near(found, expected, why)
        elif kind == "histogram":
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
            line = numbers.get("line")
            self.assertEqual(len(drawing.marks("line")), 1 if line else 0)
            if line:
                left, right, start, end = drawing.rules("line")[0]
                self.near([(drawing.x(left), drawing.y(start)), (drawing.x(right), drawing.y(end))],
                          [line["from"], line["to"]], why)
                tall, wide = float(drawing.root.get("height")), float(drawing.root.get("width"))
                for x, y in ((left, start), (right, end)):
                    self.assertTrue(0 <= x <= wide and 0 <= y <= tall, why)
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
            self.assertEqual(drawing.words("key"), [numbers["key"]], why)

    def check_curve(self, numbers: dict, drawing: Drawing, why: str) -> None:
        mean, deviation = numbers["mean"], numbers["standardDeviation"]
        curve = drawing.path("curve")
        self.near_on_a_path([drawing.x(curve[0][0]), drawing.x(curve[-1][0])],
                            [mean - 3 * deviation, mean + 3 * deviation], drawing.x, why)
        peak = min(y for _, y in curve)
        # The bottom of the plot: its highest place is 1 of 1.08 parts.
        base = peak + plot_drawing.HEIGHT / 1.08
        on_the_curve = lambda x: math.exp(-((drawing.x(x) - mean) / deviation) ** 2 / 2)
        for x, y in curve:
            self.assertAlmostEqual((base - y) / (base - peak), on_the_curve(x), delta=2e-5, msg=why)
        if numbers["shade"] is None:
            self.assertEqual(drawing.marks("shade"), [], why)
            return
        shape = drawing.path("shade")
        top, bottom = shape[:len(shape) // 2], shape[len(shape) // 2:]
        for x, y in top:
            self.assertAlmostEqual((base - y) / (base - peak), on_the_curve(x), delta=2e-5, msg=why)
        self.assertEqual({round(y, 2) for _, y in bottom}, {round(base, 2)}, why)
        low, high = numbers["shade"]
        # An end that runs on, or lies past the curve, is the curve's own end.
        low = mean - 3 * deviation if low is None else max(low, mean - 3 * deviation)
        high = mean + 3 * deviation if high is None else min(high, mean + 3 * deviation)
        self.near_on_a_path([drawing.x(top[0][0]), drawing.x(top[-1][0])], [low, high], drawing.x, why)

    def check_bars(self, numbers: dict, drawing: Drawing, why: str) -> None:
        """Each look holds the bars of its own place in every group, and shows
        its height; the lines are inside their own bars; the name of a group is
        under the middle of it."""
        groups = numbers["groups"]
        middles = [x for x, _ in drawing.places("names")]
        slot = middles[1] - middles[0] if len(groups) > 1 else 10 ** 6
        reached = [0] * len(groups)
        edges = [[] for _ in groups]
        looks = ["barsSolid", "barsLined", "barsPale", "barsBack", "barsLevel", "barsCrossed"]
        for place, look in enumerate(looks):
            drawn = drawing.rectangles(look)
            for index, group in enumerate(groups):
                height = group["heights"][place] if place < len(group["heights"]) else 0
                if height == 0:
                    continue
                left, right, top, bottom = drawn.pop(0)
                self.assertTrue(abs((left + right) / 2 - middles[index]) < slot / 2, why)
                self.near([(drawing.y(top), drawing.y(bottom))],
                          [(reached[index] + height, reached[index])], why)
                edges[index].append((left, right))
                if numbers["stacked"]:
                    reached[index] += height
            self.assertEqual(drawn, [], why)
        for index, group in enumerate(groups):
            if numbers["stacked"]:
                self.assertEqual(len(set(edges[index])), 1, "one bar for each group")
                self.assertAlmostEqual(reached[index], 100, delta=1e-6)
            for one, other in zip(edges[index], edges[index][1:]):
                if not numbers["stacked"]:
                    self.assertAlmostEqual(one[1], other[0], delta=0.001, msg="they touch, in the order typed")
            if 0 not in group["heights"]:
                self.assertAlmostEqual((edges[index][0][0] + edges[index][-1][1]) / 2, middles[index], delta=0.001)
        for look, lines in (("barsLined", "barsLines"), ("barsBack", "barsBackLines"),
                            ("barsLevel", "barsLevelLines"), ("barsCrossed", "barsCrossedLines")):
            lined = drawing.rectangles(look)
            with_lines = set()
            for start, end, one, other in drawing.rules(lines):
                inside = []
                for index, (left, right, top, bottom) in enumerate(lined):
                    if (left - 0.01 <= min(start, end) < max(start, end) <= right + 0.01
                            and top - 0.01 <= min(one, other) <= max(one, other) <= bottom + 0.01):
                        inside.append(index)
                self.assertEqual(len(inside), 1, why)
                self.assertAlmostEqual(0 if look == "barsLevel" else abs(end - start), abs(one - other), delta=0.003,
                                       msg="level, or at 45 degrees")
                with_lines.update(inside)
            for index, (left, right, top, bottom) in enumerate(lined):
                if bottom - top > 10:
                    self.assertIn(index, with_lines, "a bar with no lines in it")
        self.assertEqual([squeezed(name) for name in drawing.words("names")],
                         [squeezed(group["name"]) for group in groups], why)
        self.assertEqual(drawing.words("barNames"), numbers["names"] or [], why)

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
                if kind == "stemleaf":
                    self.assertEqual(squeezed("".join(drawing.words("key"))), squeezed("1 | 2 means 12" + words))
                if kind in ("bar", "sidebyside", "stacked"):
                    self.assertEqual([squeezed(name) for name in drawing.words("names")],
                                     [squeezed(words), squeezed("B " + words)])
                if kind in ("sidebyside", "stacked"):
                    self.assertEqual([squeezed(name) for name in drawing.words("barNames")],
                                     [squeezed(in_a_name(words)), squeezed("B " + in_a_name(words)), "Car"])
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
