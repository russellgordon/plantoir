#!/usr/bin/env python3
"""
A page's Curriculum connection FOLDED INTO A BOX gives the same course as the
same page with it LISTED IN FULL (#1070): the same coverage map, the same
pages taught, the same install with and without the curriculum pages.

The cases are `contracts/shared-rules.json` -> `curriculumRules.connectionForms`.
Beyond them, whole example courses are rewritten into boxes here and the maps
compared. That the printed page leaves the box off is the site's own code:
scripts/check_print_rules_against_the_site.py and browser-checks/print_handout.mjs.

Pure Python, temporary folders, no Docker.
"""
import json
import sys
import tempfile
import unittest
from pathlib import Path

scripts_dir = Path(__file__).resolve().parent
if str(scripts_dir) not in sys.path:
    sys.path.insert(0, str(scripts_dir))

import build_site  # noqa: E402
import contracts  # noqa: E402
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


if __name__ == "__main__":
    unittest.main()
