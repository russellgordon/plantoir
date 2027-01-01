#!/usr/bin/env python3
"""
What the Problems tab says of every problem, in parts (#1235, rulings 306 and
313.4): contracts/shared-rules.json -> sectionProblems.problemParts, and the
three places that hold their own (`elsewhere`).

It reads the contract alone, so it runs wherever Python does: verify.sh, and
Windows' PythonToolchainTests.

Run:  python3 scripts/test_problem_parts.py
"""

import re
import sys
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

from site_health import filled  # noqa: E402

PARTS = ("name", "whatWentWrong", "likelyCause", "whatToDo")
PLACEHOLDER = re.compile(r"\{([A-Za-z]+)\}")
# Where each kind's reasons have their full words.
REASONS = {
    "figuresCouldNotBeDrawn": ("figureFences", "words", "reasons"),
    "geogebraSketchesNotReady": ("geogebraFences", "words", "reasons"),
    "phetSimulationsNotReady": ("phetFences", "words", "reasons"),
    "musicTunesNotRight": ("musicFences", "words", "reasons"),
    "swiftCouldNotBePrepared": ("codeRunnerBlocks", "swift", "reasons"),
    "quizzesNotReady": ("quizCallouts", "words", "problems"),
}
# Words for the machinery, which no teacher reads (CLAUDE.md rule 1).
MACHINERY = ("quartz", "docker", "container", "colima", "python", "markdown", "frontmatter", "yaml", "regex",
             "json", "fence", "parser", "the site ", "build again")


def rules(*keys):
    return contracts.section("shared-rules", *keys)


def parts(*keys):
    return rules("sectionProblems", "problemParts", *keys)


def check(name):
    for entry in rules("siteHealth", "checks"):
        if entry["name"] == name:
            return entry
    return {}


def as_list(row):
    return row if isinstance(row, list) else [row]


def own_rows():
    """Every row of problemParts: (kind, its reason, the row)."""
    for kind, entry in parts("kinds").items():
        for reason, row in entry["rows"].items():
            yield kind, reason, row
        for reason, row in entry.get("rowsWhenNothingWasSaid", {}).items():
            yield kind, reason, row
        for reason, row in entry.get("rowsWhenNotKnown", {}).items():
            yield kind, reason, row
        for reason, rows in entry.get("plotRows", {}).items():
            for row in as_list(rows):
                yield kind, "plot " + reason, row


def rows_elsewhere():
    """The rows beside their own words, with this table's names for the parts."""
    for kind, entry in parts("elsewhere").items():
        if kind == "rule":
            continue
        for reason, held in rules(*entry["rows"].split(".")).items():
            if not isinstance(held, dict):
                continue
            row = {}
            for part, key in entry["parts"].items():
                if held.get(key) is not None:
                    row[part] = held[key]
            yield (reason if kind == "theWebsiteCheck" else kind), reason, row


def every_row():
    yield from own_rows()
    yield from rows_elsewhere()


def texts(row):
    return [(part, row[part]) for part in PARTS if part in row]


class EveryProblemHasItsPartsTests(unittest.TestCase):

    def test_every_kind_is_here_or_beside_its_own_words(self):
        here = set(parts("kinds"))
        elsewhere = set(parts("elsewhere")) - {"rule", "theWebsiteCheck"}
        self.assertFalse(here & elsewhere)
        kinds = set()
        for entry in rules("sectionProblems", "kinds"):
            if entry["from"] == "check":
                self.assertIn(entry["kind"], rules("websiteCheck", "rows"))
            else:
                kinds.add(entry["kind"])
        self.assertEqual(here | elsewhere, kinds)

    def test_every_reason_has_its_row_and_every_row_its_reason(self):
        for kind, where in REASONS.items():
            with self.subTest(kind=kind):
                left_out = parts("notInTheList").get(kind, [])
                wanted = set(rules(*where)) - set(left_out)
                self.assertEqual(set(parts("kinds", kind, "rows")), wanted)
                self.assertTrue(set(left_out) <= set(rules(*where)))
        for kind in ("runnableCodeShownAsPlainCode", "quizzesReadDifferently"):
            with self.subTest(kind=kind):
                self.assertEqual(set(parts("kinds", kind, "rows")), set(check(kind)["reasons"]))
        handout = check("printPdfNotFound")
        for reason in parts("kinds", "printPdfNotFound", "rows"):
            self.assertIn(reason, handout)
        self.assertEqual(len(parts("kinds", "printPdfNotFound", "rows")), 3)
        self.assertEqual(set(parts("kinds", "courseTeachesNothing", "rows")), {"always", "aClub"})
        self.assertEqual(set(parts("kinds", "pageSettingsUnreadable", "rows")), {"always", "theFrontPage"})

    def test_every_kind_without_reasons_has_the_row_that_is_always_said(self):
        for kind, entry in parts("kinds").items():
            if kind in REASONS or kind in ("runnableCodeShownAsPlainCode", "quizzesReadDifferently",
                                           "printPdfNotFound"):
                continue
            self.assertIn("always", entry["rows"], kind)

    def test_every_sentence_of_a_plot_has_its_row_under_the_same_if(self):
        rows = parts("kinds", "figuresCouldNotBeDrawn", "plotRows")
        reasons = rules("plotFences", "errors", "reasons")
        self.assertEqual(list(rows), [entry["reason"] for entry in reasons])
        for entry in reasons:
            with self.subTest(reason=entry["reason"]):
                self.assertEqual([row.get("if") for row in as_list(rows[entry["reason"]])],
                                 [one.get("if") for one in entry["words"]])

    def test_every_figure_that_can_say_nothing_has_a_row_without_what_was_said(self):
        entry = parts("kinds", "figuresCouldNotBeDrawn")
        self.assertEqual(set(entry["rowsWhenNothingWasSaid"]), set(rules("figureFences", "words",
                                                                        "reasonsWithoutDetail")))
        for reason, row in entry["rowsWhenNothingWasSaid"].items():
            with self.subTest(reason=reason):
                self.assertNotIn("{said}", " ".join(text for _, text in texts(row)))
                self.assertEqual(row["name"], entry["rows"][reason]["name"])


    def test_a_row_for_what_is_not_known_never_asks_for_it(self):
        fields = {"undefinedCommand": "{name}", "unknownSound": "{value}", "percentPercentLine": "{line}"}
        found = set()
        for kind, entry in parts("kinds").items():
            for reason, row in entry.get("rowsWhenNothingWasSaid", {}).items():
                with self.subTest(kind=kind, reason=reason):
                    self.assertNotIn("{said}", " ".join(row.values()))
                    self.assertIn("{said}", " ".join(entry["rows"][reason].values()))
            for reason, row in entry.get("rowsWhenNotKnown", {}).items():
                with self.subTest(kind=kind, reason=reason):
                    self.assertNotIn(fields[reason], " ".join(row.values()))
                    self.assertIn(fields[reason], " ".join(entry["rows"][reason].values()))
                    found.add(reason)
        self.assertEqual(found, set(fields))


class TheShapeTests(unittest.TestCase):

    def test_every_row_has_a_name_what_went_wrong_and_what_to_do(self):
        for kind, reason, row in every_row():
            with self.subTest(kind=kind, reason=reason):
                self.assertTrue(set(row) <= set(PARTS) | {"if"}, set(row))
                for part in ("name", "whatWentWrong", "whatToDo"):
                    self.assertTrue(row.get(part, "").strip(), part)
                if "likelyCause" in row:
                    self.assertTrue(row["likelyCause"].strip())

    def test_a_name_is_a_few_words_with_one_capital_and_no_full_stop(self):
        for kind, reason, row in every_row():
            with self.subTest(kind=kind, reason=reason, name=row["name"]):
                name = row["name"]
                self.assertLessEqual(len(name.split()), 8)
                self.assertNotRegex(name, r"[.,;:!?…]$")
                self.assertNotIn("{page}", name)
                self.assertTrue(name[0].isupper() or name[0] in "{\\3", name)
                self.assertNotIn(" - ", name)

    def test_the_website_checks_reviewed_names(self):
        rows = rules("websiteCheck", "rows")
        self.assertEqual(rows["sketchLineNotUnderstood"]["name"], "Command not understood")
        self.assertEqual(rows["videoNotLoadedOnTheWebsite"]["name"], "Did not load on the website")

    def test_what_went_wrong_is_one_sentence_and_the_rest_are_sentences(self):
        for kind, reason, row in every_row():
            with self.subTest(kind=kind, reason=reason):
                self.assertNotRegex(row["whatWentWrong"], r"[.!?] [A-Z“]")
                for part, text in texts(row):
                    if part == "name":
                        continue
                    self.assertRegex(text, r"([.?!]|[.{]said}”|\{problem\})$")
                    self.assertNotIn(" - ", text)
                    self.assertNotIn("\n", text)
                    self.assertNotIn("  ", text)

    def test_the_marks_are_curly_and_no_word_is_the_machinerys(self):
        for kind, reason, row in own_rows():
            with self.subTest(kind=kind, reason=reason):
                for _, text in texts(row):
                    self.assertNotIn("'", text)
                    self.assertEqual(text.count("“"), text.count("”"), text)
                    for word in MACHINERY:
                        self.assertNotIn(word, text.lower())

    def test_a_row_that_changes_what_students_see_ends_its_cause_by_saying_so(self):
        for kind, entry in parts("kinds").items():
            endings = entry.get("endsWith")
            if endings is None:
                continue
            for _, reason, row in [one for one in own_rows() if one[0] == kind]:
                with self.subTest(kind=kind, reason=reason):
                    ends = row.get("likelyCause", "").endswith(tuple(endings))
                    self.assertEqual(ends, reason not in entry.get("endsOtherwise", []))

    def test_every_kind_with_a_page_says_what_students_see(self):
        # A kind with no `endsWith` is skipped above, so which those are is held here.
        without = {kind for kind, entry in parts("kinds").items() if "endsWith" not in entry}
        self.assertEqual(without, {"curriculumCoverageFoundNothing", "courseTeachesNothing", "handWrittenCoveragePage",
                                   "noGradedFolders", "mediaFolderMissing", "sectionIndexMissing",
                                   "filesTooLargeForCloudflare", "pageSettingsUnreadable", "linksIntoHiddenPages"})

    def test_two_problems_of_one_kind_share_a_name_only_where_the_list_says(self):
        labels = {entry["kind"]: entry["label"] for entry in rules("sectionProblems", "kinds")}
        named = {}
        for kind, reason, row in every_row():
            found = named.setdefault((labels[kind], row["name"]), [])
            if reason not in found:
                found.append(reason)
        shared = {key: reasons for key, reasons in named.items() if len(reasons) > 1}
        listed = {(one["kind"], one["name"]): one["reasons"] for one in parts("sameToATeacher")}
        self.assertEqual({key: sorted(value) for key, value in shared.items()},
                         {key: sorted(value) for key, value in listed.items()})

    def test_a_row_is_filled_only_with_what_its_full_words_are(self):
        # The values a kind has whatever its reason is.
        always = {"curriculumCoverageFoundNothing": {"course", "section"}, "courseTeachesNothing": {"course", "section"},
                  "handWrittenCoveragePage": {"page"}, "noGradedFolders": {"course", "section"},
                  "mediaFolderMissing": {"course"}, "sectionIndexMissing": {"course", "section"},
                  "filesTooLargeForCloudflare": {"file", "megabytes"}, "linksIntoHiddenPages": {"to"},
                  "printPdfNotFound": {"file"}, "figuresCouldNotBeDrawn": {"kind"},
                  "musicTunesNotRight": {"line"}, "runnableCodeShownAsPlainCode": {"language"}}
        plots = {}
        for entry in rules("plotFences", "errors", "reasons"):
            held = {"file", "column", "bars", "barCount", "kind", "seconds", "interval"}
            for one in entry["words"]:
                held |= set(PLACEHOLDER.findall(one["words"] or "")) | set(one.get("given", {}))
            plots["plot " + entry["reason"]] = held
        for kind, reason, row in own_rows():
            allowed = set(always.get(kind, set()))
            if reason in plots:
                allowed = plots[reason]
            elif kind in REASONS:
                allowed |= set(PLACEHOLDER.findall(rules(*REASONS[kind], reason)))
            elif kind == "quizzesReadDifferently" and reason == "shownWithNote":
                allowed = {"problem", "whatToDo"}
            for _, text in texts(row):
                with self.subTest(kind=kind, reason=reason):
                    # \begin{document} is LaTeX, not a value.
                    used = set(PLACEHOLDER.findall(text)) - {"document"}
                    self.assertTrue(used <= allowed, used - allowed)


class TheCasesTests(unittest.TestCase):

    def test_a_link_to_the_front_page_has_its_case(self):
        # The rule is `fill`'s; the case is run with every other one below.
        found = [case for case in parts("cases") if case["fill"].get("to") == "section1/index"]
        self.assertEqual(len(found), 1)
        row = parts("kinds", "linksIntoHiddenPages", "rows", "always")
        for part in ("whatWentWrong", "whatToDo"):
            self.assertIn("“{to}”", row[part])
        self.assertIn("the front page", parts("fill"))

    def test_every_case_is_its_row_filled(self):
        for case in parts("cases"):
            with self.subTest(case=case["name"]):
                kind = parts("kinds", case["kind"])
                fill = dict(case["fill"])
                said = fill.get("said")
                if said is not None and said and said[-1] not in ".!?…":
                    fill["said"] = said + "."
                if "near" in fill:
                    fill["near"] = fill["near"].split(", ")[0]
                if "problem" in fill:
                    found = parts("kinds", "quizzesNotReady", "rows", fill["problem"])
                    fill["problem"] = found["whatWentWrong"]
                    fill["whatToDo"] = found["whatToDo"]
                to_the_front_page = fill.get("to") == "section1/index"
                if to_the_front_page:
                    fill["to"] = "the front page"
                rows = kind["plotRows"] if case.get("plot") else kind["rows"]
                if said == "":
                    rows = kind["rowsWhenNothingWasSaid"]
                row = None
                for one in as_list(rows[case["reason"]]):
                    holds = True
                    for name, wanted in one.get("if", {}).items():
                        if wanted is True:
                            holds = holds and name in fill
                        elif isinstance(wanted, list):
                            holds = holds and fill.get(name) in wanted
                        else:
                            holds = holds and fill.get(name) == wanted
                    if holds:
                        row = one
                        break
                self.assertIsNotNone(row)
                if to_the_front_page:
                    row = {part: text.replace("“{to}”", "{to}") for part, text in texts(row)}
                name = filled(row["name"], fill)
                if "line" in fill:
                    shape = "near" if case["kind"] in parts("line", "nearKinds") else "line"
                    name = filled(parts("line", shape), {"name": name, "line": fill["line"]})
                self.assertEqual(name, case["row"])
                self.assertEqual(filled(row["whatWentWrong"], fill), case["whatWentWrong"])
                paragraphs = []
                for part in ("likelyCause", "whatToDo"):
                    if part in row:
                        paragraphs.append(filled(row[part], fill))
                self.assertEqual(paragraphs, case["paragraphs"])


if __name__ == "__main__":
    unittest.main(verbosity=0)
