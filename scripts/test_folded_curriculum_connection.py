#!/usr/bin/env python3
"""
A page's Curriculum connection FOLDED INTO A BOX gives the same course as the
same page with it LISTED IN FULL (#1070): the same coverage map, the same
pages taught, the same install with and without the curriculum pages.

The cases are `contracts/shared-rules.json` -> `curriculumRules.connectionForms`.
Beyond them, whole example courses are rewritten into boxes here and the maps
compared. The Course Settings choice (`rewrite`, `courseChange`, `courseSettings`,
`assistant`) is each app's own code; the rule is written out once here, in
`in_a_box` and `in_full`, so its cases are held to the build's and the
installer's own functions. That the printed page leaves the box off is the site's own code:
scripts/check_print_rules_against_the_site.py and browser-checks/print_handout.mjs.

Pure Python, temporary folders, no Docker.
"""
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

scripts_dir = Path(__file__).resolve().parent
if str(scripts_dir) not in sys.path:
    sys.path.insert(0, str(scripts_dir))

import build_site  # noqa: E402
import contracts  # noqa: E402
import markdown_code  # noqa: E402
import setup_course  # noqa: E402
import toolchain_paths  # noqa: E402

REPO = scripts_dir.parent
START = "%%curriculum-start%%"
END = "%%curriculum-end%%"
HEADING = "## Curriculum connection"
BOX = "> [!INFO]- Curriculum connection"


def setUpModule():
    if (REPO / "contracts").is_dir():
        toolchain_paths.CONTRACTS_DIR = REPO / "contracts"
    contracts.reset_cache()


def forms() -> dict:
    return contracts.section("shared-rules", "curriculumRules", "connectionForms")


def write(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as handle:
        handle.write(text)


def folded(text: str) -> str:
    """The page with each marked connection that opens with the heading put in a box."""
    result = []
    lines = text.split("\n")
    index = 0
    while index < len(lines):
        result.append(lines[index])
        is_connection = (lines[index].strip() == START and index + 1 < len(lines)
                         and lines[index + 1].strip() == HEADING)
        index += 1
        if not is_connection:
            continue
        result.append(BOX)
        index += 1
        while lines[index].strip() != END:
            result.append(("> " + lines[index]).rstrip())
            index += 1
    return "\n".join(result)


# The Course Settings rewrite (`rewrite`), written out so that its cases can be
# held to the build. Each app has its own; this is the rule they both follow.

def without_line_end(line: str) -> str:
    return line[:-1] if line.endswith("\r") else line


def opens_with(line: str, opening: str) -> bool:
    """The line is `opening`, whatever spaces and carriage return end it."""
    return line.startswith(opening) and line[len(opening):].strip() == ""


class PageLines:
    """A page's lines, and which of them are in code or in a %% comment."""

    def __init__(self, text: str):
        self.lines = text.split("\n")
        code = markdown_code.code_ranges(text)
        no_words = markdown_code.not_a_link_ranges(text)
        self.in_code = []
        self.hidden = []
        start = 0
        for line in self.lines:
            self.in_code.append(markdown_code.is_in_code(code, start))
            self.hidden.append(markdown_code.is_in_code(no_words, start))
            start += len(line) + 1

    def is_heading(self, index: int) -> bool:
        return opens_with(self.lines[index], HEADING) and not self.hidden[index]

    def is_box(self, index: int) -> bool:
        return opens_with(self.lines[index], BOX) and not self.hidden[index]

    def ends_a_connection(self, index: int) -> bool:
        line = self.lines[index]
        if line.strip() in (START, END):
            return not self.in_code[index]
        heading = re.match(r" {0,3}#{1,2}([ \t\r]|$)", line)
        return (heading is not None and not self.hidden[index]) or self.is_box(index)

    def end_of_section(self, index: int) -> int:
        """Just past the last line under the heading at `index` that is not empty.
        A smaller heading does not end it here: that is `owed` (aSmallerHeading)."""
        end = index + 1
        while end < len(self.lines) and not self.ends_a_connection(end):
            end += 1
        while end > index + 1 and self.lines[end - 1].strip() == "":
            end -= 1
        return end

    def end_of_box(self, index: int) -> int:
        end = index + 1
        while end < len(self.lines) and self.lines[end].startswith(">"):
            end += 1
        return end


def stands_under_a_quote(lines: list) -> bool:
    """The last of `lines`, passing over every line of one space, is in a quote or a box."""
    index = len(lines) - 1
    while index >= 0 and without_line_end(lines[index]) == " ":
        index -= 1
    return index >= 0 and lines[index].startswith(">")


def in_a_box(text: str) -> str:
    """The page with every connection listed in full folded into a box."""
    page = PageLines(text)
    result = []
    index = 0
    while index < len(page.lines):
        line = page.lines[index]
        if not page.is_heading(index):
            result.append(line)
            index += 1
            continue
        carriage_return = "\r" if line.endswith("\r") else ""
        if stands_under_a_quote(result):
            result.append(" " + carriage_return)
        result.append(BOX + line[len(HEADING):])
        end = page.end_of_section(index)
        index += 1
        if index < end and page.lines[index].strip() != "":
            result.append("> " + carriage_return)
        while index < end:
            held = page.lines[index]
            result.append((">" if without_line_end(held) == "" else "> ") + held)
            index += 1
    return "\n".join(result)


def in_full(text: str) -> str:
    """The page with every connection folded into a box listed in full."""
    page = PageLines(text)
    result = []
    index = 0
    while index < len(page.lines):
        line = page.lines[index]
        if not page.is_box(index):
            result.append(line)
            index += 1
            continue
        above = page.lines[:index]
        if above and without_line_end(above[-1]) == " " and stands_under_a_quote(above):
            result.pop()
        result.append(HEADING + line[len(BOX):])
        end = page.end_of_box(index)
        index += 1
        if index < end and without_line_end(page.lines[index]) == "> ":
            index += 1
        while index < end:
            held = page.lines[index]
            result.append(held[2:] if held.startswith("> ") else held[1:])
            index += 1
    return "\n".join(result)


REWRITES = {"folded": in_a_box, "listed": in_full}


def is_class_page(path: str, class_folders: list) -> bool:
    """`rewrite.classPages`: in a class folder, and not that folder's index."""
    *folders, name = path.lower().split("/")
    return name != "index.md" and any(folder.lower() in folders for folder in class_folders)


def with_expectations(text: str, codes: list, form: str) -> str:
    """The page with these expectations added, as `assistant.rule` says."""
    page = PageLines(text)
    carriage_return = "\r" if "\r\n" in text else ""
    embeds = [f"![[{code}]]" for code in codes]
    for index in range(len(page.lines)):
        if page.is_heading(index):
            end, prefix = page.end_of_section(index), ""
        elif page.is_box(index):
            end, prefix = page.end_of_box(index), "> "
        else:
            continue
        before, after = page.lines[:end], page.lines[end:]
        added = [line + carriage_return for embed in embeds for line in (prefix.rstrip(), prefix + embed)]
        if not after:
            # The page's last line has no line end, and the new last line gets none.
            before[-1] += carriage_return
            added[-1] = without_line_end(added[-1])
        return "\n".join(before + added + after)
    line_end = carriage_return + "\n"
    new = f"{START}\n{HEADING}\n\n" + "\n\n".join(embeds) + f"\n{END}\n"
    new = (in_a_box(new) if form == "folded" else new).replace("\n", line_end)
    for index, line in enumerate(page.lines):
        if line.lower().startswith("## things to do"):
            start = sum(len(earlier) + 1 for earlier in page.lines[:index])
            return text[:start] + new + line_end + text[start:]
    return text.rstrip() + line_end + line_end + new


def counts(root: Path, curriculum_folder: str, class_folders: list, graded: list):
    specific, _overall = build_site._collect_expectations(
        root / curriculum_folder, printer=lambda *_: None)
    return build_site._coverage_counts(
        root, [root / curriculum_folder], specific, class_folders, graded, True)


class TheContractsPagesTests(unittest.TestCase):
    def covered(self, body: str, folder: str, published: str = "true") -> tuple:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for code in ("A1.1", "A1.2", "B1.1"):
                write(root / "Curriculum" / f"{code}.md", f"The words of {code}.\n")
            write(root / "All Classes" / "Unit 1, Day 1.md", "Today: [[Lesson]]\n")
            write(root / folder / "Lesson.md", f"---\npublish: {published}\n---\nWords.\n\n{body}")
            covered_by, assessed_by = counts(root, "Curriculum", ["All Classes"], ["Tasks"])
        covered = [code for code in sorted(covered_by) if covered_by[code]]
        assessed = [code for code in sorted(assessed_by) if assessed_by[code]]
        return covered, assessed

    def test_both_forms_count_the_same_expectations(self):
        for case in forms()["mapCases"]:
            for form in ("listedInFull", "foldedIntoABox"):
                with self.subTest(case=case["name"], form=form):
                    self.assertEqual(self.covered(case[form], "Lessons"), (case["counted"], []))

    def test_both_forms_are_assessed_in_a_folder_that_counts_for_marks(self):
        for case in forms()["mapCases"]:
            for form in ("listedInFull", "foldedIntoABox"):
                with self.subTest(case=case["name"], form=form):
                    self.assertEqual(self.covered(case[form], "Tasks"),
                                     (case["counted"], case["counted"]))

    def test_neither_form_counts_on_a_hidden_page(self):
        for form in ("listedInFull", "foldedIntoABox"):
            self.assertEqual(self.covered(forms()[form], "Lessons", published="false"), ([], []))

    def test_the_two_texts_are_the_ruled_ones(self):
        self.assertEqual(folded(f"{START}\n{forms()['listedInFull']}{END}\n"),
                         f"{START}\n{forms()['foldedIntoABox']}{END}\n")
        self.assertTrue(forms()["foldedIntoABox"].startswith(BOX + "\n>\n> ![["))


class InstallingACourseTests(unittest.TestCase):
    def test_the_installer_leaves_what_the_contract_says(self):
        for case in forms()["installCases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(setup_course.strip_curriculum_blocks(case["text"], keep_content=True),
                                 case["withCurriculum"])
                self.assertEqual(setup_course.strip_curriculum_blocks(case["text"], keep_content=False),
                                 case["withoutCurriculum"])

    def test_every_shipped_page_installs_without_its_box_as_it_does_without_its_section(self):
        # Without the curriculum pages the two forms leave the very same page:
        # no half of a box, no "> " line.
        boxes = 0
        for page in sorted((REPO / "support").rglob("*.md")):
            text = page.read_text(encoding="utf-8")
            if START not in text:
                continue
            boxed = folded(text)
            boxes += boxed.count(BOX)
            self.assertEqual(setup_course.strip_curriculum_blocks(boxed, keep_content=False),
                             setup_course.strip_curriculum_blocks(text, keep_content=False), page)
            self.assertEqual(setup_course.strip_curriculum_blocks(boxed, keep_content=True),
                             folded_after_install(text), page)
        self.assertGreater(boxes, 2000)

    def test_a_templates_expectation_is_still_renamed_inside_the_box(self):
        # MTH1W's own codes start at B1.1, so the skeleton's A1.1 is renamed.
        payload = REPO / "support" / "example_content" / "MTH1W"
        skeleton = setup_course.find_skeleton_dir("MTH1W")
        renames = setup_course.expectation_renames_for_skeleton(
            skeleton, setup_course.load_example_content_manifest(skeleton),
            payload, setup_course.load_example_content_manifest(payload))
        self.assertEqual(renames.get("A1.1"), "B1.1")
        templates = 0
        for template in sorted(skeleton.rglob("_DUPLICATE ME.md")):
            boxed = folded(template.read_text(encoding="utf-8"))
            if BOX not in boxed:
                continue
            templates += 1
            renamed = setup_course.retargeted_expectation_references(boxed, renames)
            self.assertIn("\n> ![[B1.1]]\n", renamed, template)
            self.assertNotIn("![[A1.1]]", renamed, template)
        self.assertGreater(templates, 0)


def folded_after_install(text: str) -> str:
    """The page folded, then its marker lines taken off, with nothing else changed."""
    return "\n".join(line for line in folded(text).split("\n") if line.strip() not in (START, END))


class WholeExampleCoursesTests(unittest.TestCase):
    """A real course's map, before and after every connection is put in a box."""

    # An Ontario course, British Columbia's codes, and codes that start at B1.1.
    COURSES = ["ICS4U", "MCMPR11", "MTH1W"]

    def measured(self, payload: Path, manifest: dict, change) -> dict:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for part in ("shared", "per_section"):
                for page in sorted((payload / part).rglob("*.md")):
                    text = change(page.read_text(encoding="utf-8"))
                    write(root / page.relative_to(payload / part),
                          setup_course.strip_curriculum_blocks(text, keep_content=True))
            classes = ["All Classes"]
            covered_by, assessed_by = counts(root, manifest["curriculum_folder"], classes, ["Tasks"])
            return {
                "taught": sorted(build_site._pages_the_course_teaches(root, classes) or []),
                "covered": {code: sorted(pages) for code, pages in covered_by.items()},
                "assessed": {code: sorted(pages) for code, pages in assessed_by.items()},
            }

    def test_the_map_is_the_same_for_a_whole_course(self):
        for code in self.COURSES:
            with self.subTest(course=code):
                payload = REPO / "support" / "example_content" / code
                manifest = setup_course.load_example_content_manifest(payload)
                in_full = self.measured(payload, manifest, lambda text: text)
                in_boxes = self.measured(payload, manifest, folded)
                self.assertGreater(sum(len(pages) for pages in in_full["covered"].values()), 20)
                self.assertGreater(sum(len(pages) for pages in in_full["assessed"].values()), 0)
                self.assertEqual(json.dumps(in_boxes, indent=1), json.dumps(in_full, indent=1))


class TheCourseSettingsRewriteTests(unittest.TestCase):
    """`rewrite`: a teacher's own page, folded and listed in full again."""

    def test_folding_gives_the_box_and_listing_in_full_the_same_bytes_again(self):
        for case in forms()["rewrite"]["cases"]:
            with self.subTest(case=case["name"]):
                boxed = in_a_box(case["listed"])
                self.assertEqual(boxed.encode("utf-8"), case["folded"].encode("utf-8"))
                self.assertEqual(in_full(case["folded"]).encode("utf-8"), case["listed"].encode("utf-8"))
                self.assertEqual(in_a_box(boxed), boxed)
                self.assertEqual(in_full(case["listed"]), case["listed"])

    def test_every_one_way_case(self):
        for case in forms()["rewrite"]["oneWayCases"]:
            with self.subTest(case=case["name"]):
                turn = REWRITES[case["chosen"]]
                self.assertEqual(turn(case["text"]), case["after"])
                self.assertEqual(turn(case["after"]), case["after"])

    def test_the_map_counts_the_same_before_and_after(self):
        covered = TheContractsPagesTests().covered
        for case in forms()["rewrite"]["cases"]:
            with self.subTest(case=case["name"]):
                for folder in ("Lessons", "Tasks"):
                    self.assertEqual(covered(case["folded"], folder), covered(case["listed"], folder))

    def test_it_writes_the_ruled_texts(self):
        self.assertEqual(in_a_box(forms()["listedInFull"]), forms()["foldedIntoABox"])
        for case in forms()["mapCases"]:
            if "```" in case["listedInFull"]:
                continue
            with self.subTest(case=case["name"]):
                self.assertEqual(in_a_box(case["listedInFull"]), case["foldedIntoABox"])
                self.assertEqual(in_full(case["foldedIntoABox"]), case["listedInFull"])

    def test_a_marked_connection_is_folded_as_setup_folds_it(self):
        # Setup leaves off the space that says an empty line was put in.
        compared = 0
        for case in forms()["turnCases"]:
            if "```" in case["text"] or END not in case["text"]:
                continue
            compared += 1
            with self.subTest(case=case["name"]):
                self.assertEqual([line.rstrip() for line in in_a_box(case["text"]).split("\n")],
                                 setup_course.fold_curriculum_connections(case["text"]).split("\n"))
        self.assertGreater(compared, 3)

    def test_every_shipped_page_comes_back_byte_for_byte(self):
        connections = 0
        for page in sorted((REPO / "support").rglob("*.md")):
            marked = page.read_bytes().decode("utf-8")
            if HEADING not in marked:
                continue
            for text in (marked, setup_course.strip_curriculum_blocks(marked, keep_content=True)):
                boxed = in_a_box(text)
                connections += boxed.count(BOX)
                self.assertEqual(in_full(boxed), text, page)
        self.assertGreater(connections, 5000)


class ChangingAWholeCourseTests(unittest.TestCase):
    """`courseChange`: every page of the course is in the chosen form, or none has changed."""

    def test_every_course_case(self):
        change = forms()["courseChange"]
        for case in change["cases"]:
            with self.subTest(case=case["name"]):
                written = {}
                for path, text in case["pages"].items():
                    if path in case.get("notUTF8", []):
                        with self.assertRaises(UnicodeDecodeError):
                            text.encode("latin-1").decode("utf-8")
                        continue
                    after = REWRITES[case["chosen"]](text)
                    if after != text and not is_class_page(path, case["classFolders"]):
                        written[path] = after
                stopped = case.get("stoppedBy")
                if stopped is not None:
                    self.assertIn(stopped["path"], written, "the page in the way must be one to rewrite")
                    written = {}
                self.assertEqual(written, case["written"])
                before = case["setting"] or forms()["setting"]["absentMeans"]
                self.assertNotEqual(before, case["chosen"])
                self.assertEqual(case["settingAfter"], case["setting"] if stopped else case["chosen"])
                self.assertEqual(case["buttonAfter"], before if stopped else case["chosen"])

    def test_the_message_is_put_together_from_the_built_words(self):
        saves = contracts.section("shared-rules", "undo", "savesOfSeveralPages")
        assist = contracts.section("assist-wording", "wording")
        message = forms()["courseChange"]["message"]
        for case in message["cases"]:
            with self.subTest(case=case["name"]):
                under = [saves["wording"]["nothingChanged"]]
                because = case["because"]
                if because == "diskIsFull":
                    under.append(saves["aFullDisk"]["sentences"][case["platform"]])
                elif because in ("locked", "readOnly"):
                    key = contracts.section("shared-rules", "subjectMenus", "rollOverSheet",
                                            "whenItCannotFinish", "aPageLockedOrReadOnly",
                                            "sentences")[because][case["platform"]]
                    under.append(assist[key].replace("{page}", case["page"]))
                elif because == "inUse":
                    by = saves["wording"]["inUseBy"]
                    under.append([saves["wording"]["inUse"],
                                  by.replace("{page}", case["page"]).replace("{program}", case["program"])])
                else:
                    self.assertEqual(because, "notTold")
                    under.append([saves["wording"]["couldNotBeSaved"], case["page"]])
                self.assertEqual(case["title"], message["titles"][case["chosen"]])
                self.assertEqual(case["under"], under)
        self.assertEqual(message["buttons"], [saves["wording"]["cancelButton"], saves["wording"]["tryAgainButton"]])

    def test_the_undo_rows_it_rests_on_are_there(self):
        undo = contracts.section("shared-rules", "undo")
        cited = forms()["courseChange"]["undo"]["menuAnswerCases"]
        self.assertTrue(cited)
        names = [case["name"] for case in undo["menuAnswerCases"]]
        for name in cited:
            self.assertIn(name, names)


class TheAssistantTests(unittest.TestCase):
    def test_every_page_it_adds_to(self):
        for case in forms()["assistant"]["cases"]:
            with self.subTest(case=case["name"]):
                self.assertEqual(with_expectations(case["text"], case["codes"], case["setting"]), case["after"])

    def test_the_listed_text_is_the_one_undo_takes_back(self):
        steps = contracts.load("undo-action-steps")["steps"]
        step = next(step for step in steps if step["action"] == "addCurriculumMentions")
        self.assertEqual(with_expectations(step["files"][0]["before"], ["A1.1"], "listed"),
                         step["files"][0]["after"])

    def test_nothing_is_added_to_a_class_page(self):
        pages = forms()["assistant"]["classPageCases"]
        for case in pages:
            with self.subTest(path=case["path"]):
                self.assertEqual(is_class_page(case["path"], case["classFolders"]), case["refused"])
        self.assertEqual({case["refused"] for case in pages}, {True, False})


class TheRuledWordsTests(unittest.TestCase):
    """What the teacher approved, typed here a second time, so that a sentence
    cannot be changed in the contract by accident. Only a new ruling changes one."""

    def test_each_is_as_it_was_ruled(self):
        settings = forms()["courseSettings"]
        self.assertEqual(settings["label"], "Curriculum connections")  # 92
        self.assertEqual(settings["buttons"],  # 92, 93
                         {"listed": "Listed in full", "folded": "Folded into a box"})
        self.assertEqual(settings["information"],  # 94
                         "Each page's curriculum connection lists the expectations it addresses. Plantoir builds "
                         "the course's curriculum map from these, so the section stays on every page. This setting "
                         "changes only how it looks.")
        self.assertEqual(forms()["courseChange"]["message"]["titles"],  # 231.1
                         {"folded": "The curriculum connections were not folded into a box.",
                          "listed": "The curriculum connections were not listed in full."})
        self.assertEqual(forms()["assistant"]["onAClassPage"],  # 145
                         "Curriculum connections go on the activities a class page links to, not on the class page "
                         "itself, so nothing was added.")
        self.assertEqual(contracts.section("shared-rules", "curriculumRules", "coverageMapNotes")["whatCounts"],  # 233.7
                         "A page addresses an expectation when it **transcludes** it — when the expectation's own "
                         "wording appears in the page's *Curriculum connection*. That is the deliberate form.")


class WhatIsOwedTests(unittest.TestCase):
    def test_everything_owed_has_one_line_for_the_owner(self):
        owed = forms()["owed"]
        self.assertTrue(owed)
        for row in owed:
            with self.subTest(owed=row["id"]):
                self.assertEqual(set(row), {"id", "status", "forTheOwner"})
                self.assertEqual(row["status"], "owed")
                self.assertNotIn("\n", row["forTheOwner"])


if __name__ == "__main__":
    unittest.main()
