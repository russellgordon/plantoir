#!/usr/bin/env python3
"""
Every statistical plot Plantoir shows somebody how to write (#1093, piece F) is
one the builder draws: in the assistants' skills, in Help, and on the pages of
the ready-made courses. A block taught wrong would be copied, and then not
drawn.

Reading each block and working it out needs Python alone. Drawing each one
needs the plot engine and Node 22 or later, as test_plot_drawing.py says; with
PLANTOIR_VENDOR_DIR pointing at the engine it runs on a Mac too.

    python3 -B scripts/test_plots_are_taught.py
"""
import os
import re
import shutil
import tempfile
import unittest
from pathlib import Path

import figures
import plot_drawing
import plot_pages
import plot_words
import plots
import test_plot_drawing
import toolchain_paths

REPOSITORY = Path(__file__).resolve().parent.parent
SKILLS = REPOSITORY / "support" / "agent_guidance" / "skills"
SKILL = SKILLS / "plantoir-math-graphs" / "SKILL.md"
HELP_PAGES = REPOSITORY / "help" / "pages"
HELP_PAGE = HELP_PAGES / "statistical-plots.md"
COURSES = REPOSITORY / "support" / "example_content"
MDM4U_PAGE = COURSES / "MDM4U" / "shared" / "Concepts" / "Two-Variable Statistics.md"

# A block as it is written, also inside the longer fence that shows it to a
# reader. Help's examples stop before the block's own last line, so there the
# line that ends the block is Help's.
A_BLOCK = re.compile(r"^```plot\n(.*?)^```$", re.MULTILINE | re.DOTALL)

# The file the examples name, with the columns they name.
SURVEY = "Student,Minutes,How\n1,12,Bus\n2,15,Walk\n3,15,Bus\n4,22,Car\n5,31,Bus\n"


def blocks_in(path: Path) -> list:
    found = []
    for match in A_BLOCK.finditer(path.read_text(encoding="utf-8")):
        found.append(match.group(1).rstrip("\n"))
    return found


def taught() -> list:
    """[(where, block)] for every plot in the skills, Help and the courses."""
    found = []
    for folder in (SKILLS, HELP_PAGES, COURSES):
        for path in sorted(folder.rglob("*.md")):
            for number, body in enumerate(blocks_in(path), start=1):
                found.append((f"{path.relative_to(REPOSITORY).as_posix()}, plot {number}", body))
    return found


def kinds_in(path: Path) -> set:
    """The plots of plotFences.tenPlots that `path` has an example of."""
    found = set()
    for body in blocks_in(path):
        settings = plots.read_block(body)["settings"]
        polygon = settings.get("polygon") == "yes"
        for plot in plots.rules("tenPlots"):
            if plot["type"] == settings["type"] and (plot["name"] == "Frequency polygon") == polygon:
                found.add(plot["name"])
    return found


class PlotsAreTaughtTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        test_plot_drawing.use_the_repository()
        cls.taught = taught()

    def setUp(self):
        self.course = Path(tempfile.mkdtemp(prefix="plantoir-plots-taught-"))
        self.addCleanup(shutil.rmtree, self.course, ignore_errors=True)
        (self.course / "Commute Survey.csv").write_text(SURVEY, encoding="utf-8")

    def worked_out(self, where: str, body: str) -> dict:
        worked = plots.work_out(body, "Lesson.md", self.course)
        why = plot_words.sentence(worked, body) if worked["state"] == "mistake" else worked["state"]
        self.assertEqual(worked["state"], "plot", f"{where}: {why}")
        return worked

    def test_every_block_taught_is_one_plantoir_can_draw(self):
        for where, body in self.taught:
            with self.subTest(where):
                self.worked_out(where, body)

    def test_the_skill_has_all_ten_kinds_and_help_has_each_way_of_typing_data(self):
        all_ten = set()
        for plot in plots.rules("tenPlots"):
            all_ten.add(plot["name"])
        self.assertEqual(kinds_in(SKILL), all_ten)
        self.assertLessEqual({"Histogram", "Box plots", "Scatter plot", "Bar chart", "Probability histogram",
                              "Normal curve"}, kinds_in(HELP_PAGE))

    def test_a_ready_made_data_management_page_has_plots(self):
        self.assertEqual(kinds_in(MDM4U_PAGE), {"Scatter plot", "Residual plot"})

    def test_every_kind_and_every_setting_is_named_in_the_skill_and_in_help(self):
        for path in (SKILL, HELP_PAGE):
            text = path.read_text(encoding="utf-8")
            not_named = []
            for kind in plots.rules("kinds"):
                if f"`{kind['type']}`" not in text:
                    not_named.append(kind["type"])
            for setting in plots.rules("settings"):
                if f"`{setting['name']}`" not in text and f"`{setting['name']}:" not in text:
                    not_named.append(setting["name"])
            self.assertEqual(not_named, [], path.name)

    def test_every_block_taught_is_drawn(self):
        carried = toolchain_paths.VENDOR_DIR / figures.PLOT_ENGINE / "vega.min.js"
        if not carried.is_file():
            self.skipTest(f"no Vega at {carried}; PLANTOIR_VENDOR_DIR names the folder that holds it")
        if not test_plot_drawing.node_of_22_or_later():
            self.skipTest("no node 22 or later on PATH")
        section = self.course / "section"
        rules_js = section.joinpath(*test_plot_drawing.RULES_JS)
        rules_js.parent.mkdir(parents=True)
        shutil.copyfile(toolchain_paths.SUPPORT_DIR.joinpath(*test_plot_drawing.RULES_JS), rules_js)
        (section / "package.json").write_text('{"type": "module"}\n', encoding="utf-8")
        jobs = []
        for number, (where, body) in enumerate(self.taught, start=1):
            jobs.append(plot_drawing.job(self.worked_out(where, body), number))
        said = []
        results = figures.run_jobs(jobs, figures.helper_command(section), printer=said.append)
        self.assertEqual(said, [])
        for job, (where, _) in zip(jobs, self.taught):
            with self.subTest(where):
                answer = results[job["id"]]
                self.assertTrue(plot_pages.is_a_drawing(answer), answer)
                keep = os.environ.get("PLANTOIR_KEEP_THE_PLOTS")
                if keep:
                    (Path(keep) / f"{job['id']}.svg").write_text(answer["svg"], encoding="utf-8")


if __name__ == "__main__":
    unittest.main()
