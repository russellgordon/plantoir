#!/usr/bin/env python3
"""
A section's record of its problems (#717: contracts/shared-rules.json ->
sectionProblems; scripts/section_problems.py).

Every `rowCases` case through the real `made_after_build`; the site's merge
(site_said.py) replacing its rows only in its own build's record; a deploy's
refusal kept, carried and cleared; when a row was first found surviving two
builds; the build's own write through `build_site`'s facts; and the record
never failing a build.

Pure stdlib, no Docker and no network, so Windows' PythonToolchainTests runs
it too. verify.sh runs it, and drives a real broken diagram through two
sections end to end.

Run with:

    python3 scripts/test_section_problems.py
"""
import hashlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import contracts  # noqa: E402
import toolchain_paths  # noqa: E402

REPO_CONTRACTS = Path(__file__).resolve().parent.parent / "contracts"
if REPO_CONTRACTS.is_dir():
    toolchain_paths.CONTRACTS_DIR = REPO_CONTRACTS
contracts.reset_cache()

import section_problems  # noqa: E402
import site_health  # noqa: E402
import site_said  # noqa: E402

HEALTHY = {"media_target_exists": True, "section_index_exists": True}
BUILT_AT = "2026-11-01T13:00:00Z"
FIGURE = {"page": "Unit 1/Graphs", "engine": "tikz", "key": "k1", "block": 2, "line": 14, "blockLine": 3,
          "reason": "undefinedCommand", "name": "\\foo", "said": ""}
FIGURE_ID = "figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1"


def rules(*keys):
    return contracts.section("shared-rules", "sectionProblems", *keys)


def built(facts, previous=None, build_id="B2", course="MPM2D", section=1, pages=None):
    every = dict(HEALTHY)
    every.update(facts)
    return section_problems.made_after_build(previous, course, section, build_id, "preview", every,
                                             pages if pages is not None else [], BUILT_AT)


def previous_record(rows, course="MPM2D", section=1, site_said_complete=True):
    return {"version": 1, "course": course, "section": section, "buildId": "B1",
            "builtAt": "2026-10-30T08:00:00Z", "rows": rows, "siteSaidComplete": site_said_complete}


class RowCases(unittest.TestCase):

    def test_every_row_case(self):
        cases = rules("rowCases", "cases")
        self.assertGreaterEqual(len(cases), 10)
        for case in cases:
            with self.subTest(case=case["name"]):
                previous = None
                if case["previous"] is not None:
                    previous = previous_record(case["previous"]["rows"])
                record = built(case["facts"], previous)
                expect = case["expect"]
                ids = [row["id"] for row in record["rows"]]
                self.assertEqual(ids, expect["ids"])
                self.assertEqual(record["changed"]["new"], expect["new"])
                self.assertEqual(record["changed"]["gone"], expect["gone"])
                carried = [row["id"] for row in record["rows"] if row.get("carried")]
                self.assertEqual(carried, expect["carried"])
                if "pages" in expect:
                    self.assertEqual([row["page"] for row in record["rows"]], expect["pages"])
                if "firstSeen" in expect:
                    self.assertEqual([row["firstSeen"] for row in record["rows"]], expect["firstSeen"])
                for row, pieces in zip(record["rows"], expect.get("itemHas") or []):
                    for piece in pieces:
                        self.assertIn(piece, row["item"])
                for field, said in (("item", "items"), ("prompt", "prompts")):
                    if said in expect:
                        self.assertEqual([row[field] for row in record["rows"]], expect[said])

    def test_every_check_is_a_kind_and_every_kind_has_a_label_and_a_scope(self):
        kinds = section_problems.kinds()
        for entry in contracts.section("shared-rules", "siteHealth", "checks"):
            self.assertIn(entry["name"], kinds, entry["name"])
        for kind, spec in kinds.items():
            self.assertTrue(spec["label"], kind)
            self.assertIn(spec["scope"], ("page", "section", "course"), kind)
            self.assertIn(spec["from"], ("build", "site", "deploy", "check"), kind)
            if spec.get("facts"):
                self.assertIn(kind, section_problems._MAKERS, kind)
                detail = site_health._checks_by_name()[kind]["detail"]
                self.assertIn("{" + spec["item"] + "}", detail, f"{kind}'s item is a placeholder of its detail")
        state = rules("rowState")
        for kind in state["clearsAcrossSections"]:
            self.assertEqual(kinds[kind]["scope"], "page", kind)
        self.assertNotIn("linksIntoHiddenPages", state["clearsAcrossSections"])
        for kind in state["notAboutThePage"]:
            self.assertIn(kind, state["clearsAcrossSections"])

    def test_a_row_says_what_the_folder_problem_says_about_its_item(self):
        """The row is worded by the finding's own maker with the one item: its
        sentence is the singular sentence and its item the piece the
        finding's detail names - so the console, the HEALTH line and the table
        word a diagram's reason through the same function."""
        record = built({"figure_problems": [FIGURE]})
        row = record["rows"][0]
        finding = site_health.findings(dict(HEALTHY, figure_problems=[FIGURE]), "MPM2D", 1)[0]
        self.assertEqual(row["sentence"], finding.sentence)
        self.assertEqual(row["detail"], finding.detail)
        self.assertIn(row["item"], finding.detail)
        self.assertFalse(row["fixable"])
        self.assertEqual(row["reason"], "undefinedCommand")

    def test_one_row_per_item_of_a_several_finding(self):
        second = dict(FIGURE, key="k2", block=3, line=30)
        record = built({"figure_problems": [FIGURE, second]})
        self.assertEqual(len(record["rows"]), 2)
        finding = site_health.findings(dict(HEALTHY, figure_problems=[FIGURE, second]), "MPM2D", 1)[0]
        for row in record["rows"]:
            self.assertIn(row["item"], finding.detail)
            self.assertNotEqual(row["sentence"], finding.sentence, "each row is the singular sentence")

    def test_every_kind_calls_the_front_page_front_page(self):
        """Ruling 274.5: whatever is wrong on it, the table's words call the
        section's own front page "Front page", with no quotation marks, and
        the prompt, the page and the id keep its place."""
        name = site_health.front_page_name()
        self.assertEqual(name, "Front page")
        table = site_health._checks_by_name()
        # What a maker needs beside the page, so that each is worded as a build words it.
        needs = {"printPdfNotFound": {"problem": "missing", "file": "a.pdf"},
                 "linksIntoHiddenPages": {"from": "section2/index", "to": "Unit 3/Day 4"},
                 "figuresCouldNotBeDrawn": dict(FIGURE),
                 # The one reason of a Swift program that names its page.
                 "swiftCouldNotBePrepared": {"reason": "compileError", "message": "cannot find 'x' in scope"}}
        for kind in section_problems._MAKERS:
            with self.subTest(kind=kind):
                fact = {"block": 1, "n": 1, "line": 6, "blockLine": 1, "reason": "", "key": "k", "language": "Swift"}
                fact.update(needs.get(kind, {}))
                fact["page"] = "section2/index"
                row = section_problems._list_rows(kind, [fact], "MPM2D", 2, table)[0]
                self.assertTrue(row["item"].startswith(name), row["item"])
                self.assertNotIn("section2/index", row["item"])
                self.assertTrue(row["prompt"].startswith("“section2/index”"), row["prompt"])
                self.assertEqual(row["page"], "section2/index")
                self.assertTrue(row["id"].startswith(kind + "|section2/index"), row["id"])
                other = dict(fact, page="Unit 3/index")
                if kind == "linksIntoHiddenPages":
                    other["from"] = "Unit 3/index"
                kept = section_problems._list_rows(kind, [other], "MPM2D", 2, table)[0]
                self.assertTrue(kept["item"].startswith("“Unit 3/index”"), kept["item"])

    def test_a_link_to_the_front_page_calls_it_front_page(self):
        record = built({"links_into_hidden_pages": [{"from": "Unit 3/Day 4", "to": "section1/index"}]})
        self.assertEqual(record["rows"][0]["item"], "“Unit 3/Day 4” → Front page")

    def test_the_front_pages_row_has_its_own_three_paragraphs(self):
        """Beside another page with the same trouble, too: a row is worded
        with its page alone."""
        record = built({"unreadable_pages": [{"page": "Concepts/Arrays", "line": 4}, {"page": "section1/index", "line": 3}],
                        "front_page_unreadable": True})
        other, front = record["rows"]
        self.assertEqual(front["sentence"] + "\n\n" + front["detail"],
                         "Plantoir could not read the settings of the front page of MPM2D Section 1, "
                         "so it is hidden from students until they are fixed.\n\n"
                         "Until then, the website has no front page and cannot be deployed.\n\n"
                         "To fix it, open “section1/index” in Obsidian, correct the lines at the top (near line 3), "
                         "and build again.")
        self.assertIn("“Concepts/Arrays” in MPM2D Section 1", other["sentence"])
        self.assertNotIn("\n", other["detail"])

    def test_a_fixable_problem_is_fixable_in_its_row(self):
        record = built({"section_index_exists": False})
        self.assertEqual([row["kind"] for row in record["rows"]], ["sectionIndexMissing"])
        self.assertTrue(record["rows"][0]["fixable"])


class RowsInParts(unittest.TestCase):
    """What the Problems tab shows of each row (#1235, rulings 306 and 313.4):
    the contract's own words, filled, in every row either app is handed."""

    PARTS = ("name", "place", "whatWentWrong", "likelyCause", "whatToDo")
    # Every field a fact can have, so that nothing in the words is left to fill.
    EVERYTHING = {"page": "Unit 1/Graphs", "from": "Unit 1/Graphs", "to": "Unit 1/Answers", "file": "a file",
                  "block": 2, "n": 3, "line": 14, "key": "k1", "engine": "tikz", "name": "a name", "value": "a value",
                  "said": "it stopped", "id": "abcd", "megabytes": "40.0", "sim": "gas", "language": "python",
                  "limit": 5, "more": 0, "fill": {"n": 1, "lines": 2, "blanks": 1, "option": "shuffel", "count": 2}}
    # Where the full words of each kind's reasons are: a reason added there
    # with no parts makes a row here that says another reason's words.
    REASONS = {
        "figuresCouldNotBeDrawn": ("figureFences", "words", "reasons"),
        "geogebraSketchesNotReady": ("geogebraFences", "words", "reasons"),
        "phetSimulationsNotReady": ("phetFences", "words", "reasons"),
        "musicTunesNotRight": ("musicFences", "words", "reasons"),
        "swiftCouldNotBePrepared": ("codeRunnerBlocks", "swift", "reasons"),
        "quizzesNotReady": ("quizCallouts", "words", "problems"),
        "modelsNotReady": ("modelFences", "words", "reasons"),
        "circuitsNotReady": ("circuitFences", "words", "problems", "reasons"),
    }

    def assert_in_parts(self, row):
        for part in self.PARTS:
            if part == "likelyCause" and part not in row:
                continue
            self.assertTrue(row.get(part, "").strip(), part)
            left = re.findall(r"\{[A-Za-z]+\}", row[part].replace("\\begin{document}", "").replace("\\end{document}", ""))
            self.assertEqual(left, [], row[part])

    def row_of(self, kind, fact, section=1):
        return section_problems._list_rows(kind, [fact], "MPM2D", section, site_health._checks_by_name())[0]

    def reasons_of(self, kind):
        if kind in self.REASONS:
            left_out = rules("problemParts", "notInTheList").get(kind, [])
            return [one for one in contracts.section("shared-rules", *self.REASONS[kind]) if one not in left_out]
        return list(site_health._checks_by_name()[kind].get("reasons") or [])

    def test_every_kind_and_every_reason_makes_a_row_with_its_own_parts(self):
        """A row with nothing in the contract cannot be made: every kind the
        shared code writes, and every reason it has full words for."""
        made = 0
        elsewhere = rules("problemParts", "elsewhere")
        for kind, spec in section_problems.kinds().items():
            if spec["from"] == "check" or not spec.get("facts"):
                continue
            for reason in self.reasons_of(kind) or [""]:
                with self.subTest(kind=kind, reason=reason):
                    fact = dict(self.EVERYTHING, reason=reason)
                    if kind == "printPdfNotFound":
                        fact["problem"] = "missing"
                    if kind == "quizzesReadDifferently":
                        fact["problem"] = "oneChoice"
                    if reason.endswith("Near"):
                        fact["near"] = "gas-properties"
                    row = self.row_of(kind, fact)
                    self.assert_in_parts(row)
                    if kind in elsewhere:
                        words = contracts.section("shared-rules", *elsewhere[kind]["rows"].split("."), reason)
                        name = words[elsewhere[kind]["parts"]["name"]]
                    elif reason:
                        held = rules("problemParts", "kinds", kind, "rows")
                        self.assertIn(reason, held)
                        name = held[reason]["name"]
                    else:
                        name = None
                    if name is not None:
                        line = site_health.filled("{name}, line 14", {"name": name})
                        self.assertEqual(row["name"], site_health.filled(line, {"language": "Python"}))
                    made += 1
        self.assertGreater(made, 90)

    def test_every_sentence_of_a_plot_makes_a_row_with_its_own_parts(self):
        for entry in contracts.section("shared-rules", "plotFences", "errors", "reasons"):
            held = rules("problemParts", "kinds", "figuresCouldNotBeDrawn", "plotRows", entry["reason"])
            held = held if isinstance(held, list) else [held]
            self.assertEqual(len(held), len(entry["words"]), entry["reason"])
            for one, words in zip(entry["words"], held):
                with self.subTest(reason=entry["reason"], given=one["given"]):
                    facts = {"column": "Minutes", "file": "Survey.csv", "barCount": 3, "bars": "Bus, Walk, Car",
                             "interval": "5", "seconds": 20}
                    for name in list(facts):
                        if name in one.get("if", {}) or name in one["given"]:
                            del facts[name]
                    if entry["reason"] in ("noData", "notANumber", "tooManyBars") and "file" not in one["given"]:
                        del facts["file"]
                    facts.update(one["given"])
                    row = self.row_of("figuresCouldNotBeDrawn", {
                        "page": "Unit 1/Graphs", "engine": "statplot", "key": "k", "block": 1, "line": None,
                        "blockLine": 3, "reason": entry["reason"], "sentence": one["says"], "facts": facts})
                    self.assert_in_parts(row)
                    self.assertEqual(row["name"], words["name"])
                    self.assertEqual(self.what_is_wrong_with(row), [])
                    self.assertEqual(row["place"], "Unit 1/Graphs, plot 1, line 3 of the plot")
                    self.assertTrue(row["likelyCause"].endswith("where the plot should be."))

    def test_every_case_of_the_contract_is_a_row_the_build_writes(self):
        """Ruling 313.4's own seven, word for word, and the rest."""
        kinds = section_problems.kinds()
        for case in rules("problemParts", "cases"):
            with self.subTest(case=case["name"]):
                if case["kind"] == "mediaFolderMissing":
                    row, = built({"media_target_exists": False})["rows"]
                else:
                    fact = dict({"page": "Unit 3/Day 4", "key": "k", "block": 1, "n": 1}, **case["fill"])
                    fact["reason"] = case["reason"]
                    fact["engine"] = "functionplot" if fact.get("kind") == "graph" else "tikz"
                    if case.get("plot"):
                        fact.update(engine="statplot", sentence="", facts=case["fill"])
                    if kinds[case["kind"]]["from"] == "site":
                        row, = section_problems.site_rows([], [fact], "MPM2D", 1)
                    else:
                        row, = built({kinds[case["kind"]]["facts"]: [fact]})["rows"]
                self.assertEqual(row["name"], case["row"])
                self.assertEqual(row["whatWentWrong"], case["whatWentWrong"])
                said = [row[part] for part in ("likelyCause", "whatToDo") if part in row]
                self.assertEqual(said, case["paragraphs"])

    def test_the_models_and_circuits_cases_are_rows_too(self):
        for case in contracts.section("shared-rules", "modelFences", "words", "partsCases"):
            with self.subTest(case=case["name"]):
                row = self.row_of("modelsNotReady", case["problem"])
                line = case["problem"]["line"]
                self.assertEqual(row["name"], case["parts"]["name"] + ("" if line is None else f", line {line}"))
                self.assertEqual(row["place"], case["problem"]["page"] + ", " + case["parts"]["place"])
                self.assertEqual(row["whatWentWrong"], case["parts"]["wentWrong"])
                self.assertEqual(row.get("likelyCause"), case["parts"]["likelyCause"])
                self.assertEqual(row["whatToDo"], case["parts"]["whatToDo"])
        for case in contracts.section("shared-rules", "circuitFences", "words", "problems", "cases"):
            with self.subTest(case=case["name"]):
                row = self.row_of("circuitsNotReady", case["problem"])
                self.assertEqual((row["name"], row["place"], row["whatWentWrong"]),
                                 (case["row"], case["place"], case["title"]))
                said = [row[part] for part in ("likelyCause", "whatToDo") if part in row]
                self.assertEqual(said, case["paragraphs"])

    def test_every_problem_of_the_whole_section_or_course_has_its_parts(self):
        everything = {"media_target_exists": False, "section_index_exists": False, "coverage_wanted": True,
                      "hand_written_coverage_page": "Skills Map"}
        found = {}
        for facts in (dict(everything, curriculum_found=True, class_pages_found=True, graded_folders_found=False),
                      dict(everything, curriculum_found=False, class_pages_found=True),
                      dict(everything, curriculum_found=True, class_pages_found=False)):
            for row in built(facts)["rows"]:
                self.assert_in_parts(row)
                found[row["kind"]] = row
        found["filesTooLargeForCloudflare"], = section_problems.deploy_rows([("Media/talk.mp4", 40 * 1024 * 1024)],
                                                                            "MPM2D", 1)
        wanted = {kind for kind, spec in section_problems.kinds().items()
                  if spec["from"] != "check" and not spec.get("facts")}
        self.assertEqual(set(found), wanted)
        self.assertIn("“Skills Map”", found["handWrittenCoveragePage"]["whatWentWrong"])
        self.assertEqual(found["mediaFolderMissing"]["place"], rules("words", "wholeCourse"))
        self.assertEqual(found["sectionIndexMissing"]["place"], rules("words", "wholeSection"))
        large = found["filesTooLargeForCloudflare"]
        self.assertIn("“Media/talk.mp4”", large["whatWentWrong"])
        self.assertTrue(large["likelyCause"].startswith("It is 40.0 MB"), large["likelyCause"])

    def test_a_club_hears_its_own_word(self):
        facts = {"coverage_wanted": True, "curriculum_found": True, "class_pages_found": False}
        club, = built(dict(facts, class_noun="Meeting"))["rows"]
        course, = built(facts)["rows"]
        self.assertEqual(club["name"], "Meeting pages not found")
        self.assertEqual(course["name"], "Class pages not found")

    def test_the_parts_call_the_front_page_front_page(self):
        unreadable = self.row_of("pageSettingsUnreadable", {"page": "section2/index", "line": 3}, section=2)
        self.assertEqual(unreadable["place"], "Front page, near line 3")
        self.assertIn("The settings of the front page", unreadable["whatWentWrong"])
        link = self.row_of("linksIntoHiddenPages", {"from": "Unit 3/Day 4", "to": "section2/index"}, section=2)
        self.assertEqual(link["name"], "Leads to the front page")
        self.assertEqual(link["whatWentWrong"], "This page links to the front page, which is hidden from students.")
        self.assertEqual(link["whatToDo"], "Publish the front page, or take the link off the page.")
        for part in self.PARTS:
            self.assertNotIn("“", link[part])
        self.assertEqual(link["place"], "Unit 3/Day 4")

    def test_the_grey_place_says_what_is_known(self):
        quiz = {"page": "Unit 1/Quiz", "reason": "oneChoice", "fill": {}}
        self.assertEqual(self.row_of("quizzesNotReady", dict(quiz, n=2, line=9))["place"],
                         "Unit 1/Quiz, question 2, line 9")
        self.assertEqual(self.row_of("quizzesNotReady", dict(quiz, n=2, line=None))["place"], "Unit 1/Quiz, question 2")
        self.assertEqual(self.row_of("quizzesNotReady", dict(quiz, n=None, line=9))["place"], "Unit 1/Quiz, line 9")
        self.assertEqual(self.row_of("quizzesNotReady", dict(quiz, n=None, line=None))["place"], "Unit 1/Quiz")
        self.assertEqual(self.row_of("figuresCouldNotBeDrawn", FIGURE)["place"], "Unit 1/Graphs, diagram 2, line 14")
        within = self.row_of("figuresCouldNotBeDrawn", dict(FIGURE, line=None))
        self.assertEqual(within["place"], "Unit 1/Graphs, diagram 2, line 3 of the diagram")
        self.assertEqual(within["name"], "Command not known", "a line within the block is not the page's")

    def test_what_a_teacher_typed_is_never_filled_again(self):
        row = self.row_of("figuresCouldNotBeDrawn", dict(FIGURE, page="{kind} notes", name="{line}"))
        self.assertEqual(row["place"], "{kind} notes, diagram 2, line 14")
        self.assertIn("“{line}”", row["whatWentWrong"])

    def test_the_record_on_the_disk_has_the_parts_from_all_three_writers(self):
        folder = Path(tempfile.mkdtemp(prefix="plantoir-parts-"))
        try:
            facts = dict(HEALTHY, figure_problems=[FIGURE])
            section_problems.write_after_build(folder, "MPM2D", 1, "B1", "preview", facts, [], printer=str)
            path = folder / section_problems.RECORD_FILE
            section_problems.merge_site_said(
                path, "B1", [{"page": "Unit 1/Code", "language": "java", "block": 1, "line": 3,
                              "reason": "blockNotPrepared", "key": "c"}], [], "MPM2D", 1, printer=str)
            section_problems.record_deploy_refusals(folder, "B1", "MPM2D", "1", [("big.pdf", 26 * 1024 * 1024)],
                                                    printer=str)
            found = section_problems.read(path)["rows"]
            self.assertEqual([row["from"] for row in found], ["build", "site", "deploy"])
            for row in found:
                self.assert_in_parts(row)
        finally:
            shutil.rmtree(folder)

    # What a real problem can come without (music._located leaves an empty
    # field out; a figure's are None), on any kind.
    MAY_BE_EMPTY = ("name", "value", "line", "blockLine", "said", "near", "more")
    # These take their name from a match in the engine's own message, or from
    # the setting that was read, so it is never empty.
    ALWAYS_NAMED = ("missingPackage", "unknownName", "needsTimesSign", "numberExpected", "trueOrFalseExpected")
    # Rows chosen from another reason and a field, which is what a problem holds.
    CHOSEN_FROM = {"simulationNotFoundNear": "simulationNotFound", "unknownSoundNear": "unknownSound",
                   "abcSaidMore": "abcSaid"}
    # Words about an empty value are still to be written for a model's four settings.
    NO_WORDS_YET = {("modelsNotReady", reason) for reason in
                    ("numberExpected", "trueOrFalseExpected", "viewNotKnown", "colourNotKnown")}

    def what_is_wrong_with(self, row):
        text = "\n".join(row[part] for part in self.PARTS if part in row)
        wrong = re.findall(r"\{[A-Za-z]+\}", text.replace("\\begin{document}", "").replace("\\end{document}", ""))
        wrong += re.findall(r"“[\s.:]*”|\bNone\b(?! of this question)|  ", text)
        return wrong

    def test_no_row_shows_a_placeholder_or_an_empty_quotation(self):
        """Every kind and every reason, without each field a problem can lack,
        left out, None or empty, and then without all of them."""
        excused = set()
        for kind, spec in section_problems.kinds().items():
            if spec["from"] == "check" or not spec.get("facts"):
                continue
            for reason in self.reasons_of(kind) or [""]:
                for lacking in [(field,) for field in self.MAY_BE_EMPTY] + [self.MAY_BE_EMPTY]:
                    for emptied in ("left out", None, ""):
                        fact = dict(self.EVERYTHING, reason=self.CHOSEN_FROM.get(reason, reason),
                                    near="gas-properties", more=2,
                                    problem="missing" if kind == "printPdfNotFound" else "oneChoice")
                        for field in lacking:
                            if field == "name" and reason in self.ALWAYS_NAMED:
                                continue
                            fact.pop(field, None)
                            if emptied != "left out" and not (emptied == "" and field in ("line", "blockLine")):
                                fact[field] = emptied
                        wrong = self.what_is_wrong_with(self.row_of(kind, fact))
                        if wrong and (kind, reason) in self.NO_WORDS_YET:
                            self.assertEqual(wrong, ["“”"])
                            excused.add((kind, reason))
                            continue
                        with self.subTest(kind=kind, reason=reason, lacking=lacking, emptied=emptied):
                            self.assertEqual(wrong, [])
        self.assertEqual(excused, self.NO_WORDS_YET, "one with words now leaves the list")

    def test_a_tunes_setting_with_nothing_after_it(self):
        """Through the code that reads and places a tune's problems."""
        import music
        for setting in ("% sound:", "% chords:", "% sound V:1:"):
            with self.subTest(setting=setting):
                body = setting + "\nX:1\nK:C\nV:1\nCDEF|"
                problem, = music.tune_as_played(body, music.read_settings(body))["problems"]
                found = {"place": "Unit 1/Songs", "block": 1, "key": "k", "fileLine": 4}
                row = self.row_of("musicTunesNotRight", music._located(found, problem))
                self.assertEqual(row["name"], "No sound named, line 5")
                self.assertEqual(row["whatWentWrong"], "This line doesn’t say which sound to use.")

    def test_a_name_with_nothing_after_it_is_nothing_given(self):
        import geogebra
        import phet
        problem, = phet.read_fence("sim:")["problems"]
        row = self.row_of("phetSimulationsNotReady", dict(problem, page="A", key="k", line=3))
        self.assertEqual(row["name"], "No simulation named, line 3")
        self.assertIsNone(geogebra.material_id_of(geogebra.read_fence("material_id:")["settings"]["material_id"]))
        row = self.row_of("geogebraSketchesNotReady", {"page": "A", "key": "k", "reason": "materialNotUnderstood",
                                                       "value": None})
        self.assertEqual(row["name"], "No sketch given")

    def test_a_command_inside_anothers_braces_has_no_name(self):
        r"""What the engine answers for \node {\textbf{\vectr}}; (a real
        drawing, 2027-01-01): LaTeX's line ends in the brace, not the command."""
        row = self.row_of("figuresCouldNotBeDrawn", dict(FIGURE, name=None, said="Undefined control sequence."))
        self.assertEqual(row["name"], "Command not known, line 14")
        self.assertEqual(row["whatWentWrong"], "This diagram has a command LaTeX doesn’t know.")

    def test_each_problem_of_a_handout_has_its_own_words(self):
        """The three problems page_features.py gives."""
        rows_of = rules("problemParts", "kinds", "printPdfNotFound", "rows")
        for problem, reason in (("missing", "pageMissing"), ("notAPdf", "pageNotAPdf"), ("hasAPath", "pageHasAPath")):
            with self.subTest(problem=problem):
                row = self.row_of("printPdfNotFound", {"page": "A", "file": "a.pdf", "problem": problem})
                self.assertEqual(row["name"], rows_of[reason]["name"])

    def test_the_further_mistakes_of_a_tune_are_counted(self):
        fact = {"page": "A", "block": 1, "key": "k", "line": 3, "reason": "abcSaid", "said": "Unknown character"}
        self.assertIn(" 2 more came after it.", self.row_of("musicTunesNotRight", dict(fact, more=2))["likelyCause"])
        self.assertNotIn("more", self.row_of("musicTunesNotRight", dict(fact, more=0))["likelyCause"])

    def test_the_numbers_said_are_the_contracts(self):
        def held(*keys):
            return contracts.section("shared-rules", *keys)

        swift = held("codeRunnerBlocks", "swift")
        download = swift["downloadGigabytes"]["windows" if os.name == "nt" else "mac"]
        late = self.row_of("figuresCouldNotBeDrawn", dict(FIGURE, reason="tookTooLong", name=None))
        self.assertIn(f" {held('figureFences', 'timing', 'perDiagramSeconds')} seconds ", late["whatWentWrong"])
        large = self.row_of("geogebraSketchesNotReady", dict(self.EVERYTHING, reason="fileTooLarge"))
        self.assertIn(f" at most {held('geogebraFences', 'files', 'largestFileMegabytes')} MB", large["likelyCause"])
        room = self.row_of("swiftCouldNotBePrepared", dict(self.EVERYTHING, reason="noRoom"))
        self.assertIn(f" {swift['room']['needGigabytes']} GB", room["likelyCause"])
        fetched = self.row_of("swiftCouldNotBePrepared", dict(self.EVERYTHING, reason="notDownloaded"))
        self.assertIn(f" {download} GB", fetched["whatToDo"])

    def test_the_contract_lists_the_parts_among_a_rows_fields(self):
        row = self.row_of("figuresCouldNotBeDrawn", FIGURE)
        for part in self.PARTS:
            self.assertIn(part, row)
            self.assertRegex(rules("file", "fields"), rf"\b{part}\b")


class Prompts(unittest.TestCase):

    def test_a_prompt_is_one_bounded_line_with_no_percent_and_no_double_quote(self):
        said = "! Undefined control sequence.\nl.4 \\foo % a comment \"quoted\"\n" + "x" * 900
        record = built({"figure_problems": [dict(FIGURE, reason="texSaid", said=said)]})
        prompt = record["rows"][0]["prompt"]
        self.assertNotIn("\n", prompt)
        self.assertNotIn("%", prompt)
        self.assertNotIn('"', prompt)
        self.assertLessEqual(len(prompt), rules("prompt", "maxCharacters"))
        self.assertTrue(prompt.endswith("…"))

    def test_a_percent_sign_is_written_as_words_between_spaces(self):
        """#717 review L2: "50% done" read "50percent sign done"."""
        self.assertEqual(section_problems.prompt_line("50% done, 100%"),
                         "50 percent sign done, 100 percent sign")

    def test_ten_prompts_fit_a_windows_command_line_with_room_to_spare(self):
        self.assertLess(10 * rules("prompt", "maxCharacters"), 8191 // 2)


class FirstSeen(unittest.TestCase):

    def test_two_builds_keep_when_it_was_first_found(self):
        folder = Path(tempfile.mkdtemp())
        try:
            facts = dict(HEALTHY, figure_problems=[FIGURE])
            said = []
            section_problems.write_after_build(folder, "MPM2D", 1, "B1", "preview", facts, ["Unit 1/Graphs"],
                                               printer=said.append, built_at="2026-10-30T08:00:00Z")
            section_problems.write_after_build(folder, "MPM2D", 1, "B2", "deploy", facts, ["Unit 1/Graphs"],
                                               printer=said.append, built_at=BUILT_AT)
            record = section_problems.read(folder / section_problems.RECORD_FILE)
            self.assertEqual(record["rows"][0]["firstSeen"], "2026-10-30T08:00:00Z")
            self.assertEqual(record["rows"][0]["lastSeen"], BUILT_AT)
            self.assertEqual(record["occasion"], "deploy")
            self.assertEqual(record["changed"], {"new": [], "gone": []})
            prefix = section_problems.marker_prefix()
            markers = [json.loads(line[len(prefix):]) for line in said if line.startswith(prefix)]
            self.assertEqual([(m["new"], m["gone"], m["rows"]) for m in markers], [(1, 0, 1), (0, 0, 1)])
            self.assertEqual(markers[1]["alertKey"], "B2")
        finally:
            shutil.rmtree(folder)

    def test_another_sections_or_courses_record_is_not_the_previous_one(self):
        record = built({"figure_problems": [FIGURE]},
                       previous_record([{"id": FIGURE_ID, "from": "build", "firstSeen": "2026-10-01T00:00:00Z"}],
                                       section=2))
        self.assertEqual(record["before"], [])
        self.assertEqual(record["rows"][0]["firstSeen"], BUILT_AT)


class TheSiteSays(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp())
        self.path = self.folder / section_problems.RECORD_FILE

    def tearDown(self):
        shutil.rmtree(self.folder)

    def _write(self, record):
        self.path.write_text(json.dumps(record), encoding="utf-8")

    def _carried_site_row(self):
        return {"id": "runnableCodeShownAsPlainCode|Unit 2/Loops|python|k1", "kind": "runnableCodeShownAsPlainCode",
                "page": "Unit 2/Loops", "from": "site", "firstSeen": "2026-10-30T08:00:00Z", "carried": True}

    def test_the_site_saying_nothing_takes_its_carried_rows_away(self):
        record = built({}, previous_record([self._carried_site_row()]))
        self.assertTrue(record["rows"][0]["carried"])
        self._write(record)
        said = []
        section_problems.merge_site_said(self.path, "B2", [], [], "MPM2D", 1, printer=said.append)
        merged = section_problems.read(self.path)
        self.assertEqual(merged["rows"], [])
        self.assertTrue(merged["siteSaidComplete"])
        self.assertEqual(merged["changed"]["gone"], ["runnableCodeShownAsPlainCode|Unit 2/Loops|python|k1"])
        self.assertEqual(merged["alertKey"], "B2", "the site's merge keeps the build's alert key")
        self.assertEqual(len(said), 1)

    def test_the_site_saying_again_keeps_when_it_was_first_found(self):
        self._write(built({}, previous_record([self._carried_site_row()])))
        section_problems.merge_site_said(
            self.path, "B2",
            [{"page": "Unit 2/Loops", "language": "python", "block": 1, "key": "k1", "line": 6,
              "reason": "blockNotPrepared"}],
            [], "MPM2D", 1, printer=lambda line: None)
        merged = section_problems.read(self.path)
        self.assertEqual(len(merged["rows"]), 1)
        self.assertEqual(merged["rows"][0]["firstSeen"], "2026-10-30T08:00:00Z")
        self.assertNotIn("carried", merged["rows"][0])
        self.assertEqual(merged["changed"], {"new": [], "gone": []})

    def test_only_its_own_builds_record(self):
        self._write(built({}, previous_record([self._carried_site_row()]), build_id="B3"))
        before = self.path.read_bytes()
        said = []
        section_problems.merge_site_said(self.path, "B2", [], [], "MPM2D", 1, printer=said.append)
        self.assertEqual(self.path.read_bytes(), before)
        self.assertEqual(said, [])

    def test_site_said_merges_through_its_command_line_after_its_health_line(self):
        self._write(built({}, previous_record([self._carried_site_row()])))
        payload = {"course": "MPM2D", "section": 1, "places": {}, "swiftNamed": [],
                   "problems": {"file": str(self.path), "buildId": "B2"},
                   "blocks": [{"page": "Units/Other.md", "language": "python", "block": 1,
                               "reason": "blockNotPrepared", "code": "print(1)"}]}
        printed = []
        site_said.say(payload, printer=printed.append)
        health = site_health.marker_prefix()
        problems = section_problems.marker_prefix()
        order = [line.split(":")[0] + ":" for line in printed if line.startswith("PLANTOIR_")]
        self.assertEqual(order, [health, problems])
        merged = section_problems.read(self.path)
        key = hashlib.sha256(b"print(1)").hexdigest()
        self.assertEqual([row["id"] for row in merged["rows"]], [f"runnableCodeShownAsPlainCode|Units/Other|python|{key}"])

    def test_a_side_file_names_the_record_only_when_given_one(self):
        output = self.folder / "site"
        site_said.write_side_file(output, "MPM2D", 1, {}, [], self.folder)
        written = json.loads((output / "quartz" / site_said.SIDE_FILE).read_text(encoding="utf-8"))
        self.assertNotIn("problems", written)
        site_said.write_side_file(output, "MPM2D", 1, {}, [], self.folder,
                                  problems={"file": self.path, "buildId": "B2"})
        written = json.loads((output / "quartz" / site_said.SIDE_FILE).read_text(encoding="utf-8"))
        self.assertEqual(written["problems"], {"file": str(self.path), "buildId": "B2"})


class TheDeployRefuses(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp())
        self.path = self.folder / section_problems.RECORD_FILE

    def tearDown(self):
        shutil.rmtree(self.folder)

    def test_a_refusal_is_a_row_with_a_new_alert_key_and_none_clears_it(self):
        self.path.write_text(json.dumps(built({"figure_problems": [FIGURE]})), encoding="utf-8")
        said = []
        section_problems.record_deploy_refusals(self.folder, "B2", "MPM2D", "1",
                                                [("Media/talk.mp4", 40 * 1024 * 1024)], printer=said.append)
        record = section_problems.read(self.path)
        self.assertEqual([row["id"] for row in record["rows"]], [FIGURE_ID, "filesTooLargeForCloudflare|Media/talk.mp4"])
        refusal = record["rows"][1]
        words = rules("deployRefusals", "filesTooLargeForCloudflare")
        self.assertEqual(refusal["sentence"], site_health.filled(words["sentence"], {"course": "MPM2D", "section": "1"}))
        self.assertEqual(refusal["item"], "Media/talk.mp4 (40.0 MB)")
        self.assertEqual(record["section"], 1)
        self.assertNotEqual(record["alertKey"], "B2", "a newly refused deploy keys a new alert")
        self.assertIn("filesTooLargeForCloudflare|Media/talk.mp4", record["changed"]["new"])
        # A preview carries it, never clears it.
        again = built({"figure_problems": [FIGURE]}, record, build_id="B3")
        self.assertEqual([row["id"] for row in again["rows"] if row.get("carried")],
                         ["filesTooLargeForCloudflare|Media/talk.mp4"])
        self.path.write_text(json.dumps(again), encoding="utf-8")
        # A deploy that reaches the check with nothing too large clears it.
        section_problems.record_deploy_refusals(self.folder, "B3", "MPM2D", "1", [], printer=said.append)
        cleared = section_problems.read(self.path)
        self.assertEqual([row["id"] for row in cleared["rows"]], [FIGURE_ID])
        self.assertEqual(cleared["alertKey"], "B3")

    def test_a_course_that_no_longer_goes_to_cloudflare_drops_the_refusal_at_its_next_build(self):
        """#717 review M1: deploy.sh's folder path never enters the Python,
        so the build drops a Cloudflare refusal once the course no longer
        goes there; while it still does, the build carries it."""
        refused = section_problems.deploy_rows([("Media/talk.mp4", 40 * 1024 * 1024)], "MPM2D", 1)
        for row in refused:
            row["firstSeen"] = "2026-10-30T08:00:00Z"
        previous = previous_record(refused)
        facts = dict(HEALTHY)
        to_a_folder = {"deploy_target": "local_folder"}
        both = {"deploy_target": "local_folder", "additional_deploy_targets": [{"type": "cloudflare_pages"}]}
        folder = Path(tempfile.mkdtemp())
        try:
            (folder / section_problems.RECORD_FILE).write_text(json.dumps(previous), encoding="utf-8")
            section_problems.write_after_build(folder, "MPM2D", 1, "B2", "deploy", facts, [],
                                               printer=lambda line: None, config=both)
            kept = section_problems.read(folder / section_problems.RECORD_FILE)
            self.assertEqual([row["id"] for row in kept["rows"]], ["filesTooLargeForCloudflare|Media/talk.mp4"])
            section_problems.write_after_build(folder, "MPM2D", 1, "B3", "deploy", facts, [],
                                               printer=lambda line: None, config=to_a_folder)
            dropped = section_problems.read(folder / section_problems.RECORD_FILE)
            self.assertEqual(dropped["rows"], [])
            self.assertEqual(dropped["changed"]["gone"], ["filesTooLargeForCloudflare|Media/talk.mp4"])
        finally:
            shutil.rmtree(folder)
        self.assertTrue(section_problems.cloudflare_is_a_destination(None), "unreadable settings never drop it")
        self.assertTrue(section_problems.cloudflare_is_a_destination({"deploy_target": "cloudflare_pages"}))

    def test_a_swift_program_and_a_block_of_code_are_known_by_their_content(self):
        """#717 review L7: a block moved down the page keeps its row."""
        swift = {"page": "Unit 2/Swift", "block": 1, "key": "s1", "line": 5, "blockLine": None,
                 "reason": "notCompiled", "said": ""}
        first = built({"swift_problems": [swift]})
        moved = built({"swift_problems": [dict(swift, block=3, line=40)]}, previous_record(first["rows"]))
        self.assertEqual(moved["changed"], {"new": [], "gone": []})
        code = {"page": "Unit 2/Loops", "language": "python", "block": 1, "key": "c1", "line": 6,
                "reason": "blockNotPrepared"}
        rows = section_problems.site_rows([code], [], "MPM2D", 1)
        again = section_problems.site_rows([dict(code, block=4, line=60)], [], "MPM2D", 1)
        self.assertEqual(rows[0]["id"], again[0]["id"])

    def test_nothing_refused_and_nothing_kept_writes_nothing(self):
        said = []
        section_problems.record_deploy_refusals(self.folder, "B1", "MPM2D", "1", [], printer=said.append)
        self.assertFalse(self.path.exists())
        self.assertEqual(said, [])

    def test_a_section_with_no_record_gets_one_for_the_refusal(self):
        section_problems.record_deploy_refusals(self.folder, "B1", "MPM2D", "1", [("big.pdf", 26 * 1024 * 1024)],
                                                printer=lambda line: None)
        record = section_problems.read(self.path)
        self.assertEqual(record["pagesShown"], [])
        self.assertEqual(record["rows"][0]["kind"], "filesTooLargeForCloudflare")

    def test_deploy_py_clears_only_a_course_that_no_longer_goes_to_cloudflare(self):
        import deploy
        course = self.folder / "COURSE"
        course.mkdir()
        self.assertTrue(deploy.deploys_to_cloudflare(course), "unreadable settings never clear on a guess")
        (course / "course_config.json").write_text(json.dumps({"deploy_target": "netlify"}), encoding="utf-8")
        self.assertFalse(deploy.deploys_to_cloudflare(course))
        (course / "course_config.json").write_text(json.dumps(
            {"deploy_target": "netlify", "additional_deploy_targets": [{"type": "cloudflare_pages"}]}), encoding="utf-8")
        self.assertTrue(deploy.deploys_to_cloudflare(course))


class NeverBreaksABuild(unittest.TestCase):

    def test_a_record_that_cannot_be_written_is_one_plain_line(self):
        folder = Path(tempfile.mkdtemp())
        try:
            blocker = folder / "section1"
            blocker.write_text("a file where the folder belongs", encoding="utf-8")
            said = []
            section_problems.write_after_build(blocker, "MPM2D", 1, "B1", "preview", dict(HEALTHY), [],
                                               printer=said.append)
            self.assertEqual(len(said), 1)
            self.assertTrue(said[0].startswith("ℹ️  "))
            self.assertNotIn("PLANTOIR_", said[0])
        finally:
            shutil.rmtree(folder)

    def test_a_record_a_reader_holds_open_is_replaced_once_the_reader_lets_go(self):
        # #734 review, finding 2: on Windows os.replace is refused while the
        # app has the record open (any sharing). The writer tries again; a
        # reader that holds it for 150 ms costs a wait, not the record.
        import threading
        folder = Path(tempfile.mkdtemp())
        try:
            path = folder / section_problems.RECORD_FILE
            path.write_text('{"version": 1, "rows": []}', encoding="utf-8")
            held = open(path, "r", encoding="utf-8")
            threading.Timer(0.15, held.close).start()
            section_problems._write(path, {"version": 1, "rows": [], "buildId": "B9"})
            self.assertEqual(json.loads(path.read_text(encoding="utf-8"))["buildId"], "B9")
        finally:
            shutil.rmtree(folder, ignore_errors=True)

    def test_an_unreadable_previous_record_is_no_previous_record(self):
        folder = Path(tempfile.mkdtemp())
        try:
            (folder / section_problems.RECORD_FILE).write_text("{not json", encoding="utf-8")
            section_problems.write_after_build(folder, "MPM2D", 1, "B1", "preview",
                                               dict(HEALTHY, figure_problems=[FIGURE]), [], printer=lambda line: None)
            record = section_problems.read(folder / section_problems.RECORD_FILE)
            self.assertEqual(record["changed"]["new"], [FIGURE_ID])
        finally:
            shutil.rmtree(folder)


class TheMarker(unittest.TestCase):

    def test_the_example_is_what_the_code_prints(self):
        example = rules("marker", "examples")[0]
        prefix = section_problems.marker_prefix()
        payload = json.loads(example[len(prefix):])
        said = []
        record = {"course": payload["course"], "section": payload["section"], "buildId": payload["buildId"],
                  "alertKey": payload["alertKey"], "rows": [{}] * payload["rows"],
                  "changed": {"new": [""] * payload["new"], "gone": [""] * payload["gone"]}}
        section_problems.announce(record, printer=said.append)
        self.assertEqual(said, [example])

    def test_the_marker_is_machinery(self):
        rule = contracts.section("shared-rules", "transcriptStripping", "machineLines", "rule")
        self.assertIn("PLANTOIR_", rule)
        self.assertRegex(section_problems.marker_prefix(), r"^PLANTOIR_[A-Z_]+:$")


class TheBuildWritesIt(unittest.TestCase):
    """build_site.py writes the record in its ALWAYS section, after the pages
    it shows are known and before the links checklist's offer (source order,
    the way test_build_started_marker pins its own)."""

    def test_the_record_is_written_after_the_pages_shown_and_before_the_offer(self):
        source = (Path(__file__).resolve().parent / "build_site.py").read_text(encoding="utf-8")
        pages = source.index("    visible_places_here = _visible_places(content_root)\n")
        record = source.index("    section_problems.write_after_build(")
        offer = source.index("    _offer_the_links_checklist(content_root, course_dir, course_code, section_number,\n"
                             "                               frozen_course, _this_build_id,")
        health = source.index("    site_health.announce_or_stay_quiet(health_facts, course_code, section_number)")
        quartz = source.index("    _write_site_said(output_dir, content_root, course_code, section_number, swift_here,")
        self.assertLess(health, pages)
        self.assertLess(pages, record)
        self.assertLess(record, offer)
        self.assertLess(record, quartz)


if __name__ == "__main__":
    unittest.main()
