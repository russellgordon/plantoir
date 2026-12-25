#!/usr/bin/env python3
"""
Statistical plots (#1093): what the contract's own cases do not reach.

scripts/test_plots_contract.py runs every case in plotFences. Here: the shape
scripts/plots.py hands to the drawing step, the numbers worked out by hand for
awkward data, and that nothing waiting for the owner is ever built.

Stdlib only, no Node. Run with:

    python3 -B scripts/test_plots.py
"""
import json
import tempfile
import unittest
from fractions import Fraction
from pathlib import Path

import contracts
import plots
import toolchain_paths


def use_the_repository_contract():
    repo_contracts = Path(__file__).resolve().parent.parent / "contracts"
    if repo_contracts.is_dir():
        toolchain_paths.CONTRACTS_DIR = repo_contracts
    contracts.reset_cache()


def typed(body):
    return plots.work_out(body, "Lesson.md", "/nowhere")


class PlotsTestCase(unittest.TestCase):

    def setUp(self):
        use_the_repository_contract()

    def problem(self, body, expected):
        result = typed(body)
        self.assertEqual(result, {"state": "mistake", "type": result["type"], "problem": expected,
                                  "settings": result["settings"]})

    def waits(self, body, line):
        self.assertEqual(typed(body), {"state": "waits", "awaits": line, "body": body})


class TheShapeHandedToTheDrawingStep(PlotsTestCase):
    """The whole answer for one plot of each kind. The drawing step reads
    exactly this, so a change here is a change there."""

    def test_a_histogram(self):
        result = typed("type: histogram\ntitle: Quiz\nxLabel: Mark\nyLabel: Students\ninterval: 2.5\n---\n1, 2.5, 6")
        self.assertEqual(result, {
            "state": "plot", "type": "histogram", "title": "Quiz", "xLabel": "Mark", "yLabel": "Students",
            "file": None,
            "settings": {"type": "histogram", "title": "Quiz", "xLabel": "Mark", "yLabel": "Students",
                         "interval": "2.5"},
            "data": {"numbers": ["1", "2.5", "6"]},
            "drawn": {"interval": 2.5, "bars": [
                {"from": 0, "to": 2.5, "count": 1},
                {"from": 2.5, "to": 5, "count": 1},
                {"from": 5, "to": 7.5, "count": 1}], "polygon": None},
            "table": {"header": ["Mark"], "rows": [["1, 2.5, 6"]]},
            "leftOut": [],
        })

    def test_a_frequency_polygon(self):
        body = "type: histogram\ninterval: 0.1\npolygon: Yes\n---\n0.1, 0.3, 0.3"
        self.assertEqual(typed(body)["drawn"]["polygon"],
                         [[0.05, 0], [0.15, 1], [0.25, 0], [0.35, 2], [0.45, 0]])
        self.assertIsNone(typed(body.replace("Yes", "no"))["drawn"]["polygon"])
        # With no interval of the teacher's, the points stand on the one picked.
        self.assertEqual(typed("type: histogram\npolygon: yes\n---\n7, 7")["drawn"]["polygon"], [[6.5, 0], [7.5, 2], [8.5, 0]])

    def test_box_plots(self):
        result = typed("type: boxplot\n---\nBus: 0, 2, 4, 6, 8, 20\n1, 2")
        self.assertEqual(result, {
            "state": "plot", "type": "boxplot", "title": None, "xLabel": None, "yLabel": None, "file": None,
            "settings": {"type": "boxplot"},
            "data": {"groups": [{"name": "Bus", "numbers": ["0", "2", "4", "6", "8", "20"]},
                                {"name": None, "numbers": ["1", "2"]}]},
            "drawn": {"boxes": [
                {"name": "Bus", "q1": 2, "median": 5, "q3": 8, "fences": [-7, 17], "whiskers": [0, 8],
                 "outliers": [20]},
                {"name": None, "q1": 1, "median": 1.5, "q3": 2, "fences": [-0.5, 3.5], "whiskers": [1, 2],
                 "outliers": []}]},
            "table": {"header": [None, None], "rows": [["Bus", "0, 2, 4, 6, 8, 20"], [None, "1, 2"]]},
            "leftOut": [],
        })

    def test_box_plots_with_no_outliers(self):
        box = typed("type: boxplot\noutliers: no\n---\n0, 2, 4, 6, 8, 20")["drawn"]["boxes"][0]
        self.assertEqual((box["whiskers"], box["outliers"]), ([0, 20], []))

    def test_a_scatter_plot(self):
        body = "type: scatter\nxLabel: Hours\nyLabel: Mark\n---\n0, 1\n2, 2"
        result = typed(body)
        self.assertEqual(result["drawn"], {"points": [[0, 1], [2, 2]], "line": None})
        self.assertEqual(result["leftOut"], [])
        result = typed(body.replace("\n---", "\nline: best fit\n---"))
        # Past each end by a twentieth of the 2 between the points.
        self.assertEqual(result["drawn"], {"points": [[0, 1], [2, 2]], "line": {
            "slope": 0.5, "intercept": 1, "from": [-0.1, 0.95], "to": [2.1, 2.05]}})
        self.assertEqual(result["leftOut"], [])

    def test_a_residual_plot(self):
        # y = x + 4/3 by hand: the means are 1 and 7/3, and the slope is 2/2.
        result = typed("type: residuals\nxLabel: Hours\nyLabel: Residual\n---\n0, 1\n1, 3\n2, 3")
        points = result["drawn"].pop("points")
        self.assertEqual(result["drawn"], {})
        for point, expected in zip(points, [[0, -1 / 3], [1, 2 / 3], [2, -1 / 3]]):
            self.assertAlmostEqual(point[0], expected[0])
            self.assertAlmostEqual(point[1], expected[1])
        self.assertEqual(result["table"]["header"], ["Hours", None])
        self.assertEqual(result["leftOut"], ["residualHeading"])

    def test_residuals_of_points_on_a_line_are_exactly_0(self):
        result = typed("type: residuals\n---\n0.1, 0.3\n0.2, 0.6\n0.3, 0.9")
        self.assertEqual(result["drawn"]["points"], [[0.1, 0], [0.2, 0], [0.3, 0]])

    def test_a_dot_plot(self):
        result = typed("type: dotplot\n---\n3, 1.50, 1.5, −2")
        self.assertEqual(result["drawn"], {"stacks": [[-2, 1], [1.5, 2], [3, 1]]})
        self.assertEqual(result["table"]["rows"], [["3, 1.50, 1.5, −2"]])

    def test_a_stem_and_leaf_plot(self):
        result = typed("type: stemleaf\n---\n9, 12, 31, 12")
        self.assertEqual(result["drawn"], {"stems": [[0, [9]], [1, [2, 2]], [2, []], [3, [1]]],
                                           "key": "0 | 9 means 9"})
        self.assertEqual(result["leftOut"], [])

    def test_the_key_says_the_number_the_leaf_means(self):
        """In the decimal places the plot uses, exactly, however long; and the
        unit as typed, braces and all."""
        for numbers, expected in (("0, 12", "0 | 0 means 0"), ("0.05, 1", "0 | 5 means 0.05"),
                                  ("7.25, 7.3", "72 | 5 means 7.25"), ("9" * 50, "9" * 49 + " | 9 means " + "9" * 50)):
            with self.subTest(numbers=numbers):
                self.assertEqual(typed(f"type: stemleaf\n---\n{numbers}")["drawn"]["key"], expected)
        self.assertEqual(typed("type: stemleaf\nunit: {cm}\n---\n12")["drawn"]["key"], "1 | 2 means 12 {cm}")

    def test_a_normal_curve(self):
        result = typed("type: normal\nxLabel: Height (cm)\nmean: 32\nstandard deviation: 10.2\nshade: 38 to 24")
        self.assertEqual(result, {
            "state": "plot", "type": "normal", "title": None, "xLabel": "Height (cm)", "yLabel": None, "file": None,
            "settings": {"type": "normal", "xLabel": "Height (cm)", "mean": "32", "standard deviation": "10.2",
                         "shade": "38 to 24"},
            "data": None,
            "drawn": {"mean": 32, "standardDeviation": 10.2, "shade": [24, 38]},
            "table": None,
            "leftOut": [],
        })

    def test_a_bar_chart(self):
        result = typed("type: bar\nxLabel: How\nyLabel: Students\n---\nThe 9:00 bus: 11\nWalk: 4.50")
        self.assertEqual(result["data"], {"heights": [{"name": "The 9:00 bus", "numbers": ["11"]},
                                                      {"name": "Walk", "numbers": ["4.50"]}]})
        self.assertEqual(result["drawn"], {"names": None, "stacked": False, "groups": [
            {"name": "The 9:00 bus", "heights": [11]}, {"name": "Walk", "heights": [4.5]}]})
        self.assertEqual(result["table"], {"header": ["How", "Students"],
                                           "rows": [["The 9:00 bus", "11"], ["Walk", "4.50"]]})

    def test_groups_of_bars(self):
        body = "type: bar\nxLabel: Grade\nyLabel: Students\nbars: Bus, Walk\n---\nNine: 1, 2\nTen: 0.30, 0,"
        result = typed(body)
        self.assertEqual(result["drawn"], {"names": ["Bus", "Walk"], "stacked": False, "groups": [
            {"name": "Nine", "heights": [1, 2]}, {"name": "Ten", "heights": [0.3, 0]}]})
        self.assertEqual(result["table"], {"header": ["Grade", "Bus", "Walk"],
                                           "rows": [["Nine", "1", "2"], ["Ten", "0.30", "0"]]})
        stacked = typed(body.replace("bars:", "stacked: Yes\nbars:"))
        self.assertEqual(stacked["table"], result["table"])
        self.assertIs(stacked["drawn"]["stacked"], True)
        self.assertEqual(stacked["drawn"]["groups"][1]["heights"], [100, 0])
        self.assertIs(typed(body.replace("bars:", "stacked: no\nbars:"))["drawn"]["stacked"], False)

    def test_percents_are_exact_and_reach_100(self):
        settings = {"bars": "A, B, C", "stacked": "yes"}
        data = {"heights": [{"name": "Nine", "numbers": ["11", "9", "5"]}, {"name": "Ten", "numbers": ["0.1", "0.1", "0.1"]}]}
        nine, ten = plots._draw_bar(settings, data)["groups"]
        self.assertEqual(nine["heights"], [44, 36, 20])
        self.assertEqual(ten["heights"], [Fraction(100, 3)] * 3)

    def test_a_probability_histogram(self):
        """The bars are as wide as the two nearest values are apart, and stand
        in the order typed."""
        result = typed("type: probability\n---\n4: 1/4\n1: .5\n1.5: 0.25")
        self.assertEqual(result["data"], {"chances": [["4", "1/4"], ["1", ".5"], ["1.5", "0.25"]]})
        self.assertEqual(result["drawn"], {"bars": [{"value": 4, "from": 3.75, "to": 4.25, "height": 0.25},
                                                    {"value": 1, "from": 0.75, "to": 1.25, "height": 0.5},
                                                    {"value": 1.5, "from": 1.25, "to": 1.75, "height": 0.25}]})
        self.assertEqual(typed("type: probability\n---\n-3: 1")["drawn"]["bars"],
                         [{"value": -3, "from": -3.5, "to": -2.5, "height": 1}])

    def test_a_hidden_table_leaves_no_heading_owed(self):
        result = typed("type: residuals\ndata: hide\n---\n0, 1\n1, 3")
        self.assertIsNone(result["table"])
        self.assertEqual(result["leftOut"], [])

    def test_it_is_all_plain_data(self):
        for body in ("type: histogram\ninterval: 0.1\n---\n0.1, 0.3", "type: boxplot\n---\n1.1, 1.2",
                     "type: scatter\nline: best fit\n---\n0, 1\n3, 2", "type: residuals\n---\n0, 1\n3, 2",
                     "type: dotplot\n---\n0.1", "type: stemleaf\n---\n0.1",
                     "type: bar\n---\nBus: 0.1", "type: probability\n---\n0.1: 1/3",
                     "type: normal\nmean: 0.1\nstandard deviation: 0.2\nshade: below 0.3", "type: pie"):
            with self.subTest(body=body):
                result = typed(body)
                self.assertEqual(json.loads(json.dumps(result)), result)


class TheArithmeticByHand(PlotsTestCase):

    def box(self, *values):
        found = plots.box([Fraction(value) for value in values], "yes")
        return [found["q1"], found["median"], found["q3"]]

    def test_quartiles(self):
        self.assertEqual(self.box("7"), [7, 7, 7])
        self.assertEqual(self.box("9", "4"), [4, Fraction("6.5"), 9])
        self.assertEqual(self.box("5", "3", "1"), [1, 3, 5])
        self.assertEqual(self.box("1", "2", "3", "4", "5", "6", "7"), [2, 4, 6])
        self.assertEqual(self.box("1", "2", "3", "4", "5", "6", "7", "8"), [Fraction("2.5"), Fraction("4.5"), Fraction("6.5")])
        self.assertEqual(self.box("-8", "-6", "-3", "-1"), [-7, Fraction("-4.5"), -2])
        self.assertEqual(self.box("2", "2", "2", "9", "9"), [2, 2, 9])

    def test_a_limit_in_tenths_is_met_exactly(self):
        # Q1 0.1, Q3 0.3: the limit is 0.6, which binary decimals miss.
        found = plots.box([Fraction(value) for value in ("0", "0.1", "0.1", "0.2", "0.3", "0.6")], "yes")
        self.assertEqual(found["fences"], [Fraction("-0.2"), Fraction("0.6")])
        self.assertEqual(found["outliers"], [])

    def test_bars_below_0_and_one_number(self):
        self.assertEqual(plots.bars([Fraction(-20), Fraction("-0.5")], Fraction(10)), (-20, [1, 1]))
        self.assertEqual(plots.bars([Fraction(7)], Fraction(5)), (5, [1]))


    def test_the_interval_picked_is_the_smallest_with_ten_bars_or_fewer(self):
        """Held against every round number near it, far from 0 and close to
        it, and for numbers as long as one may be."""
        for texts in (("0", "9"), ("0", "9.99"), ("0", "10"), ("9", "10"), ("-3", "3"), ("-1000", "1"), ("99", "101"),
                      ("1000000", "1000000.3"), ("0.001", "0.002"), ("1", "3034363"), ("0", "9" * 50),
                      ("0", "0." + "0" * 47 + "1"), ("9" * 50, "9" * 49 + "8")):
            with self.subTest(texts=texts):
                values = [Fraction(text) for text in texts]
                picked = plots.round_interval(values)
                self.assertLessEqual(len(plots.bars(values, picked)[1]), 10)
                smaller = []
                for power in range(-55, 55):
                    for step in (1, 2, 5):
                        interval = step * Fraction(10) ** power
                        if picked / 1000 < interval < picked:
                            smaller.append(interval)
                self.assertGreaterEqual(len(smaller), 8)
                for interval in smaller:
                    self.assertGreater(len(plots.bars(values, interval)[1]), 10)

    def test_a_picked_interval_never_makes_too_many_bars(self):
        """The block that is refused with an interval of 5 is drawn without."""
        self.assertEqual(typed("type: histogram\ninterval: 5\n---\n12, 15171820")["problem"]["reason"], "tooManyParts")
        self.assertEqual(typed("type: histogram\n---\n12, 15171820")["drawn"]["interval"], 2000000)
        self.assertEqual(typed("type: histogram\ninterval:\n---\n7, 7")["drawn"]["interval"], 1)


class ReadingABlock(PlotsTestCase):

    def test_windows_line_ends(self):
        body = "type: boxplot\ntitle: Trips\n---\nBus: 1, 2\nCar: 3"
        self.assertEqual(typed(body.replace("\n", "\r\n")), typed(body))
        self.problem("type: dotplot\r\n---\r\n1, 2\r\nthree\r\n",
                     {"reason": "notANumber", "line": 4, "value": "three"})

    def test_capitals_do_not_matter_where_one_thing_can_be_meant(self):
        """A setting's name, and a word from a fixed list. `settings` has the
        name as the contract spells it, and the value as typed."""
        result = typed("TYPE: BoxPlot\nXLABEL: Minutes\nOutliers: No\nDATA: Hide\n---\nBus: 0, 2, 4, 6, 8, 20")
        self.assertEqual(result["type"], "boxplot")
        self.assertEqual(result["settings"], {"type": "BoxPlot", "xLabel": "Minutes", "outliers": "No", "data": "Hide"})
        self.assertEqual(result["xLabel"], "Minutes")
        self.assertEqual(result["drawn"]["boxes"][0]["whiskers"], [0, 20])
        self.assertIsNone(result["table"])
        self.assertIsNotNone(typed("type: scatter\nline: Best Fit\n---\n0, 1\n2, 2")["drawn"]["line"])

    def test_the_same_setting_in_two_spellings_is_there_twice(self):
        self.problem("type: dotplot\nxlabel: Mark\nxLabel: Mark\n---\n1",
                     {"reason": "settingTwice", "line": 3, "name": "xLabel"})

    def test_a_misspelt_word_is_never_guessed_at(self):
        self.problem("type: boxplot\nOutlier: no\n---\n1", {"reason": "unknownSetting", "line": 2, "name": "Outlier"})
        self.problem("type: Box Plot\n---\n1", {"reason": "unknownKind", "line": 1, "value": "Box Plot"})
        self.problem("type: boxplot\noutliers: Nope\n---\n1",
                     {"reason": "badValue", "line": 2, "name": "outliers", "value": "Nope"})

    def test_a_decimal_comma_is_two_numbers_or_a_mistake(self):
        """`1,5` for 1.5 cannot be told from two numbers in a list. In a point
        it can: there are three."""
        self.assertEqual(typed("type: dotplot\n---\n1,5")["drawn"]["stacks"], [[1, 1], [5, 1]])
        self.problem("type: scatter\n---\n1,5, 52", {"reason": "notAPair", "line": 3})

    def test_a_point_with_one_number_and_a_comma(self):
        self.problem("type: scatter\n---\n1, 52\n2,", {"reason": "notAPair", "line": 4})

    def test_what_is_not_a_number(self):
        for text in ("1.", "+5", "1e3", "5%", "$5", "1/2", "--5", "1 200", "nan", "inf", "٣"):
            with self.subTest(text=text):
                self.problem(f"type: dotplot\n---\n{text}", {"reason": "notANumber", "line": 3, "value": text})

    def test_a_number_nobody_types_is_a_mistake_and_no_error(self):
        for text in ("9" * 400, "9" * 5000, "0." + "1" * 5000):
            with self.subTest(length=len(text)):
                self.problem(f"type: dotplot\n---\n{text}", {"reason": "notANumber", "line": 3, "value": text})
                self.problem(f"type: histogram\ninterval: {text}\n---\n1",
                             {"reason": "badValue", "line": 2, "name": "interval", "value": text})
        self.assertEqual(typed("type: dotplot\n---\n" + "9" * 50)["state"], "plot")

    def test_a_column_and_an_empty_file(self):
        self.problem("type: dotplot\nfile:\ncolumn: Mark\n---\n1", {"reason": "settingMissing", "line": 3, "name": "file"})

    def test_a_bar_needs_a_name_and_a_number(self):
        for kind in ("bar", "probability"):
            for text in ("Bus", "Bus:", ": 11", "11", ":"):
                with self.subTest(kind=kind, text=text):
                    self.problem(f"type: {kind}\n---\n1: 1\n{text}", {"reason": "notABar", "line": 4})

    def test_the_bars_of_a_group(self):
        self.problem("type: bar\n---\nBus: 1\nNine: 1, 2",
                     {"reason": "barsNotNamed", "line": 4, "name": "Nine", "value": "2"})
        self.problem("type: bar\nbars: A, B\n---\nNine: 1, 2\nTen: 1, 2, 3",
                     {"reason": "barsDoNotMatch", "line": 5, "name": "Ten", "value": "3"})
        # What cannot be read as a number is said before how many there are.
        self.problem("type: bar\n---\nNine: 1, two", {"reason": "notANumber", "line": 3, "value": "two"})
        self.problem("type: bar\nbars: A, B, C\n---\nNine: 1, , 2, 4", {"reason": "notANumber", "line": 4, "value": ""})
        self.problem("type: dotplot\nbars: A\n---\n1", {"reason": "settingNotForThisKind", "line": 2, "name": "bars"})

    def test_a_fraction_is_two_whole_numbers_and_only_a_probability(self):
        for text in ("1.5/4", "1/4.5", "-1/4", "1/", "/4", "1/2/3", "50%", "1, 2", "1/" + "9" * 49):
            with self.subTest(text=text):
                self.problem(f"type: probability\n---\n0: {text}", {"reason": "notANumber", "line": 3, "value": text})
        self.problem("type: probability\n---\n1/2: 1/2", {"reason": "notANumber", "line": 3, "value": "1/2"})
        self.problem("type: normal\nmean: 1/2\nstandard deviation: 1",
                     {"reason": "badValue", "line": 2, "name": "mean", "value": "1/2"})

    def test_a_probability_histogram_is_never_from_a_file(self):
        """It is not asked for a column it could not use."""
        self.problem("type: probability\nfile: a.csv", {"reason": "settingNotForThisKind", "line": 2, "name": "file"})
        self.problem("type: probability\ncolumn: A", {"reason": "settingNotForThisKind", "line": 2, "name": "column"})

    def test_a_group_with_no_numbers(self):
        self.problem("type: boxplot\n---\nBus:", {"reason": "notANumber", "line": 3, "value": ""})

    def test_the_first_mistake_by_line(self):
        self.problem("type: stemleaf\n---\n4, -3\nten", {"reason": "negativeInStemAndLeaf", "line": 3, "value": "-3"})
        self.problem("type: stemleaf\n---\nten\n4, −3", {"reason": "notANumber", "line": 3, "value": "ten"})
        self.problem("type: residuals\n---\n2, 1\n2, x", {"reason": "notANumber", "line": 4, "value": "x"})

    def test_the_same_first_number_matters_only_to_a_line(self):
        self.assertEqual(typed("type: scatter\n---\n2, 1\n2, 3")["state"], "plot")
        self.problem("type: residuals\n---\n2, 1", {"reason": "sameAcross", "line": None})

    def test_every_reason_is_the_contracts(self):
        source = Path(plots.__file__).read_text(encoding="utf-8")
        for error in plots.rules("errors", "reasons"):
            if not error.get("fromTheEngine") and "owed" not in error:
                self.assertIn(f'"{error["reason"]}"', source)


class NothingThatWaitsIsBuilt(PlotsTestCase):

    def test_a_setting(self):
        self.waits("type: boxplot\nfile: Survey.csv\ncolumn: Minutes\ngroupColumn: How", "fileColumns")

    def test_two_columns_of_a_file(self):
        for kind in ("scatter", "residuals", "bar"):
            self.waits(f"type: {kind}\nfile: Survey.csv\ncolumn: Minutes", "fileColumns")
        self.waits("type: scatter\ncolumn: Minutes\n---\n1, 2", "fileColumns")

    def test_a_mark_that_is_gone_is_not_guessed_past(self):
        """He answers and the contract's mark goes before the code is written:
        that stops, loudly, and draws nothing."""
        del contracts.section("shared-rules", "plotFences", "file", "fileColumns")["owed"]
        with self.assertRaises(plots.NotBuilt):
            typed("type: scatter\nfile: Survey.csv")
        contracts.section("shared-rules", "plotFences", "kinds").append({"type": "pie", "data": "numbers"})
        with self.assertRaises(plots.NotBuilt):
            typed("type: pie\n---\n1")

    def test_the_heading_of_a_residual_plot_stops_when_it_is_settled(self):
        del contracts.section("shared-rules", "plotFences", "dataLine", "residualHeading")["owed"]
        with self.assertRaises(plots.NotBuilt):
            typed("type: residuals\n---\n0, 1\n1, 3")


class ANormalCurve(PlotsTestCase):

    def test_sd_is_no_setting(self):
        """He chose the long name: the short one is not read kindly."""
        self.problem("type: normal\nmean: 32\nsd: 10.2", {"reason": "unknownSetting", "line": 3, "name": "sd"})

    def test_what_shade_says(self):
        for text, expected in (("24 to 38", [24, 38]), ("-1.5 to −0.5", [-1.5, -0.5]), ("Below 24", [None, 24]),
                               ("above  0.5", [0.5, None])):
            with self.subTest(text=text):
                result = typed(f"type: normal\nmean: 32\nstandard deviation: 10\nshade: {text}")
                self.assertEqual(result["drawn"]["shade"], expected)

    def test_a_shade_that_cannot_be_read(self):
        for text in ("24", "24 38", "24-38", "24 to", "to 38", "24 to 38 cm", "below", "under 24", "24 above", "a to b"):
            with self.subTest(text=text):
                self.problem(f"type: normal\nmean: 32\nstandard deviation: 10\nshade: {text}",
                             {"reason": "badValue", "line": 4, "name": "shade", "value": text})

    def test_what_it_needs_and_what_it_cannot_take(self):
        self.problem("type: normal", {"reason": "settingMissing", "line": None, "name": "mean"})
        self.problem("type: normal\nmean: 1\nstandard deviation: 0",
                     {"reason": "badValue", "line": 3, "name": "standard deviation", "value": "0"})
        self.problem("type: dotplot\nmean: 5\n---\n5", {"reason": "settingNotForThisKind", "line": 2, "name": "mean"})
        # It takes no file, so it is not asked for a column.
        self.problem("type: normal\nmean: 1\nstandard deviation: 2\nfile: a.csv",
                     {"reason": "settingNotForThisKind", "line": 4, "name": "file"})
        self.problem("type: normal\nmean: 1\nstandard deviation: 2\ncolumn: A",
                     {"reason": "settingNotForThisKind", "line": 4, "name": "column"})


class WhatTheWordsAreMadeOf(PlotsTestCase):
    """The step that says a mistake, or describes a plot, reads the block's
    own lines and data from the answer."""

    def test_a_mistake_carries_the_settings_as_typed(self):
        result = typed("type: histogram\ntitle: Trips\ninterval: 5\n---\n12, 15171820")
        self.assertEqual(result["problem"]["reason"], "tooManyParts")
        self.assertEqual(result["settings"], {"type": "histogram", "title": "Trips", "interval": "5"})

    def test_a_mistake_in_a_file_does_too(self):
        settings = {"type": "dotplot", "file": "Not Here.csv", "column": "Minutes"}
        result = typed("type: dotplot\nfile: Not Here.csv\ncolumn: Minutes")
        self.assertEqual((result["problem"]["reason"], result["settings"]), ("fileNotFound", settings))

    def test_the_teachers_own_description(self):
        """Handed on as typed; every kind of plot takes one. An empty `alt:` is
        none, so Plantoir's own is said."""
        body = "type: dotplot\nalt: Marks: from 5 to {10}.\n---\n5, 10"
        self.assertEqual(typed(body)["settings"]["alt"], "Marks: from 5 to {10}.")
        self.assertNotIn("alt", typed("type: dotplot\nalt:\n---\n5, 10")["settings"])

    def test_a_plot_from_a_file_carries_the_numbers_as_they_stand_in_it(self):
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, "Survey.csv").write_bytes(b"Minutes\n12\n4.50\n")
            result = plots.work_out("type: dotplot\nfile: Survey.csv\ncolumn: Minutes", "Lesson.md", folder)
        self.assertEqual(result["data"], {"numbers": ["12", "4.50"]})


class ReadingAFile(PlotsTestCase):

    def test_a_histogram_with_no_interval(self):
        self.assertEqual(self.from_file(b"Minutes\n0.1\n0.4\n", kind="histogram")["drawn"]["interval"], 0.05)

    def from_file(self, raw, kind="dotplot", column="Minutes"):
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, "Survey.csv").write_bytes(raw)
            return plots.work_out(f"type: {kind}\nfile: Survey.csv\ncolumn: {column}", "Lesson.md", folder)

    def test_a_byte_order_mark_before_the_column_used(self):
        result = self.from_file(b"\xef\xbb\xbfMinutes,How\r\n12,Bus\r\n4.50,Walk\r\n")
        self.assertEqual(result["drawn"]["stacks"], [[4.5, 1], [12, 1]])
        self.assertEqual(result["table"], {"header": [None], "rows": [["12, 4.50"]]})
        self.assertEqual(result["file"], "Survey.csv")

    def test_a_byte_order_mark_before_a_name_in_quotation_marks(self):
        result = self.from_file(b'\xef\xbb\xbf"Minutes","How"\r\n"12","Bus, then ""walk"""\r\n')
        self.assertEqual(result["drawn"]["stacks"], [[12, 1]])

    def test_ordinary_quotation_marks_are_read(self):
        raw = b'How,Minutes\n"Bus,\nthen walk",12\n6" step,15\n"",18\n'
        self.assertEqual(self.from_file(raw)["drawn"]["stacks"], [[12, 1], [15, 1], [18, 1]])

    def test_a_quotation_mark_never_closed(self):
        for rest in (b"15,Walk\n", b"15,Walk\n" * 30000):
            with self.subTest(length=len(rest)):
                self.assertEqual(self.from_file(b'Minutes,How\n12,"Bus\n' + rest)["problem"],
                                 {"reason": "quotationMarkInFile", "line": None, "fileRow": 2})
        self.assertEqual(self.from_file(b'"Minutes,How\n12,Bus\n')["problem"],
                         {"reason": "quotationMarkInFile", "line": None, "fileRow": 1})
        # The word on row 2 comes first.
        self.assertEqual(self.from_file(b'Minutes,How\nten,Bus\n12,"Bus\n')["problem"]["reason"], "notANumber")

    def test_a_box_plot_is_one_box_with_no_name(self):
        result = self.from_file(b"Minutes\n1\n2\n3\n", kind="boxplot")
        self.assertEqual([box["name"] for box in result["drawn"]["boxes"]], [None])
        self.assertEqual(result["table"], {"header": [None], "rows": [["1, 2, 3"]]})

    def test_a_mistake_names_its_line_or_its_row(self):
        self.assertEqual(self.from_file(b"Minutes\n1\n", column="Time")["problem"],
                         {"reason": "columnNotFound", "line": 3, "value": "Time"})
        self.assertEqual(self.from_file(b"Minutes\n")["problem"], {"reason": "noData", "line": 3})
        self.assertEqual(self.from_file(b"Minutes\n1\nabsent\n")["problem"],
                         {"reason": "notANumber", "line": None, "fileRow": 3, "value": "absent"})
        self.assertEqual(self.from_file(b"Minutes\n1\n-2\nabsent\n", kind="stemleaf")["problem"],
                         {"reason": "negativeInStemAndLeaf", "line": None, "fileRow": 3, "value": "-2"})

    def test_what_waits_in_a_file(self):
        self.assertEqual(self.from_file(b"Minutes,How\n1,Bus\n,Walk\n")["awaits"], "emptyCell")
        self.assertEqual(self.from_file(b"How,Minutes\nBus,1\nWalk\n")["awaits"], "emptyCell")
        self.assertEqual(self.from_file(b"Minutes,Dur\xe9e\n1,2\n")["awaits"], "csvEncoding")
        # A word above the empty cell is the first mistake whatever he decides.
        self.assertEqual(self.from_file(b"Minutes,How\nten,Bus\n,Walk\n")["problem"]["reason"], "notANumber")


if __name__ == "__main__":
    unittest.main()
