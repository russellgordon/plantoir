#!/usr/bin/env python3
"""
The rules for statistical plots (#1093), checked against themselves.

`contracts/shared-rules.json` -> `plotFences` says how a teacher writes a
```plot block and what Plantoir works out from it. Nothing builds a plot yet,
so this file holds the smallest reading of those rules that can answer every
case (`TheRules`), and runs each case through it: a case that contradicts its
own rule fails here, before anybody builds from it. The piece that writes
scripts/plots.py points these same tests at it and deletes `TheRules`.

All arithmetic is in fractions, as the rule asks: 0.3 / 0.1 is exactly 3.

Stdlib only, no Node. Run with:

    python3 -B scripts/test_plots_contract.py
"""
import base64
import csv
import io
import math
import posixpath
import re
import unittest
from fractions import Fraction
from pathlib import Path

import contracts
import markdown_code
import toolchain_paths

SOURCES = ("page", "facts", "recommendation", "existing", "writer")
NUMBER = re.compile(r"[-\u2212]?(\d+(\.\d+)?|\.\d+)")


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
    "dataLine.cases.a residual plot: the points typed, and never \u201cResidual\u201d over them": "residualHeading",
    "description": "descriptionWords",
}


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
    """The contract's rules, read as plainly as they are written."""

    @staticmethod
    def number(text):
        text = text.strip()
        if not NUMBER.fullmatch(text):
            return None
        return Fraction(text.replace("\u2212", "-"))

    # ---- the block ---------------------------------------------------------

    @classmethod
    def parse(cls, body):
        kinds = {}
        for kind in rules("kinds"):
            kinds[kind["type"]] = kind
        known = {}
        for setting in rules("settings"):
            known[setting["name"]] = setting
        problems = []
        lines = body.split("\n")
        dashes = None
        given = {}
        where = {}
        for index, line in enumerate(lines):
            text = line.strip()
            if text == "---":
                dashes = index
                break
            if not text:
                continue
            if ":" not in text:
                problems.append({"reason": "notASetting", "line": index + 1})
                continue
            name, value = text.split(":", 1)
            name, value = name.strip(), value.strip()
            if name not in known:
                problems.append({"reason": "unknownSetting", "line": index + 1, "name": name})
            elif name in where:
                problems.append({"reason": "settingTwice", "line": index + 1, "name": name})
            else:
                where[name] = index + 1
                if value:
                    given[name] = value
        kind = given.get("type")
        if kind is None:
            problems.append({"reason": "settingMissing", "line": None, "name": "type"})
        elif kind not in kinds:
            problems.append({"reason": "unknownKind", "line": where["type"], "value": kind})
            kind = None
        for name, value in given.items():
            allowed = known[name]["for"]
            if kind is not None and allowed != "all" and kind not in allowed:
                problems.append({"reason": "settingNotForThisKind", "line": where[name], "name": name})
                continue
            if not cls.value_is_right(known[name]["value"], value):
                problems.append({"reason": "badValue", "line": where[name], "name": name, "value": value})
        if kind is not None:
            for name in kinds[kind].get("needs", []):
                if name not in given:
                    problems.append({"reason": "settingMissing", "line": None, "name": name})
        rows = []
        if dashes is not None:
            for index in range(dashes + 1, len(lines)):
                if lines[index].strip():
                    rows.append((index + 1, lines[index].strip()))
        data = None
        if kind is not None:
            shape = kinds[kind]["data"]
            if shape == "none":
                if rows:
                    problems.append({"reason": "dataNotUsed", "line": rows[0][0]})
            elif "file" in given:
                if rows:
                    problems.append({"reason": "dataAndFile", "line": rows[0][0]})
                if "column" not in given:
                    problems.append({"reason": "settingMissing", "line": where["file"], "name": "column"})
            elif not rows:
                problems.append({"reason": "noData", "line": None})
            else:
                data, wrong = cls.data(shape, rows)
                problems.extend(wrong)
        order = [error["reason"] for error in rules("errors", "reasons")]
        problems.sort(key=lambda item: (item["line"] is None, item["line"] or 0, order.index(item["reason"])))
        problem = problems[0] if problems else None
        return kind, given, (None if problem else data), problem

    @classmethod
    def value_is_right(cls, value_rule, value):
        if value_rule == "text":
            return True
        if value_rule == "number":
            return cls.number(value) is not None
        if value_rule == "number above 0":
            return cls.number(value) is not None and cls.number(value) > 0
        if value_rule == "number to number":
            ends = value.split(" to ")
            if len(ends) != 2 or cls.number(ends[0]) is None or cls.number(ends[1]) is None:
                return False
            return cls.number(ends[0]) < cls.number(ends[1])
        return value in value_rule

    @classmethod
    def data(cls, shape, rows):
        wrong = []

        def numbers(text, line):
            parts = [part.strip() for part in text.split(",")]
            if len(parts) > 1 and parts[-1] == "":
                parts.pop()
            for part in parts:
                if cls.number(part) is None:
                    wrong.append({"reason": "notANumber", "line": line, "value": part})
                    break
            return parts

        if shape == "numbers":
            found = []
            for line, text in rows:
                found.extend(numbers(text, line))
            return {"numbers": found}, wrong
        if shape == "groups":
            groups = []
            for line, text in rows:
                name = None
                if ":" in text:
                    name, text = text.rsplit(":", 1)
                    name = name.strip() or None
                groups.append({"name": name, "numbers": numbers(text, line)})
            return {"groups": groups}, wrong
        if shape == "pairs":
            pairs = []
            for line, text in rows:
                parts = [part.strip() for part in text.split(",")]
                if len(parts) != 2:
                    wrong.append({"reason": "notAPair", "line": line})
                    continue
                pairs.append(numbers(text, line))
            return {"pairs": pairs}, wrong
        raise AssertionError(f"no such shape: {shape}")

    # ---- the arithmetic ----------------------------------------------------

    @staticmethod
    def median(ordered):
        middle = len(ordered) // 2
        if len(ordered) % 2:
            return ordered[middle]
        return (ordered[middle - 1] + ordered[middle]) / 2

    @classmethod
    def box(cls, values, outliers=None):
        outliers = outliers or setting("outliers")["default"]
        ordered = sorted(values)
        half = len(ordered) // 2
        if half:
            q1 = cls.median(ordered[:half])
            q3 = cls.median(ordered[-half:])
        else:
            q1 = q3 = ordered[0]
        reach = Fraction(3, 2) * (q3 - q1)
        fences = [q1 - reach, q3 + reach]
        inside = ordered
        if outliers == "yes":
            inside = [value for value in ordered if fences[0] <= value <= fences[1]]
        return {"q1": q1, "median": cls.median(ordered), "q3": q3, "fences": fences,
                "whiskers": [inside[0], inside[-1]],
                "outliers": [value for value in ordered if value < inside[0] or value > inside[-1]]}

    @staticmethod
    def bars(values, interval):
        first = math.floor(min(values) / interval)
        last = math.floor(max(values) / interval)
        counts = [0] * (last - first + 1)
        for value in values:
            counts[math.floor(value / interval) - first] += 1
        return first * interval, counts

    @classmethod
    def interval(cls, values):
        if min(values) == max(values):
            return Fraction(1)
        power = math.floor(math.log10(max(values) - min(values))) - 2
        while True:
            for step in (1, 2, 5):
                interval = Fraction(10) ** power * step
                if len(cls.bars(values, interval)[1]) <= 10:
                    return interval
            power += 1

    @staticmethod
    def fit(points):
        count = len(points)
        mean_x = sum(x for x, _ in points) / count
        mean_y = sum(y for _, y in points) / count
        across = sum((x - mean_x) ** 2 for x, _ in points)
        if across == 0:
            return None
        slope = sum((x - mean_x) * (y - mean_y) for x, y in points) / across
        return slope, mean_y - slope * mean_x

    @staticmethod
    def stems(texts):
        places = 0
        for text in texts:
            if "." in text:
                places = max(places, len(text.split(".")[1]))
            if Fraction(text) < 0:
                return None, {"reason": "negativeInStemAndLeaf", "value": text}
        whole = sorted(int(Fraction(text) * 10 ** places) for text in texts)
        found = []
        for stem in range(whole[0] // 10, whole[-1] // 10 + 1):
            found.append([stem, [value % 10 for value in whole if value // 10 == stem]])
        return found, None

    @classmethod
    def key(cls, texts):
        places = max(len(text.split(".")[1]) if "." in text else 0 for text in texts)
        for stem, leaves in cls.stems(texts)[0]:
            if leaves:
                means = Fraction(stem * 10 + leaves[0], 10 ** places)
                return [stem, leaves[0], f"{float(means):.{places}f}"]

    # ---- the file ----------------------------------------------------------

    @classmethod
    def column(cls, raw, column):
        try:
            text = raw.decode("utf-8-sig")
        except UnicodeDecodeError:
            text = raw.decode("cp1252", errors="replace")
        rows = list(csv.reader(io.StringIO(text, newline="")))
        header = [cell.strip() for cell in rows[0]] if rows else []
        if column not in header:
            return None, {"reason": "columnNotFound", "value": column}
        at = header.index(column)
        found = []
        for number, row in enumerate(rows[1:], start=2):
            if not any(cell.strip() for cell in row):
                continue
            cell = row[at].strip() if at < len(row) else ""
            if cls.number(cell) is None:
                return None, {"reason": "notANumber", "fileRow": number, "value": cell}
            found.append(cell)
        if not found:
            return None, {"reason": "noData"}
        return found, None

    @staticmethod
    def find(files, page, value):
        wanted = [posixpath.normpath(posixpath.join(posixpath.dirname(page), value)),
                  posixpath.normpath(value), "Media/" + posixpath.basename(value)]
        for place in wanted:
            if place in files:
                return place
            for file in files:
                if file.lower() == place.lower():
                    return file
        return None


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
                for block in markdown_code.fenced_blocks_the_site_shows(case["page"]):
                    if block["lang"] == "plot" and not block["nested"]:
                        found.append({"block": len(found) + 1, "line": block["line"]})
                self.assertEqual(found, case["found"])

    def test_reading_a_block(self):
        for case in rules("blockCases"):
            with self.subTest(case=case["name"]):
                kind, settings, data, problem = TheRules.parse(case["body"])
                self.assertEqual(problem, case["problem"])
                if problem is None:
                    self.assertEqual(kind, case["type"])
                    self.assertEqual(settings, case["settings"])
                    self.assertEqual(data, case["data"])

    def test_every_kind_and_every_mistake_has_a_case(self):
        kinds = set()
        reasons = set()
        for case in rules("blockCases"):
            if case["problem"]:
                reasons.add(case["problem"]["reason"])
            else:
                kinds.add(case["type"])
        for group in (rules("file", "cases"), rules("file", "whereCases"), rules("bestFit", "cases"), rules("stemAndLeaf", "cases")):
            for case in group:
                if case.get("problem"):
                    reasons.add(case["problem"]["reason"])
        for kind in rules("kinds"):
            if "awaits" not in kind:
                self.assertIn(kind["type"], kinds)
        for error in rules("errors", "reasons"):
            if not error.get("fromTheEngine"):
                self.assertIn(error["reason"], reasons)

    # ---- the arithmetic ----------------------------------------------------

    def test_quartiles_fences_and_outliers(self):
        for case in rules("boxPlot", "cases"):
            with self.subTest(case=case["name"]):
                values = [Fraction(str(value)) for value in case["numbers"]]
                box = TheRules.box(values, case.get("outliers"))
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
                start, counts = TheRules.bars(values, interval)
                self.assertEqual(interval, Fraction(str(case["expect"]["interval"])))
                self.assertEqual(start, Fraction(str(case["expect"]["start"])))
                self.assertEqual(counts, case["expect"]["counts"])
                self.assertEqual(sum(counts), len(values))

    def test_the_points_of_a_frequency_polygon(self):
        for case in rules("histogram", "polygon", "cases"):
            interval = Fraction(str(case["interval"]))
            start, counts = TheRules.bars([Fraction(str(value)) for value in case["numbers"]], interval)
            middles = [[start + interval * (Fraction(index) - Fraction(1, 2)), count]
                       for index, count in enumerate([0] + counts + [0])]
            self.assertEqual(middles, [[Fraction(str(x)), y] for x, y in case["points"]])

    def test_the_line_of_best_fit_and_the_residuals(self):
        for case in rules("bestFit", "cases"):
            with self.subTest(case=case["name"]):
                points = [(Fraction(str(x)), Fraction(str(y))) for x, y in case["points"]]
                line = TheRules.fit(points)
                if case.get("problem"):
                    self.assertIsNone(line)
                    continue
                self.assertAlmostEqual(float(line[0]), case["expect"]["slope"], places=9)
                self.assertAlmostEqual(float(line[1]), case["expect"]["intercept"], places=9)
                self.assertEqual(len(points), len(case["expect"]["residuals"]))
                for (x, y), residual in zip(points, case["expect"]["residuals"]):
                    self.assertAlmostEqual(float(y - (line[0] * x + line[1])), residual, places=9)

    def test_stems_and_leaves(self):
        for case in rules("stemAndLeaf", "cases"):
            with self.subTest(case=case["name"]):
                stems, problem = TheRules.stems(case["numbers"])
                self.assertEqual(stems, case["stems"])
                self.assertEqual(problem, case["problem"])

    def test_the_key_of_a_stem_and_leaf_plot(self):
        for case in rules("stemAndLeaf", "key", "cases"):
            with self.subTest(case=case["name"]):
                self.assertEqual(TheRules.key(case["numbers"]), case["key"])
        first = rules("stemAndLeaf", "key", "cases")[0]["key"]
        self.assertTrue(rules("stemAndLeaf", "key", "drawn").startswith("{} | {} means {} ".format(*first)))

    def test_the_stacks_of_a_dot_plot(self):
        for case in rules("dotPlot", "cases"):
            counts = {}
            for value in case["numbers"]:
                counts[value] = counts.get(value, 0) + 1
            self.assertEqual([[value, counts[value]] for value in sorted(counts)], case["expect"]["stacks"])

    # ---- a file --------------------------------------------------------------

    def test_reading_a_column(self):
        for case in rules("file", "cases"):
            with self.subTest(case=case["name"]):
                raw = base64.b64decode(case["base64"]) if "base64" in case else case["text"].encode("utf-8")
                numbers, problem = TheRules.column(raw, case["column"])
                self.assertEqual(numbers, case["numbers"])
                self.assertEqual(problem, case["problem"])

    def test_where_a_file_is_looked_for(self):
        for case in rules("file", "whereCases"):
            with self.subTest(case=case["name"]):
                self.assertEqual(TheRules.find(case["files"], case["page"], case["value"]), case["found"])
                self.assertEqual(case["problem"] is None, case["found"] is not None)

    # ---- the Data line -------------------------------------------------------

    def test_the_data_line_holds_what_was_typed_and_nothing_worked_out(self):
        for case in rules("dataLine", "cases"):
            with self.subTest(case=case["name"]):
                kind, settings, data, problem = TheRules.parse(case["body"])
                self.assertIsNone(problem)
                table = None
                if data is not None and settings.get("data") != "hide":
                    across, up = settings.get("xLabel"), settings.get("yLabel")
                    if "numbers" in data:
                        table = {"header": [across], "rows": [[", ".join(data["numbers"])]]}
                    elif "groups" in data:
                        if any(group["name"] for group in data["groups"]):
                            table = {"header": [None, across],
                                     "rows": [[group["name"], ", ".join(group["numbers"])] for group in data["groups"]]}
                        else:
                            table = {"header": [across],
                                     "rows": [[", ".join(group["numbers"])] for group in data["groups"]]}
                    else:
                        if kind == "residuals":
                            # What is typed is not a residual (owed: residualHeading).
                            up = None
                        table = {"header": [across, up], "rows": data["pairs"]}
                self.assertEqual(table, case["table"])


if __name__ == "__main__":
    unittest.main()
