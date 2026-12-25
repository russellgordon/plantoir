#!/usr/bin/env python3
"""
The rules for statistical plots (#1093), checked against themselves.

`contracts/shared-rules.json` -> `plotFences` says how a teacher writes a
```plot block and what Plantoir works out from it. Every case that does not
wait for the owner (`awaits`) is run through scripts/plots.py. `TheRules`
holds the smallest reading of what still waits, so that a waiting case cannot
contradict its own rule; plots.py must hand each of those on, unbuilt.
scripts/test_plots.py holds what the contract's cases do not reach.

All arithmetic is in fractions, as the rule asks: 0.3 / 0.1 is exactly 3.

Stdlib only, no Node. Run with:

    python3 -B scripts/test_plots_contract.py
"""
import base64
import csv
import io
import json
import math
import os
import tempfile
import time
import unittest
from fractions import Fraction
from pathlib import Path

import contracts
import plots
import toolchain_paths

SOURCES = ("page", "facts", "recommendation", "existing", "writer", "WCAG")


def use_the_repository_contract():
    repo_contracts = Path(__file__).resolve().parent.parent / "contracts"
    if repo_contracts.is_dir():
        toolchain_paths.CONTRACTS_DIR = repo_contracts
    contracts.reset_cache()


def rules(*keys):
    return contracts.section("shared-rules", "plotFences", *keys)


def setting(name):
    for item in rules("settings"):
        if item["name"] == name:
            return item
    raise AssertionError(f"no such setting: {name}")


# Every place in plotFences that waits for the owner, and for which line of
# `owed`. Held here by PLACE, so a mark cannot be taken off one place while
# another keeps its line on the list. When he answers, the piece that builds
# the answer takes the place out of both.
WAITING = {
    "tenPlots.Normal curve": "normalSettings",
    "tenPlots.Bar chart": "barData",
    "tenPlots.Probability histogram": "barData",
    "tenPlots.Frequency polygon": "polygonSetting",
    "kinds.normal": "normalSettings",
    "kinds.bar": "barData",
    "kinds.probability": "barData",
    "settings.alt": "altSetting",
    "settings.mean": "normalSettings",
    "settings.sd": "normalSettings",
    "settings.shade": "normalSettings",
    "blockCases.the recommendation's normal curve": "normalSettings",
    "blockCases.a normal curve with no mean": "normalSettings",
    "blockCases.a normal curve shaded backwards": "normalSettings",
    "blockCases.a normal curve with data": "normalSettings",
    "errors.whatStudentsSee": "failedPlotWords",
    "histogram.noInterval": "noInterval",
    "histogram.polygon": "polygonSetting",
    "bestFit.ends": "bestFitEnds",
    "stemAndLeaf.key": "stemleafKey",
    "file.olderText": "csvEncoding",
    "file.emptyCell": "emptyCell",
    "file.fileColumns": "fileColumns",
    "file.cases.Windows-1252": "csvEncoding",
    "file.cases.a cell left empty in a row that holds others": "emptyCell",
    "dataLine.onPaper": "dataOnPaper",
    "dataLine.residualHeading": "residualHeading",
    "dataLine.cases.a residual plot: the points typed, and never \u201cResidual\u201d over them": "residualHeading",
    "description": "descriptionWords",
}


def kinds_in(shared: dict) -> dict:
    for check in shared["siteHealth"]["checks"]:
        if check["name"] == "figuresCouldNotBeDrawn":
            return check["kinds"]
    raise AssertionError("figuresCouldNotBeDrawn is gone")


def without_words(shared: dict) -> list:
    """What a teacher or a student is told of a plot that was not drawn, and
    that has no words yet."""
    errors = shared["plotFences"]["errors"]
    found = []
    for reason in errors["reasons"]:
        if not (reason["words"] or "").strip():
            found.append(reason["reason"])
    if not (errors["whatStudentsSee"]["words"] or "").strip():
        found.append("whatStudentsSee")
    if not kinds_in(shared).get("statplot", "").strip():
        found.append("kinds.statplot")
    return found


def places(value, path=""):
    """Every object in the section, with the place it stands at."""
    if isinstance(value, dict):
        yield path, value
        for key, item in value.items():
            yield from places(item, f"{path}.{key}" if path else key)
    elif isinstance(value, list):
        for index, item in enumerate(value):
            name = index
            if isinstance(item, dict):
                name = item.get("name") or item.get("type") or item.get("reason") or item.get("id") or index
            yield from places(item, f"{path}.{name}")


class TheRules:
    """What still waits for the owner, read as plainly as it is written. No
    piece builds from here: when he answers, the rule moves to plots.py."""

    @staticmethod
    def normal_curve(body):
        """(settings, problem) of a normal curve's block (normalSettings)."""
        settings, _, rows = body.partition("\n---\n")
        given = {}
        where = {}
        for number, line in enumerate(settings.split("\n"), start=1):
            name, value = line.split(":", 1)
            given[name] = value.strip()
            where[name] = number
        for name in ("mean", "sd"):
            if name not in given:
                return given, {"reason": "settingMissing", "line": None, "name": name}
        if "shade" in given:
            low, high = given["shade"].split(" to ")
            if Fraction(low) >= Fraction(high):
                return given, {"reason": "badValue", "line": where["shade"], "name": "shade", "value": given["shade"]}
        if rows:
            return given, {"reason": "dataNotUsed", "line": len(where) + 2}
        return given, None

    @staticmethod
    def interval(values):
        if min(values) == max(values):
            return Fraction(1)
        power = math.floor(math.log10(max(values) - min(values))) - 2
        while True:
            for step in (1, 2, 5):
                interval = Fraction(10) ** power * step
                if len(plots.bars(values, interval)[1]) <= 10:
                    return interval
            power += 1

    @staticmethod
    def key(texts):
        places = max(len(text.split(".")[1]) if "." in text else 0 for text in texts)
        for stem, leaves in plots.stems(texts):
            if leaves:
                means = Fraction(stem * 10 + leaves[0], 10 ** places)
                return [stem, leaves[0], f"{float(means):.{places}f}"]

    @staticmethod
    def older_text(raw, column):
        rows = list(csv.reader(io.StringIO(raw.decode("cp1252"), newline="")))
        at = rows[0].index(column)
        return [row[at] for row in rows[1:]]


class PlotContractTests(unittest.TestCase):

    def setUp(self):
        use_the_repository_contract()

    # ---- what is settled and what is not -----------------------------------

    def test_every_rule_says_who_decided_it(self):
        """Nothing that only the writer decided may look like the owner's."""
        for place, item in places(rules()):
            if place and "rule" in item:
                self.assertIn("source", item, place)
            if "source" in item:
                self.assertIn(item["source"], SOURCES, place)

    def test_the_contrast_a_plot_owes_the_page_is_wcags(self):
        """What the browser checks measure against, and where it comes from."""
        contrast = rules("look", "contrast")
        self.assertEqual((contrast["source"], contrast["section"]), ("WCAG", "1.4.3 and 1.4.11"))
        self.assertEqual((contrast["lettering"], contrast["drawing"]), (4.5, 3))

    def test_what_waits_for_the_owner_waits_in_its_place(self):
        waiting = {}
        messages = set()
        for place, item in places(rules()):
            if item.get("awaits") == "messages":
                messages.add(place)
            elif "awaits" in item:
                waiting[place] = item["awaits"]
        self.assertEqual(waiting, WAITING)
        self.assertEqual(messages, {"errors.reasons." + error["reason"] for error in rules("errors", "reasons")})
        owed = [item["id"] for item in rules("owed")]
        self.assertEqual(sorted(owed), sorted(set(WAITING.values()) | {"messages"}))
        for item in rules("owed"):
            self.assertTrue(item["line"].strip(), item["id"])

    def test_a_case_that_can_be_built_now_uses_nothing_that_waits(self):
        ready = [kind["type"] for kind in rules("kinds") if "awaits" not in kind]
        self.assertEqual(ready, ["histogram", "boxplot", "scatter", "residuals", "dotplot", "stemleaf"])
        for case in rules("blockCases"):
            if "awaits" in case or case["problem"]:
                continue
            self.assertIn(case["type"], ready, case["name"])
            for name in case["settings"]:
                self.assertNotIn("awaits", setting(name), case["name"])

    def test_what_he_ruled_about_defaults(self):
        self.assertEqual(setting("outliers")["default"], "yes")       # 232.8
        self.assertEqual(setting("outliers")["value"], ["yes", "no"])
        self.assertIs(rules("dataLine", "openAtFirst"), False)        # 232.6
        self.assertIsNone(setting("data")["default"])
        self.assertEqual(setting("data")["value"], ["hide"])

    def test_no_sentence_is_invented(self):
        """The page drew no message, so each one is null until he words it."""
        for error in rules("errors", "reasons"):
            self.assertIsNone(error["words"], error["reason"])
        self.assertIsNone(rules("description", "words"))
        self.assertEqual(rules("dataLine", "word"), "Data")

    def test_the_ten_kinds(self):
        self.assertEqual(len(rules("tenPlots")), 10)
        drawn = {plot["type"] for plot in rules("tenPlots")}
        self.assertEqual(drawn, {kind["type"] for kind in rules("kinds")})

    # ---- the block ---------------------------------------------------------

    def test_which_blocks_are_plots(self):
        for case in rules("fences", "cases"):
            with self.subTest(case=case["name"]):
                found = []
                for plot in plots.plots_on_page(case["page"]):
                    found.append({"block": plot["block"], "line": plot["line"]})
                self.assertEqual(found, case["found"])

    def test_reading_a_block(self):
        for case in rules("blockCases"):
            with self.subTest(case=case["name"]):
                block = plots.read_block(case["body"])
                if "awaits" in case:
                    self.assertEqual(block["awaits"], case["awaits"])
                    self.assertIsNone(block["problem"])
                    settings, problem = TheRules.normal_curve(case["body"])
                    self.assertEqual(problem, case["problem"])
                    if problem is None:
                        self.assertEqual(settings, case["settings"])
                    continue
                self.assertEqual(block["problem"], case["problem"])
                if case["problem"] is None:
                    self.assertEqual(block["type"], case["type"])
                    self.assertEqual(block["settings"], case["settings"])
                    self.assertEqual(block["data"], case["data"])
                    waits = case["type"] == "histogram" and "interval" not in case["settings"]
                    self.assertEqual(block["awaits"], "noInterval" if waits else None)

    def test_every_kind_and_every_mistake_has_a_case(self):
        kinds = set()
        reasons = set()
        for case in rules("blockCases"):
            if case["problem"]:
                reasons.add(case["problem"]["reason"])
            else:
                kinds.add(case["type"])
        for group in (rules("file", "cases"), rules("file", "whereCases"), rules("bestFit", "cases"), rules("stemAndLeaf", "cases"),
                      rules("limits", "cases")):
            for case in group:
                if case.get("problem"):
                    reasons.add(case["problem"]["reason"])
        for kind in rules("kinds"):
            if "awaits" not in kind:
                self.assertIn(kind["type"], kinds)
        for error in rules("errors", "reasons"):
            if not error.get("fromTheEngine"):
                self.assertIn(error["reason"], reasons)

    def test_a_plot_with_too_many_parts_is_a_mistake_before_any_is_made(self):
        most = rules("limits", "most")
        for case in rules("limits", "cases"):
            with self.subTest(case=case["name"]):
                started = time.monotonic()
                result = plots.work_out(case["body"], "Lesson.md", "/nowhere")
                self.assertLess(time.monotonic() - started, 1)
                self.assertEqual(result.get("problem"), case["problem"])
                self.assertEqual(result["state"], "mistake" if case["problem"] else
                                 "plot")
        for body in (f"type: histogram\ninterval: 1\n---\n1, {most}", f"type: stemleaf\n---\n0, {most * 10 - 1}"):
            self.assertEqual(plots.work_out(body, "Lesson.md", "/nowhere")["state"], "plot", "the limit itself is allowed")
        for body in (f"type: histogram\ninterval: 1\n---\n1, {most + 1}", f"type: stemleaf\n---\n0, {most * 10}"):
            problem = plots.work_out(body, "Lesson.md", "/nowhere")["problem"]
            self.assertEqual((problem["reason"], problem["value"]), ("tooManyParts", str(most + 1)))

    def test_the_words_a_release_needs(self):
        """The check below, seen to name each place with no words and to pass
        when all have them."""
        shared = json.loads((contracts.contracts_dir() / "shared-rules.json").read_text(encoding="utf-8"))
        errors = shared["plotFences"]["errors"]
        kinds = kinds_in(shared)
        for reason in errors["reasons"]:
            reason["words"] = "words"
        errors["whatStudentsSee"]["words"] = "words"
        kinds["statplot"] = "word"
        self.assertEqual(without_words(shared), [])
        errors["reasons"][0]["words"] = None
        errors["reasons"][1]["words"] = " "
        errors["whatStudentsSee"]["words"] = None
        del kinds["statplot"]
        self.assertEqual(without_words(shared), [errors["reasons"][0]["reason"], errors["reasons"][1]["reason"],
                                                 "whatStudentsSee", "kinds.statplot"])

    @unittest.skipUnless(os.environ.get("PLANTOIR_RELEASE_CHECK") == "1",
                         "A release check: run by name with PLANTOIR_RELEASE_CHECK=1 (RELEASING.md, step 1c). "
                         "The words for a plot that failed wait for the owner while v2.0.0 is built.")
    def test_no_plot_can_fail_without_words_before_a_release(self):
        shared = json.loads((contracts.contracts_dir() / "shared-rules.json").read_text(encoding="utf-8"))
        self.assertEqual(without_words(shared), [], "A plot that is not drawn for these tells the teacher nothing "
                                                    "in Plantoir; no release may ship them.")

    # ---- the arithmetic ----------------------------------------------------

    def test_quartiles_fences_and_outliers(self):
        for case in rules("boxPlot", "cases"):
            with self.subTest(case=case["name"]):
                values = [Fraction(str(value)) for value in case["numbers"]]
                box = plots.box(values, case.get("outliers", setting("outliers")["default"]))
                expected = case["expect"]
                for name in ("q1", "median", "q3"):
                    self.assertEqual(box[name], Fraction(str(expected[name])), name)
                for name in ("fences", "whiskers", "outliers"):
                    self.assertEqual(box[name], [Fraction(str(value)) for value in expected[name]], name)

    def test_the_bars_of_a_histogram(self):
        for case in rules("histogram", "cases") + rules("histogram", "noInterval", "cases"):
            with self.subTest(case=case["name"]):
                values = [Fraction(str(value)) for value in case["numbers"]]
                if case["interval"] is None:
                    interval = TheRules.interval(values)
                else:
                    interval = Fraction(str(case["interval"]))
                start, counts = plots.bars(values, interval)
                self.assertEqual(interval, Fraction(str(case["expect"]["interval"])))
                self.assertEqual(start, Fraction(str(case["expect"]["start"])))
                self.assertEqual(counts, case["expect"]["counts"])
                self.assertEqual(sum(counts), len(values))

    def test_the_points_of_a_frequency_polygon(self):
        for case in rules("histogram", "polygon", "cases"):
            interval = Fraction(str(case["interval"]))
            start, counts = plots.bars([Fraction(str(value)) for value in case["numbers"]], interval)
            middles = [[start + interval * (Fraction(index) - Fraction(1, 2)), count]
                       for index, count in enumerate([0] + counts + [0])]
            self.assertEqual(middles, [[Fraction(str(x)), y] for x, y in case["points"]])

    def test_the_line_of_best_fit_and_the_residuals(self):
        for case in rules("bestFit", "cases"):
            with self.subTest(case=case["name"]):
                points = [(Fraction(str(x)), Fraction(str(y))) for x, y in case["points"]]
                if case.get("problem"):
                    typed = "\n".join(f"{x}, {y}" for x, y in case["points"])
                    for settings in ("type: residuals", "type: scatter\nline: best fit"):
                        block = plots.read_block(settings + "\n---\n" + typed)
                        self.assertEqual(block["problem"], dict(case["problem"], line=None))
                    continue
                slope, intercept = plots.best_fit(points)
                self.assertAlmostEqual(float(slope), case["expect"]["slope"], places=9)
                self.assertAlmostEqual(float(intercept), case["expect"]["intercept"], places=9)
                residuals = plots.residuals(points)
                self.assertEqual(len(residuals), len(case["expect"]["residuals"]))
                for (x, _), (across, residual), expected in zip(points, residuals, case["expect"]["residuals"]):
                    self.assertEqual(across, x)
                    self.assertAlmostEqual(float(residual), expected, places=9)

    def test_stems_and_leaves(self):
        for case in rules("stemAndLeaf", "cases"):
            with self.subTest(case=case["name"]):
                if case["problem"]:
                    block = plots.read_block("type: stemleaf\n---\n" + ", ".join(case["numbers"]))
                    self.assertEqual(block["problem"], dict(case["problem"], line=3))
                else:
                    self.assertEqual(plots.stems(case["numbers"]), case["stems"])

    def test_the_key_of_a_stem_and_leaf_plot(self):
        for case in rules("stemAndLeaf", "key", "cases"):
            with self.subTest(case=case["name"]):
                self.assertEqual(TheRules.key(case["numbers"]), case["key"])
        first = rules("stemAndLeaf", "key", "cases")[0]["key"]
        self.assertTrue(rules("stemAndLeaf", "key", "drawn").startswith("{} | {} means {} ".format(*first)))

    def test_the_stacks_of_a_dot_plot(self):
        for case in rules("dotPlot", "cases"):
            with self.subTest(case=case["name"]):
                self.assertEqual(plots.stacks(case["numbers"]), case["expect"]["stacks"])

    # ---- a file --------------------------------------------------------------

    def test_reading_a_column(self):
        for case in rules("file", "cases"):
            with self.subTest(case=case["name"]):
                raw = base64.b64decode(case["base64"]) if "base64" in case else case["text"].encode("utf-8")
                column = plots.read_column(raw, case["column"])
                if "awaits" in case:
                    self.assertEqual(column, {"numbers": None, "problem": None, "awaits": case["awaits"]})
                    if case["awaits"] == "csvEncoding":
                        self.assertEqual(TheRules.older_text(raw, case["column"]), case["numbers"])
                    continue
                self.assertEqual(column, {"numbers": case["numbers"], "problem": case["problem"], "awaits": None})

    def test_where_a_file_is_looked_for(self):
        for case in rules("file", "whereCases"):
            with self.subTest(case=case["name"]), tempfile.TemporaryDirectory() as folder:
                for name in case["files"]:
                    file = Path(folder, name)
                    file.parent.mkdir(parents=True, exist_ok=True)
                    file.write_text("Minutes\n12\n", encoding="utf-8")
                found = plots.find_file(case["value"], case["page"], folder)
                self.assertEqual(found, None if case["found"] is None else (folder, case["found"]))
                body = f"type: dotplot\nfile: {case['value']}\ncolumn: Minutes"
                result = plots.work_out(body, case["page"], folder)
                if case["problem"]:
                    self.assertEqual(result["problem"], dict(case["problem"], line=2))
                else:
                    self.assertEqual(result["file"], case["found"])

    # ---- the Data line -------------------------------------------------------

    def test_the_data_line_holds_what_was_typed_and_nothing_worked_out(self):
        for case in rules("dataLine", "cases"):
            with self.subTest(case=case["name"]):
                result = plots.work_out(case["body"], "Lesson.md", "/nowhere")
                self.assertEqual(result["state"], "plot")
                self.assertEqual(result["table"], case["table"])
                self.assertEqual(case.get("awaits") in result["leftOut"], "awaits" in case)


if __name__ == "__main__":
    unittest.main()
