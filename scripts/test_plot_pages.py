#!/usr/bin/env python3
"""
Statistical plots in a course page (#1093, piece D): the build's half.

One guard round each plot: whatever goes wrong while a plot is read, worked
out or drawn, the build carries on, the other figures are drawn, and the plot
is listed with its reason, its line and its sentence. The words come from ONE
place, the contract, through plot_words.py: each mistake is taken here from a
typed block, or a file, to its row on the Problems tab and to the build's own
line, and each description to the page.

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
import plot_pages
import plot_words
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
        self.assertEqual(entry["description"], "Histogram: Getting to school. Minutes. 11 values, from 12 to 52.")
        self.assertEqual(entry["table"], {"header": ["Minutes"], "rows": [[BUS]]})
        self.assertEqual(self.space.manifest()["plotWords"], {"data": "Data", "failed": "This plot couldn’t be drawn."})

    def test_data_hide_hands_over_no_table_and_none_of_the_numbers(self):
        self.prepare([page(fence(HISTOGRAM.replace("---", "data: hide\n---")))])
        entry, = self.entries()
        self.assertIsNone(entry["table"])
        self.assertEqual(entry["description"],
                         "Histogram: Getting to school. Minutes, from 10 to 60. Students, from 0 to 6.")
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
        self.assertEqual(said, [f"plantoir: error: Unit 1/Lesson.md: plot block 1, line {line}: {problem['sentence']}"])
        self.assertTrue(problem["sentence"])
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
        self.assertEqual((problem["reason"], problem["fileRow"], problem["value"]), ("notANumber", 3, None))

    def test_a_block_that_waits_for_a_piece_is_drawing_stopped(self):
        real = plots.work_out

        def waits(body, *rest):
            if "Getting to school" in body:
                return {"state": "waits", "awaits": "aRuling", "body": body}
            return real(body, *rest)

        with mock.patch.object(plots, "work_out", waits):
            problem = self.failure(HISTOGRAM)
        self.assertEqual((problem["reason"], problem["waitsFor"]), ("drawingStopped", "aRuling"))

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

    def rows(self, outcome: dict) -> list:
        """What the Problems tab lists, one for each plot or figure."""
        table = {}
        for check in contracts.section("shared-rules", "siteHealth", "checks"):
            table[check["name"]] = check
        return section_problems._list_rows("figuresCouldNotBeDrawn", figures.health_finding_facts(outcome),
                                           "MDM4U", 1, table)

    def said_of(self, body: str) -> str:
        """The end of the Problems row for `body`, seen to be the end of the
        build's line too, with "line n: " before it."""
        self.space.said.clear()
        text = "Before.\n\n" + fence(body)
        outcome = self.prepare([page(text, source="---\ntitle: T\n---\n" + text)])
        row, = self.rows(outcome)
        beginning = "“Unit 1/Lesson”, plot 1, "
        self.assertTrue(row["item"].startswith(beginning), row["item"])
        end = row["item"][len(beginning):]
        self.assertIn("plantoir: error: Unit 1/Lesson.md: plot block 1, " + end, self.space.said)
        self.assertEqual(row["sentence"], "A diagram, graph or plot on “Unit 1/Lesson” in MDM4U Section 1 could not be drawn.")
        return end

    def test_each_mistake_is_said_on_its_line_in_the_words_of_the_page(self):
        """From the block typed to the whole row. The fence opens on line 6."""
        normal = "type: normal\nmean: 32\nstandard deviation: 10.2"
        for body, expected in (
            ("title: Quiz\n---\n1", "line 6: there is no type: line - add one, such as type: histogram"),
            ("type: pie\n---\n1", "line 7: “pie” isn’t a kind of plot - use histogram, boxplot, scatter, residuals, "
                                  "dotplot, stemleaf, normal, bar or probability"),
            ("type: bar\nbars: A, B, C, D, E, F, G\n---\nGrade 9: 1, 2, 3, 4, 5, 6, 7",
             "line 8: bars: has 7 names, and each group can have 6 - put some of them together under one name, such as "
             "Other"),
            ("type: dotplot\nFriday’s quiz\n---\n1", "line 8: this line has no colon - write a setting as "
                                                     "title: Friday’s quiz, and put data under a line of three dashes"),
            ("type: boxplot\noutlier: no\n---\n1", "line 8: “outlier:” isn’t a plot setting - check the spelling, "
                                                  "or take this line out"),
            ("type: dotplot\ntitle: A\ntitle: B\n---\n1", "line 9: title: is there twice - keep one of them"),
            ("type: dotplot\ninterval: 2\n---\n1", "line 8: interval: isn’t for a dot plot - take this line out, "
                                                  "or change the type: line"),
            ("type: normal\nstandard deviation: 10.2", "line 6: there is no mean: line - add one, such as mean: 32"),
            ("type: normal\nmean: 32", "line 6: there is no standard deviation: line - add one, such as "
                                      "standard deviation: 10.2"),
            (HISTOGRAM.replace("interval: 10", "interval: 0"),
             "line 11: interval: needs a number above 0 - type one, such as 10, in place of “0”"),
            (normal.replace("32", "32 cm"),
             "line 8: mean: needs a number and nothing else - type one, such as 32, in place of “32 cm”"),
            (normal + "\nshade: 24", "line 10: shade: doesn’t say which part to shade - type 24 to 38, below 24 or "
                                    "above 38, in place of “24”"),
            ("type: scatter\nline: yes\n---\n1, 2\n2, 3",
             "line 8: line: can only be best fit - type that in place of “yes”, or take this line out"),
            ("type: bar\nstacked: maybe\n---\nBus: 1",
             "line 8: stacked: can only be yes or no - type one of them in place of “maybe”"),
            ("type: dotplot\ndata: none\n---\n1",
             "line 8: data: can only be hide - type that in place of “none”, or take this line out"),
            ("type: dotplot", "line 6: there is no data - add it under a line of three dashes"),
            ("type: boxplot\n---\nBus: 12, fifteen", "line 9: “fifteen” isn’t a number - write it in digits, with no unit"),
            ("type: boxplot\n---\nBus: 12, , 15",
             "line 9: there is no number between two commas - add the number, or take out a comma"),
            ("type: scatter\n---\n1, 2\n2",
             "line 10: a point needs two numbers - type them with a comma between, such as 2, 58"),
            ("type: bar\n---\nBus",
             "line 9: a bar needs a name and a number - type them with a colon between, such as Bus: 11"),
            ("type: bar\n---\nGrade 9: 11, 9, 5", "line 9: Grade 9 has 3 numbers, and a bar has one - name the bars on "
                                                 "a line above the dashes, such as bars: Bus, Walk, Car"),
            ("type: bar\nbars: Bus, Walk, Car\n---\nGrade 9: 11, 9",
             "line 10: Grade 9 has 2 numbers for 3 bars - give one for each: Bus, Walk, Car"),
            (normal + "\n---\n12, 15", "line 11: a normal curve has no data - take out the numbers under the dashes"),
            ("type: residuals\n---\n1, 2\n1, 3", "line 6: every point has the same first number, so there is no line of "
                                                "best fit - check the first numbers"),
            ("type: stemleaf\n---\n-3, 12",
             "line 9: a stem-and-leaf plot can’t show a number below 0 - use a histogram or a dot plot"),
            ("type: histogram\ninterval: 5\n---\n12, 15, 15171820, 22", "line 6: interval: 5 makes 3,034,363 bars - "
             "check the numbers for a missing comma, or type a larger interval"),
            ("type: stemleaf\n---\n12, 15171820", "line 6: these numbers make 1,517,182 rows - check for a missing "
                                                "comma, or use a histogram"),
        ):
            with self.subTest(expected=expected):
                self.assertEqual(self.said_of(body), expected)

    def test_each_mistake_in_a_file_names_the_file_as_typed(self):
        beside = self.content / "Unit 1"
        # Braces are a teacher's to use: they are never filled in.
        name = "{column} {value}.csv"
        (beside / name).write_text("Student,Minutes\n1,12\n2,{file}\n", encoding="utf-8")
        (beside / "Empty.csv").write_text("Student,Minutes\n", encoding="utf-8")
        (beside / "Open.csv").write_text("Minutes,How\n12,\"Bus\n15,Walk\n", encoding="utf-8")
        (beside / "Survey.xlsx").write_bytes(b"PK\x03\x04 and the rest")
        (beside / "Points.csv").write_text("Hours,Mark,Class\n1,52,\n2,absent,\n", encoding="utf-8")
        (beside / "Groups.csv").write_text("Minutes,How\n12,\n15,\n", encoding="utf-8")
        seven = "".join(f"{9 + place % 2},{how}\n" for place, how in enumerate("ABCDEFG"))
        (beside / "Seven.csv").write_text("Grade,How\n" + seven, encoding="utf-8")
        body = "type: histogram\nfile: {}\ncolumn: Minutes"
        points = "type: scatter\nfile: Points.csv\nxColumn: Hours\nyColumn: Mark"
        for typed, expected in (
            (body.replace("{}", "Not There.csv"), "line 8: Not There.csv isn’t beside the page, in the course folder or "
                                                  "in Media - check the name, or put the file beside the page"),
            (body.replace("{}", "Survey.xlsx"),
             "line 8: Survey.xlsx isn’t a CSV file - save the spreadsheet as CSV, and name that file here"),
            ("type: dotplot\nfile: Empty.csv", "line 8: there is no column: line - add one with a word from the top row "
                                               "of the file, such as column: Minutes"),
            (points.replace("\nxColumn: Hours", ""), "line 8: there is no xColumn: line - add one with a word from the "
                                                     "top row of the file, such as xColumn: Hours"),
            (points.replace("\nyColumn: Mark", ""), "line 8: there is no yColumn: line - add one with a word from the "
                                                    "top row of the file, such as yColumn: Mark"),
            (body.replace("{}", name).replace("Minutes", "Time"),
             "line 9: " + name + " has no column named Time - use a word from the top row of the file"),
            (body.replace("{}", "Empty.csv"),
             "line 9: Empty.csv has nothing under Minutes - add the numbers, or name another column"),
            (points.replace("Mark", "Class"),
             "line 10: Points.csv has nothing under Class - add the numbers, or name another column"),
            (body.replace("histogram", "boxplot").replace("{}", "Groups.csv") + "\ngroupColumn: How",
             "line 10: Groups.csv has nothing under How - add the words, or name another column"),
            ("type: bar\nfile: Groups.csv\ncolumn: How",
             "line 9: Groups.csv has nothing under How - add the words, or name another column"),
            ("type: bar\ncolumn: How", "line 8: there is no file: line - add one, such as file: Commute Survey.csv"),
            (body.replace("{}", name),
             "line 9: row 3 of " + name + " has something that isn’t a number under Minutes - type a number, or leave the cell empty"),
            (points, "line 10: row 3 of Points.csv has something that isn’t a number under Mark - type a number, "
                     "or leave the cell empty"),
            (body.replace("{}", "Empty.csv") + "\n---\n12",
             "line 11: this plot has a file: line and typed data - keep one of them"),
            ("type: bar\nfile: Seven.csv\ncolumn: How\ngroupColumn: Grade",
             "line 9: How has 7 different answers, and each group can have 6 - put some of them together under one "
             "name, such as Other"),
            ("type: bar\nfile: Groups.csv\ncolumn: How\nstacked: yes",
             "line 10: stacked: needs two groups - add a groupColumn: line, such as groupColumn: Grade, or take this "
             "line out"),
            (body.replace("{}", "Open.csv"),
             "line 8: row 2 of Open.csv has a quotation mark out of place - open the file and take it out"),
        ):
            with self.subTest(expected=expected):
                self.assertEqual(self.said_of(typed), expected)

    def test_a_cell_of_a_class_file_is_in_no_message(self):
        """Ruling 239.1: it may be a student's name. Not on the row, in what is
        printed, nor anywhere in what the build is handed."""
        (self.content / "Class.csv").write_text("Student,Minutes\nPrivateName,12\nPrivateOther,-3\n", encoding="utf-8")
        for settings in ("type: histogram\nfile: Class.csv\ncolumn: Student",
                         "type: stemleaf\nfile: Class.csv\ncolumn: Minutes",
                         "type: scatter\nfile: Class.csv\nxColumn: Minutes\nyColumn: Student"):
            with self.subTest(settings=settings):
                self.space.said.clear()
                outcome = self.prepare([page(fence(settings))])
                row, = self.rows(outcome)
                everything = repr((outcome["problems"], row, self.space.said))
                self.assertIn("Class.csv" if "stemleaf" not in settings else "below 0", row["item"])
                self.assertNotIn("Private", everything)
                self.assertNotIn("-3", everything)

    def test_a_plot_from_a_file_is_described_as_a_typed_one_is(self):
        (self.content / "Survey.csv").write_text(
            "Minutes,How,Mark\n12,Bus,50\n4,Walking,61\n15,Bus,\n9,Walking,\n", encoding="utf-8")
        for settings, expected in (
            ("type: bar\ncolumn: How\nyLabel: Students", "Bar chart. Students. 2 bars: Bus, Walking."),
            ("type: boxplot\ncolumn: Minutes\ngroupColumn: How",
             "Box plots. Bus: 2 values, from 12 to 15. Walking: 2 values, from 4 to 9."),
            ("type: scatter\nxColumn: Minutes\nyColumn: Mark\nyLabel: Mark", "Scatter plot. Mark, from 50 to 61. 2 points."),
        ):
            with self.subTest(expected=expected):
                worked = plots.work_out(settings + "\nfile: Survey.csv", "Lesson.md", self.content)
                self.assertEqual(plot_words.description(worked, None), expected)

    def test_a_mistake_with_no_sentence_yet_is_not_on_the_problems_tab(self):
        """None waits now, so one is made to."""
        with mock.patch.object(plot_words, "words_for", return_value=None):
            outcome = self.prepare([page(fence("type: dotplot\ncolumn: Minutes") + "\n" + fence("FAIL", "tikz"))])
        self.assertEqual([one["engine"] for one in outcome["problems"]], ["tikz", "statplot"])
        self.assertEqual([one["engine"] for one in figures.health_finding_facts(outcome)], ["tikz"])
        self.assertIn("plantoir: error: Unit 1/Lesson.md: plot block 1, line 2 of the block: settingMissing",
                      self.space.said)

    def test_a_plot_the_engine_does_not_draw_has_its_sentence(self):
        for word, expected in (
            ("STOPPED", "Plantoir couldn’t draw this plot - choose Report a Problem… from the Help menu"),
            ("SLEEP", "it took longer than 20 seconds to draw - preview or deploy again"),
        ):
            outcome = self.prepare([page(fence(HISTOGRAM.replace("Getting to school", word)))], job_seconds=1)
            self.assertEqual(self.rows(outcome)[0]["item"], "“Unit 1/Lesson”, plot 1: " + expected)
        self.space.command = ["/not/there"]
        outcome = self.prepare([page(fence(HISTOGRAM))])
        self.assertEqual(self.rows(outcome)[0]["item"], "“Unit 1/Lesson”, plot 1: this copy of Plantoir can’t draw plots "
                                                        "- choose Report a Problem… from the Help menu")

    # ---- What a screen reader says

    def test_a_changed_description_reaches_the_page_with_no_new_drawing(self):
        for alt in ("Most trips are short.", "One trip takes 52 {title}."):
            self.prepare([page(fence(HISTOGRAM.replace("---", f"alt: {alt}\n---")))])
            self.assertEqual(self.entries()[0]["description"], alt)
        self.assertEqual(self.space.started(), 1)

    def test_a_description_says_the_numbers_as_typed(self):
        for body, expected in (
            ("type: dotplot\n---\n3, 1.50, −2.0, 3.0", "Dot plot. 4 values, from −2.0 to 3."),
            ("type: dotplot\ntitle: {xLabel}\nxLabel: {count}\n---\n1, 2", "Dot plot: {xLabel}. {count}. 2 values, from 1 to 2."),
            ("type: scatter\nxLabel: Hours\n---\n1, 52\n2, 58", "Scatter plot. Hours, from 1 to 2. 2 points."),
            ("type: normal\nmean: 0\nstandard deviation: 1\nshade: 1.50 to −1", "Normal curve. Shaded from −1 to 1.50."),
            ("type: normal\nmean: 0\nstandard deviation: 1\nshade: Below 1", "Normal curve. Shaded below 1."),
            ("type: normal\nmean: 0\nstandard deviation: 1\nshade: above 1", "Normal curve. Shaded above 1."),
        ):
            with self.subTest(expected=expected):
                self.assertEqual(plot_words.description(plots.work_out(body, "Lesson.md", "/nowhere"), None), expected)

    def test_with_the_numbers_hidden_only_the_axes_are_said(self):
        for body, expected in (
            ("type: dotplot\nxLabel: Mark\nyLabel: Students\ndata: Hide\n---\n5, 6, 10", "Dot plot. Mark, from 4 to 10. Students."),
            ("type: normal\nxLabel: Height\nmean: 32\nstandard deviation: 10.2\nshade: 24 to 38\ndata: hide",
             "Normal curve. Height, from 12 to 52."),
            ("type: histogram\nxLabel: Mass\ninterval: 0.00001\ndata: hide\n---\n0.00001, 0.00002",
             "Histogram. Mass, from 0.00001 to 0.00003."),
        ):
            with self.subTest(expected=expected):
                worked = plots.work_out(body, "Lesson.md", "/nowhere")
                self.assertEqual(plot_words.description(worked, plot_drawing.axes(worked)), expected)

    def test_a_bar_charts_rows_are_named_and_a_list_of_numbers_is_not(self):
        for body, named in (("type: bar\n---\nBus: 3", True), ("type: boxplot\n---\nBus: 3", True),
                            ("type: boxplot\n---\n3", False), ("type: scatter\n---\n1, 2", False)):
            plot = {"body": body, "path": "Lesson.md"}
            plot_pages.work_out(plot, self.content)
            self.assertIsNone(plot["problem"])
            self.assertEqual(plot["rowsAreNamed"], named, body)

    def test_the_words_are_read_from_one_table_and_said_as_soon_as_it_has_them(self):
        contract = json.loads((contracts.contracts_dir() / "shared-rules.json").read_text(encoding="utf-8"))
        errors = contract["plotFences"]["errors"]
        for reason in errors["reasons"]:
            reason["words"] = [{"words": "WORDS FOR " + reason["reason"] + " {value}"}]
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

    def test_a_plots_row_has_its_parts_from_what_the_block_says(self):
        """#1235: the facts a plot's words need reach its row, from the block
        itself and from an engine that took too long."""
        text = fence("type: histogram\ninterval: 5\n---\n12, 15171820")
        row, = self.rows(self.prepare([page(text, source=text)]))
        self.assertEqual(row["name"], "Too many bars, line 1")
        self.assertEqual(row["whatWentWrong"], "An interval of 5 makes 3,034,363 bars.")
        self.assertEqual(row["place"], "Unit 1/Lesson, plot 1, line 1")
        plot = {"place": "Unit 1/Lesson", "engine": figures.PLOT_JOB, "key": "k", "block": 1, "body": ""}
        late = figures._located(plot, plot_pages.problem_of({"reason": "tookTooLong", "said": ""}))
        row, = self.rows({"problems": [late]})
        seconds = contracts.section("shared-rules", "figureFences", "timing", "perDiagramSeconds")
        self.assertEqual(row["name"], "Took too long to draw")
        self.assertIn(f"longer than {seconds} seconds", row["whatWentWrong"])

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
