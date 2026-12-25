#!/usr/bin/env python3
"""
The rules for statistical plots (#1093), checked against themselves.

`contracts/shared-rules.json` -> `plotFences` says how a teacher writes a
```plot block and what Plantoir works out from it. Every case is run through
scripts/plots.py. A case marked `owed` is ruled and not built yet: it is run
too, and must NOT be met, so the mark goes with the change that builds it.
`TheRules` holds the smallest reading of what is owed, so that such a case
cannot contradict its own rule. scripts/test_plots.py holds what the
contract's cases do not reach.

All arithmetic is in fractions, as the rule asks: 0.3 / 0.1 is exactly 3.

Stdlib only, no Node. Run with:

    python3 -B scripts/test_plots_contract.py
"""
import base64
import json
import math
import os
import re
import tempfile
import time
import unittest
from fractions import Fraction
from pathlib import Path

import contracts
import plot_drawing
import plots
import toolchain_paths

SOURCES = ("page", "facts", "recommendation", "existing", "writer", "WCAG",
           "page twenty-two", "page twenty-four", "director")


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
# `owed`. Held here by PLACE.
WAITING = {"errors.reasons.settingMissing.words.6": "noFileLine"}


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
        if not reason["words"] or not all((one["words"] or "").strip() for one in reason["words"]):
            found.append(reason["reason"])
    if not (errors["whatStudentsSee"]["words"] or "").strip():
        found.append("whatStudentsSee")
    if not kinds_in(shared).get("statplot", "").strip():
        found.append("kinds.statplot")
    return found


def not_built(shared: dict) -> list:
    """Every place in plotFences that is ruled and that no piece has built."""
    found = []
    for place, item in places(shared["plotFences"]):
        if isinstance(item.get("owed"), str):
            found.append(place)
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
    """What is ruled and not built, read as plainly as it is written. When a
    piece builds a rule, its test moves to the code and this reading goes."""

    @staticmethod
    def worked_out(body):
        """The parts of `drawn` that plotFences.workedOut asks for."""
        above, _, below = body.partition("---\n")
        given = {}
        for line in above.strip().split("\n"):
            name, value = line.split(":", 1)
            given[name] = value.strip()
        kind = given["type"]
        rows = [line.rsplit(":", 1) for line in below.split("\n")]
        if kind == "normal":
            shade = None
            if "shade" in given:
                words = given["shade"].split(" ")
                if words[0] == "below":
                    shade = [None, float(words[1])]
                elif words[0] == "above":
                    shade = [float(words[1]), None]
                else:
                    shade = sorted([float(words[0]), float(words[2])])
            return {"mean": float(given["mean"]), "standardDeviation": float(given["standard deviation"]), "shade": shade}
        if kind == "bar":
            stacked = given.get("stacked") == "yes"
            groups = []
            for name, typed in rows:
                heights = [Fraction(one.strip()) for one in typed.split(",")]
                if stacked:
                    heights = [100 * one / sum(heights) for one in heights]
                groups.append({"name": name, "heights": heights})
            names = [one.strip() for one in given["bars"].split(",")] if "bars" in given else None
            return {"names": names, "stacked": stacked, "groups": groups}
        if kind == "probability":
            bars = []
            for value, chance in rows:
                bars.append({"value": int(value), "from": int(value) - 0.5, "to": int(value) + 0.5,
                             "height": Fraction(chance.strip())})
            return {"bars": bars}
        if kind == "scatter":
            points = [tuple(Fraction(one) for one in line.split(",")) for line in below.split("\n")]
            slope, intercept = plots.best_fit(points)
            across = [x for x, _ in points]
            past = (max(across) - min(across)) / 20
            ends = [[x, slope * x + intercept] for x in (min(across) - past, max(across) + past)]
            return {"line": {"slope": slope, "intercept": intercept, "from": ends[0], "to": ends[1]}}
        texts = below.split(", ")
        if kind == "stemleaf":
            stem, leaf, number = TheRules.key(texts)
            words = rules("stemAndLeaf", "key", "words" if "unit" in given else "wordsWithNoUnit")
            return {"key": words.format(stem=stem, leaf=leaf, number=number, unit=given.get("unit"))}
        values = [Fraction(one) for one in texts]
        interval = Fraction(given["interval"]) if "interval" in given else TheRules.interval(values)
        return {"interval": interval, "polygon": TheRules.polygon(values, interval)}

    @staticmethod
    def polygon(values, interval):
        start, counts = plots.bars(values, interval)
        return [[start + interval * (Fraction(index) - Fraction(1, 2)), count]
                for index, count in enumerate([0] + counts + [0])]

    @staticmethod
    def sentence(reason, facts):
        """What the Problems row says (errors.saying)."""
        for one in reason["words"]:
            fits = True
            for name, wanted in one.get("if", {}).items():
                if wanted is True:
                    fits = fits and name in facts
                else:
                    fits = fits and facts.get(name) in (wanted if isinstance(wanted, list) else [wanted])
            if fits:
                shown = dict(facts)
                if reason["reason"] == "tooManyParts":
                    shown["value"] = f"{int(facts['value']):,}"
                return one["words"] and one["words"].format(**shown)
        return None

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


class PlotContractTests(unittest.TestCase):

    def met(self, case, check):
        """Runs `check` for a case, or, for one that is owed, sees that the
        code does not meet it yet."""
        if "owed" not in case:
            check()
            return
        try:
            check()
        except (AssertionError, plots.NotBuilt, ImportError, KeyError, TypeError, ValueError, AttributeError):
            return
        self.fail(f"“{case['name']}” is met now: take its `owed` mark off the contract")

    def same(self, found, expected, where=""):
        """The same, numbers to 9 places. `expected` may leave out keys."""
        if isinstance(expected, dict):
            for key, item in expected.items():
                self.assertIn(key, found, where)
                self.same(found[key], item, f"{where}.{key}")
        elif isinstance(expected, list):
            self.assertEqual(len(found), len(expected), where)
            for one, item in zip(found, expected):
                self.same(one, item, where)
        elif isinstance(expected, (int, float)) and not isinstance(expected, bool):
            self.assertAlmostEqual(float(found), expected, places=9, msg=where)
        else:
            self.assertEqual(found, expected, where)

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
        for place, item in places(rules()):
            if "awaits" in item:
                waiting[place] = item["awaits"]
        self.assertEqual(waiting, WAITING)
        self.assertEqual(sorted(item["id"] for item in rules("owed")), sorted(set(WAITING.values())))

    def test_what_is_ruled_and_not_built_is_on_the_list(self):
        """A mark names a line of `ruledNotBuilt`, and a line has a mark."""
        marks = set()
        for _, item in places(rules()):
            if isinstance(item.get("owed"), str):
                marks.add(item["owed"])
        self.assertEqual(sorted(marks), sorted(item["id"] for item in rules("ruledNotBuilt")))

    def test_a_case_that_can_be_built_now_uses_nothing_that_waits(self):
        ready = [kind["type"] for kind in rules("kinds") if "owed" not in kind]
        self.assertEqual(ready, ["histogram", "boxplot", "scatter", "residuals", "dotplot", "stemleaf"])
        for case in rules("blockCases"):
            if "owed" in case or case["problem"]:
                continue
            self.assertIn(case["type"], ready, case["name"])
            for name in case["settings"]:
                self.assertNotIn("owed", setting(name), case["name"])

    def test_what_he_ruled_about_defaults(self):
        self.assertEqual(setting("outliers")["default"], "yes")       # 232.8
        self.assertEqual(setting("outliers")["value"], ["yes", "no"])
        self.assertIs(rules("dataLine", "openAtFirst"), False)        # 232.6
        self.assertIsNone(setting("data")["default"])
        self.assertEqual(setting("data")["value"], ["hide"])

    def test_what_he_ruled_on_page_twenty_two(self):
        names = [item["name"] for item in rules("settings")]
        self.assertIn("standard deviation", names)                    # 236.1, the other way
        self.assertNotIn("sd", names)
        self.assertIsNone(rules("dataLine", "residualHeading", "words"))
        for case in rules("dataLine", "onPaper", "cases"):
            self.assertEqual((case["wordPrints"], case["numbersPrint"], case["pageIsPrinted"]), (False, False, True))
        self.assertEqual(rules("dataLine", "word"), "Data")

    def test_each_message_is_said_as_the_page_says_it(self):
        numbers = set()
        for reason in rules("errors", "reasons"):
            for one in reason["words"]:
                if "awaits" in one:
                    continue
                with self.subTest(message=one["message"], says=one["says"]):
                    numbers.add(one["message"])
                    self.assertEqual(TheRules.sentence(reason, one["given"]), one["says"])
                    self.assertEqual(one["says"].count(" - "), 1, "what is wrong, a dash, what to do")
        self.assertEqual(numbers, set(range(1, 34)) | {37, 38, 39})

    def test_every_setting_has_a_sentence_for_a_wrong_value(self):
        reasons = {reason["reason"]: reason for reason in rules("errors", "reasons")}
        for item in rules("settings"):
            if item["value"] not in ("text", "names with commas between them"):
                self.assertIsNotNone(TheRules.sentence(reasons["badValue"], {"name": item["name"], "value": "x"}), item["name"])
        for name in ("type", "column", "xColumn", "yColumn", "mean", "standard deviation"):
            self.assertIn(f"no {name}: line", TheRules.sentence(reasons["settingMissing"], {"name": name}))
        self.assertEqual(set(rules("errors", "kindNames")), {kind["type"] for kind in rules("kinds")})

    def test_a_description_never_gives_what_may_be_the_question(self):
        for case in rules("description", "cases"):
            for word in ("median", "quartile", "outlier", "deviation", "slope"):
                self.assertNotIn(word, case["says"].lower(), case["name"])

    def test_the_problems_row_says_every_message(self):
        """The mark `messages`: plot_words.py gives every sentence, or it stays."""
        def check():
            import plot_words
            for reason in rules("errors", "reasons"):
                for one in reason["words"]:
                    if "awaits" not in one:
                        self.assertEqual(plot_words.words_for(reason["reason"], one["given"]), one["says"])
        self.met(dict(rules("errors", "saying"), name="errors.saying"), check)

    def test_a_screen_reader_is_given_every_description(self):
        """The mark `descriptionWords`: every case, or it stays."""
        def check():
            import plot_words
            for case in rules("description", "cases"):
                worked = plots.work_out(case["body"], "Lesson.md", "/nowhere")
                self.assertEqual(plot_words.description(worked, plot_drawing.axes(worked)), case["says"], case["name"])
        self.met(dict(rules("description"), name="description"), check)

    def test_nothing_of_the_data_line_is_on_paper(self):
        """The mark `dataOnPaper`, as the style says it. That a handout with an
        open line prints is seen on a built page (the browser checks)."""
        style = Path(__file__).resolve().parent.parent / "support/quartz/components/styles/figures.scss"
        if not style.is_file():
            self.skipTest("the site's styles are not beside the scripts here")
        text = re.sub(r"//[^\n]*|/\*.*?\*/", "", style.read_text(encoding="utf-8"), flags=re.DOTALL)
        gone = []
        for selectors in re.findall(r"([^{};]+)\{\s*display:\s*none[^{}]*\}", text.partition("@media print")[2]):
            gone.extend(one.split(">")[-1].split()[-1] for one in selectors.split(","))
        self.met(dict(rules("dataLine", "onPaper"), name="dataLine.onPaper"),
                 lambda: self.assertIn(".pl-statplot-data", gone))

    def test_the_lettering_is_the_size_he_chose(self):
        self.met(dict(rules("look", "lettering"), name="look.lettering"),
                 lambda: self.assertEqual(plot_drawing.LETTERING, rules("look", "lettering", "size")))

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
                self.met(case, lambda case=case: self.read(case))

    def read(self, case):
        block = plots.read_block(case["body"])
        self.assertEqual(block["problem"], case["problem"])
        if case["problem"] is None:
            self.assertEqual(block["type"], case["type"])
            self.assertEqual(block["settings"], case["settings"])
            self.assertEqual(block["data"], case["data"])
            waits = (case["type"] == "histogram" and "interval" not in case["settings"]
                     and "owed" in rules("histogram", "noInterval"))
            self.assertEqual(block["awaits"], "noInterval" if waits else None)

    def test_what_is_handed_to_the_drawing_step(self):
        for case in rules("workedOut", "cases"):
            with self.subTest(case=case["name"]):
                self.same(TheRules.worked_out(case["body"]), case["drawn"])
                self.met(case, lambda case=case: self.same(
                    plots.work_out(case["body"], "Lesson.md", "/nowhere")["drawn"], case["drawn"]))

    def test_every_kind_and_every_mistake_has_a_case(self):
        kinds = set()
        reasons = set()
        for case in rules("blockCases"):
            if case["problem"]:
                reasons.add(case["problem"]["reason"])
            else:
                kinds.add(case["type"])
        for group in (rules("file", "cases"), rules("file", "columnCases"), rules("file", "whereCases"), rules("bestFit", "cases"), rules("stemAndLeaf", "cases"),
                      rules("limits", "cases")):
            for case in group:
                if case.get("problem"):
                    reasons.add(case["problem"]["reason"])
        for kind in rules("kinds"):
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
            reason["words"] = [{"words": "words"}]
        errors["whatStudentsSee"]["words"] = "words"
        kinds["statplot"] = "word"
        self.assertEqual(without_words(shared), [])
        errors["reasons"][0]["words"] = None
        errors["reasons"][1]["words"] = [{"words": "words"}, {"words": " "}]
        errors["whatStudentsSee"]["words"] = None
        del kinds["statplot"]
        self.assertEqual(without_words(shared), [errors["reasons"][0]["reason"], errors["reasons"][1]["reason"],
                                                 "whatStudentsSee", "kinds.statplot"])

    @unittest.skipUnless(os.environ.get("PLANTOIR_RELEASE_CHECK") == "1",
                         "A release check: run by name with PLANTOIR_RELEASE_CHECK=1 (RELEASING.md, step 1c). "
                         "What he ruled on pages twenty-two and twenty-four is built in pieces while v2.0.0 is.")
    def test_no_plot_can_fail_without_words_before_a_release(self):
        shared = json.loads((contracts.contracts_dir() / "shared-rules.json").read_text(encoding="utf-8"))
        self.assertEqual(without_words(shared), [], "A plot that is not drawn for these tells the teacher nothing "
                                                    "in Plantoir; no release may ship them.")
        self.assertEqual(not_built(shared), [], "Ruled, in the contract, and not built.")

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
            values = [Fraction(str(value)) for value in case["numbers"]]
            self.same(TheRules.polygon(values, Fraction(str(case["interval"]))), case["points"])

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
                self.met(case, lambda case=case, raw=raw: self.assertEqual(
                    plots.read_column(raw, case["column"]),
                    {"numbers": case["numbers"], "problem": case["problem"], "awaits": None}))

    def test_what_each_column_is_for(self):
        for case in rules("file", "columnCases"):
            with self.subTest(case=case["name"]), tempfile.TemporaryDirectory() as folder:
                raw = base64.b64decode(case["base64"]) if "base64" in case else case["text"].encode("utf-8")
                named = [line.split(": ", 1)[1] for line in case["body"].split("\n") if line.startswith("file: ")]
                Path(folder, named[0]).write_bytes(raw)
                self.met(case, lambda case=case, folder=folder: self.from_columns(case, folder))

    def from_columns(self, case, folder):
        result = plots.work_out(case["body"], "Lesson.md", folder)
        self.assertEqual(result.get("problem"), case["problem"])
        if case["problem"] is None:
            self.assertEqual(result["table"], case["table"])
            self.same(result["drawn"], case.get("drawn", {}))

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
                self.met(case, lambda case=case: self.assertEqual(
                    plots.work_out(case["body"], "Lesson.md", "/nowhere")["table"], case["table"]))


if __name__ == "__main__":
    unittest.main()
