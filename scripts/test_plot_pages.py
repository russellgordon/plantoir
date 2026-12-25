#!/usr/bin/env python3
"""
Statistical plots in a course page (#1093, piece D): the build's half.

One guard round each plot: whatever goes wrong while a plot is read, worked
out or drawn, the build carries on, the other figures are drawn, and the plot
is listed with its reason and its line. The words come from ONE place,
plotFences.errors, which holds no sentence yet: until it does, students see
the block as typed, no sentence is said, and the build's output gives the
reason's name.

**Stdlib only, and no Node**: the engine is test_figures.py's stand-in. What
Quartz makes of it is scripts/test_plots_on_the_site.py.

    python3 -B scripts/test_plot_pages.py
"""
import copy
import json
import time
import unittest
from unittest import mock

import contracts
import figures
import page_features
import plot_drawing
import plots
import section_problems
import site_health
from test_figures import DOC, Workspace, use_the_repository_contract

BUS = "12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52"
HISTOGRAM = "type: histogram\ntitle: Getting to school\nxLabel: Minutes\nyLabel: Students\ninterval: 10\n---\n" + BUS
DOTS = "type: dotplot\ntitle: Quiz\n---\n5, 6, 6"


def fence(body: str, language="plot") -> str:
    return f"```{language}\n{body}\n```\n"


def page(text: str, place="Unit 1/Lesson", source=None) -> dict:
    return {"place": place, "path": place + ".md", "text": text, "source": source}


class PlotPagesTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        use_the_repository_contract()

    def setUp(self):
        self.space = Workspace()
        self.addCleanup(self.space.close)
        self.content = self.space.folder / "content"
        (self.content / "Unit 1").mkdir(parents=True)

    def prepare(self, pages, **settings):
        return figures.prepare(pages, self.space.output, self.space.cache, command=self.space.command,
                               vendor_dir=self.space.vendor, support_dir=self.space.support,
                               printer=self.space.said.append, start_seconds=10,
                               content_root=self.content, **settings)

    def entries(self, path="Unit 1/Lesson.md") -> list:
        manifest = self.space.manifest()
        self.assertIsNotNone(manifest, "nothing was handed to the site")
        return list(manifest["plots"].get(path, {}).values())

    # ---- A plot that can be drawn

    def test_a_plot_is_drawn_and_handed_over_with_its_title_and_its_table(self):
        outcome = self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(outcome["problems"], [])
        entry, = self.entries()
        self.assertTrue(entry["ok"])
        self.assertTrue((self.space.output / "quartz" / figures.WORKSPACE / entry["svg"]).is_file())
        self.assertEqual(entry["title"], "Getting to school")
        self.assertEqual(entry["table"], {"header": ["Minutes"], "rows": [[BUS]]})
        self.assertEqual(self.space.manifest()["plotWords"], {"data": "Data", "failed": None})

    def test_data_hide_hands_over_no_table_and_none_of_the_numbers(self):
        self.prepare([page(fence(HISTOGRAM.replace("---", "data: hide\n---")))])
        entry, = self.entries()
        self.assertIsNone(entry["table"])
        self.assertNotIn(BUS, json.dumps(self.space.manifest()))

    def test_the_second_build_draws_nothing(self):
        self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(self.space.started(), 1)
        self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(self.space.started(), 1)
        self.assertTrue(self.entries()[0]["ok"])

    def test_the_same_block_on_two_pages_can_mean_two_files(self):
        body = "type: dotplot\nfile: Survey.csv\ncolumn: Minutes"
        for unit, numbers in (("Unit 1", "1\n2\n"), ("Unit 2", "7\n8\n9\n")):
            (self.content / unit).mkdir(exist_ok=True)
            (self.content / unit / "Survey.csv").write_text("Minutes\n" + numbers, encoding="utf-8")
        self.prepare([page(fence(body), "Unit 1/Lesson"), page(fence(body), "Unit 2/Lesson")])
        one, = self.entries("Unit 1/Lesson.md")
        two, = self.entries("Unit 2/Lesson.md")
        self.assertEqual(one["table"]["rows"], [["1, 2"]])
        self.assertEqual(two["table"]["rows"], [["7, 8, 9"]])
        self.assertNotEqual(one["svg"], two["svg"])

    def test_a_changed_csv_file_is_another_drawing(self):
        survey = self.content / "private" / "Survey.csv"
        survey.parent.mkdir()
        body = "type: dotplot\nfile: private/Survey.csv\ncolumn: Minutes"
        survey.write_text("Minutes\n1\n2\n", encoding="utf-8")
        self.prepare([page(fence(body))])
        before = self.entries()[0]["svg"]
        survey.write_text("Minutes\n1\n3\n", encoding="utf-8")
        self.prepare([page(fence(body))])
        self.assertNotEqual(self.entries()[0]["svg"], before)
        self.assertEqual(self.space.started(), 2)

    def test_a_site_without_a_plot_is_handed_nothing_new(self):
        with_a_diagram = [page(fence(DOC, "tikz") + "\n" + fence("y = x", "functionplot"))]
        self.prepare(with_a_diagram)
        self.assertEqual(sorted(self.space.manifest()), ["figures", "version", "words"])

    # ---- The guard

    def failure(self, body: str) -> dict:
        """The one problem a page of `body`, a good plot, a diagram and a graph gives."""
        text = ("Before.\n\n" + fence(body) + "\n" + fence(DOTS) + "\n" + fence(DOC, "tikz") + "\n"
                + fence("y = x", "functionplot"))
        outcome = self.prepare([page(text, source="---\ntitle: T\n---\n" + text)], job_seconds=1)
        self.assertEqual(len(outcome["problems"]), 1, outcome["problems"])
        manifest = self.space.manifest()
        entries = manifest["plots"]["Unit 1/Lesson.md"]
        self.assertEqual(entries[figures.key_of(body)], {"ok": False})
        self.assertTrue(entries[figures.key_of(DOTS)]["ok"], "the next plot was lost")
        self.assertTrue(manifest["figures"]["tikz"][figures.key_of(DOC)]["ok"], "the diagram was lost")
        self.assertTrue(manifest["figures"]["functionplot"][figures.key_of("y = x")]["ok"], "the graph was lost")
        problem = outcome["problems"][0]
        self.assertEqual((problem["page"], problem["engine"], problem["block"]), ("Unit 1/Lesson", "statplot", 1))
        # The fence opens on line 6 of the teacher's own page.
        self.assertEqual(problem["line"], 6 + (problem["blockLine"] or 0))
        line = problem["line"]
        said = [one for one in self.space.said if one.startswith("plantoir: error:")]
        self.assertEqual(said, [f"plantoir: error: Unit 1/Lesson.md: plot block 1, line {line}: {problem['reason']}"])
        return problem

    def test_a_mistake_is_listed_with_its_reason_and_line(self):
        for body, reason, line in (
            (HISTOGRAM.replace("15, 17", "fifteen, 17"), "notANumber", 7),
            (HISTOGRAM.replace("interval", "intervals"), "unknownSetting", 5),
            ("type: histogramm\n---\n1", "unknownKind", 1),
            ("type: dotplot\nfile: Not There.csv\ncolumn: Minutes", "fileNotFound", 2),
            ("type: dotplot", "noData", None),
        ):
            with self.subTest(reason=reason):
                self.space.said.clear()
                problem = self.failure(body)
                self.assertEqual((problem["reason"], problem["blockLine"]), (reason, line))
                self.assertIsNone(problem["waitsFor"])

    def test_a_slip_that_asks_for_a_million_bars_is_said_at_once(self):
        (self.content / "Unit 1" / "Survey.csv").write_text(
            "Number\n100200301\n350400502\n612700803\n998100904\n", encoding="utf-8")
        for body in ("type: histogram\ninterval: 10\n---\n100200301, 350400502, 612700803, 998100904",
                     "type: histogram\ninterval: 5\n---\n12, 15, 15171820, 22",
                     "type: histogram\ninterval: 10\nfile: Survey.csv\ncolumn: Number",
                     "type: stemleaf\nfile: Survey.csv\ncolumn: Number",
                     "type: stemleaf\n---\n1.5, 2.00000000001"):
            with self.subTest(body=body):
                self.space.said.clear()
                started = time.monotonic()
                self.assertEqual(self.failure(body)["reason"], "tooManyParts")
                self.assertLess(time.monotonic() - started, 1)

    def test_a_file_in_a_folder_left_off_the_website_is_found(self):
        course = self.space.folder / "course"
        for place, number in (("Data/Survey.csv", 1), ("section1/Tables/Survey.csv", 2), ("Other/Survey.csv", 3)):
            (course / place).parent.mkdir(parents=True)
            (course / place).write_text(f"Minutes\n{number}\n", encoding="utf-8")
        (self.content / "Media").mkdir()
        (self.content / "Media" / "Survey.csv").write_text("Minutes\n4\n", encoding="utf-8")
        off = [(course / "section1", ["Tables"]), (course, ["Data"])]
        for named, number in (("Data/Survey.csv", "1"), ("../data/survey.csv", "1"), ("Tables/Survey.csv", "2"),
                              ("Survey.csv", "4"), ("Other/Survey.csv", "4")):
            with self.subTest(named=named):
                outcome = self.prepare([page(fence(f"type: dotplot\nfile: {named}\ncolumn: Minutes"))],
                                       off_the_website=off)
                self.assertEqual(outcome["problems"], [])
                self.assertEqual(self.entries()[0]["table"]["rows"], [[number]])

    def test_a_file_in_the_builds_own_copy_comes_first(self):
        course = self.space.folder / "course"
        for place, number in ((course / "Data", 1), (self.content / "Unit 1" / "Data", 2)):
            place.mkdir(parents=True)
            (place / "Survey.csv").write_text(f"Minutes\n{number}\n", encoding="utf-8")
        self.prepare([page(fence("type: dotplot\nfile: Data/Survey.csv\ncolumn: Minutes"))],
                     off_the_website=[(course, ["Data"])])
        self.assertEqual(self.entries()[0]["table"]["rows"], [["2"]])

    def test_a_fault_while_the_plots_of_one_page_are_found_costs_that_page_only(self):
        real = plots.plots_on_page

        def breaks(text):
            if "Getting to school" in text:
                raise ValueError("a page nobody foresaw")
            return real(text)

        with mock.patch.object(plots, "plots_on_page", breaks):
            outcome = self.prepare([page(fence(HISTOGRAM)), page(fence(DOTS) + "\n" + fence(DOC, "tikz"), "Unit 1/Other")])
        self.assertEqual([(one["page"], one["reason"]) for one in outcome["problems"]], [("Unit 1/Lesson", "drawingStopped")])
        self.assertTrue(self.entries("Unit 1/Other.md")[0]["ok"])
        self.assertTrue(self.space.manifest()["figures"]["tikz"][figures.key_of(DOC)]["ok"])

    def test_a_mistake_in_a_file_names_its_row(self):
        (self.content / "Unit 1" / "Survey.csv").write_text("Minutes\n1\ntwo\n", encoding="utf-8")
        problem = self.failure("type: dotplot\nfile: Survey.csv\ncolumn: Minutes")
        self.assertEqual((problem["reason"], problem["fileRow"], problem["value"]), ("notANumber", 3, "two"))

    def test_what_the_owner_has_not_settled_is_drawing_stopped(self):
        for body, waits_for in (
            ("type: normal", "normalSettings"),
            ("type: bar\n---\nBus: 3", "barData"),
            ("type: histogram\n---\n1, 2", "noInterval"),
            (DOTS.replace("---", "alt: Marks\n---"), "altSetting"),
            ("type: stemleaf\n---\n12, 15", "stemleafKey"),
            ("type: scatter\nline: best fit\n---\n1, 2\n2, 3", "bestFitEnds"),
        ):
            with self.subTest(waits_for=waits_for):
                self.space.said.clear()
                problem = self.failure(body)
                self.assertEqual((problem["reason"], problem["waitsFor"]), ("drawingStopped", waits_for))

    def test_a_fault_nobody_foresaw_while_one_plot_is_read_costs_that_plot_only(self):
        for module, name in ((plots, "work_out"), (plot_drawing, "job")):
            for error in (OverflowError("too large"), MemoryError(), RecursionError(), plots.NotBuilt("not yet")):
                real = getattr(module, name)

                def breaks(first, *rest, _real=real, _error=error):
                    if "Getting to school" in json.dumps(first):
                        raise _error
                    return _real(first, *rest)

                with self.subTest(function=name, error=type(error).__name__):
                    self.space.said.clear()
                    with mock.patch.object(module, name, breaks):
                        problem = self.failure(HISTOGRAM)
                    self.assertEqual(problem["reason"], "drawingStopped")

    def test_an_engine_that_fails_on_one_plot_costs_that_plot_only(self):
        for word, reason, kept in (("STOPPED", "drawingStopped", True), ("CRASH", "drawingStopped", False),
                                   ("SLEEP", "tookTooLong", False)):
            body = HISTOGRAM.replace("Getting to school", word)
            with self.subTest(engine=word):
                self.space.said.clear()
                self.assertEqual(self.failure(body)["reason"], reason)
                starts = self.space.started()
                self.space.said.clear()
                self.failure(body)
                self.assertEqual(self.space.started() == starts, kept, "what is tried again next time")

    def test_an_engine_that_never_starts_says_what_draws_plots_is_missing(self):
        self.space.command = ["/not/there"]
        outcome = self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual([one["reason"] for one in outcome["problems"]], ["engineMissing"])
        self.assertEqual(self.entries(), [{"ok": False}])

    def test_a_drawing_that_is_not_a_drawing_is_not_placed(self):
        for answer in ({"ok": True}, {"ok": True, "svg": ""}, {"ok": True, "svg": "<p>words</p>"}):
            with self.subTest(answer=answer):
                with mock.patch.object(figures, "run_jobs", lambda jobs, *a, **k: {jobs[0]["id"]: dict(answer)}):
                    outcome = self.prepare([page(fence(HISTOGRAM))])
                self.assertEqual([one["reason"] for one in outcome["problems"]], ["drawingStopped"])
                self.assertEqual(self.entries(), [{"ok": False}])

    def test_a_kept_drawing_that_cannot_be_used_is_drawn_again(self):
        self.prepare([page(fence(HISTOGRAM))])
        kept, = self.space.cache.rglob("statplot-*.json")
        kept.write_text('{"ok": true}', encoding="utf-8")
        outcome = self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(outcome["problems"], [])
        self.assertTrue(self.entries()[0]["ok"])

    # ---- What is said, and when

    def test_no_sentence_is_said_until_there_is_one(self):
        outcome = self.prepare([page(fence("type: dotplot"))])
        self.assertEqual(len(outcome["problems"]), 1)
        self.assertEqual(figures.health_finding_facts(outcome), [])

    def test_a_diagram_beside_it_is_still_reported(self):
        outcome = self.prepare([page(fence("type: dotplot") + "\n" + fence("FAIL", "tikz"))])
        facts = figures.health_finding_facts(outcome)
        self.assertEqual([one["engine"] for one in facts], ["tikz"])

    def test_the_words_are_read_from_one_table_and_said_as_soon_as_it_has_them(self):
        contract = json.loads((contracts.contracts_dir() / "shared-rules.json").read_text(encoding="utf-8"))
        errors = contract["plotFences"]["errors"]
        for reason in errors["reasons"]:
            reason["words"] = "WORDS FOR " + reason["reason"] + " {value}"
        errors["whatStudentsSee"] = {"words": "WORDS FOR STUDENTS"}
        for check in contract["siteHealth"]["checks"]:
            if check["name"] == "figuresCouldNotBeDrawn":
                check["kinds"]["statplot"] = "KIND"
        real = contracts.section

        def section(name, *keys):
            if name != "shared-rules":
                return real(name, *keys)
            value = contract
            for key in keys:
                value = value[key]
            return copy.deepcopy(value)

        with mock.patch.object(contracts, "section", section):
            outcome = self.prepare([page(fence("type: dotplot\n---\nsix"))])
            facts = {"figure_problems": figures.health_finding_facts(outcome)}
            table = {}
            for check in section("shared-rules", "siteHealth", "checks"):
                table[check["name"]] = check
            made = site_health.figures_finding(facts, "MDM4U", 1, table)
            rows = section_problems._list_rows("figuresCouldNotBeDrawn", facts["figure_problems"], "MDM4U", 1, table)
        self.assertEqual(self.space.manifest()["plotWords"]["failed"], "WORDS FOR STUDENTS")
        self.assertIn("“Unit 1/Lesson”, KIND 1, line 3 of the KIND: WORDS FOR notANumber six", made.detail)
        self.assertEqual(len(rows), 1)
        self.assertIn("plantoir: error: Unit 1/Lesson.md: plot block 1, line 3 of the block: WORDS FOR notANumber six",
                      self.space.said)

    def test_plots_never_change_what_is_said_of_diagrams(self):
        self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(self.space.said, [])
        self.prepare([page(fence(HISTOGRAM) + "\n" + fence(DOC, "tikz"), "Unit 1/Other")])
        self.assertIn("📐 Drew 1 diagram (0 from before); 1 diagram(s) and 0 graph(s) on the site.", self.space.said)

    def test_a_plot_brings_nothing_to_the_site(self):
        outcome = self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(outcome["counts"], {figures.GRAPH_ENGINE: 0})
        self.assertNotIn(figures.PLOT_ENGINE, page_features.GATED_ASSETS)
        static = self.space.output / "quartz" / "static"
        self.assertEqual(list(static.rglob("*")), [])


if __name__ == "__main__":
    unittest.main()
