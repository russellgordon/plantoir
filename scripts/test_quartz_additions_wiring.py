#!/usr/bin/env python3
"""
The edits that connect support/quartz to a section's Quartz copy
(build_site.wire_quartz_additions): the Print button's (#454), the figures
transformer's (#485 E1), since #455 the runnable code's - its transformer
straight before SyntaxHighlighting and its component at the head of the
shared afterBody list - since #563 the self-check quizzes' transformer,
straight after the figures transformer, and since #519 the task boxes'
transformer, straight after the quizzes' (its script and styles ride the
Print button's component, PlantoirMetaLine.tsx), and since #545 My
Progress's emitter, straight before Assets (its script and styles ride the
same component). Since #609 the rule that lays every picture out before it
scrolls into view rides that component too, and since #612 the picture
sizes' transformer goes straight after the task boxes', with its one rule
(`height: auto` for the pictures it sized) beside #609's.

Run against embedded copies of Quartz v4.5.0's own files (measured in
quartz-teacher:dev-test, 2026-10-17): wired once, a second build changes
nothing, a section wired before #455 gets the new edits, and a file whose
anchor moved is said and left alone. Stdlib only; Windows' PythonToolchainTests
discovers it.

Run with:

    python3 scripts/test_quartz_additions_wiring.py
"""
import os
import shutil
import tempfile
import unittest
from pathlib import Path

import build_site

COMPONENTS_INDEX = '''import Content from "./pages/Content"
import Flex from "./Flex"

export {
  ArticleTitle,
  Content,
  Flex,
}
'''

TRANSFORMERS_INDEX = '''export { FrontMatter } from "./frontmatter"
export { SyntaxHighlighting } from "./syntax"
export { Description } from "./description"
'''

CONFIG = '''  plugins: {
    transformers: [
      Plugin.FrontMatter(),
      Plugin.CreatedModifiedDate({
        priority: ["git", "frontmatter", "filesystem"],
      }),
      Plugin.SyntaxHighlighting({
        theme: {
          light: "github-light",
          dark: "github-dark",
        },
        keepBackground: false,
      }),
      Plugin.ObsidianFlavoredMarkdown({ enableInHtmlEmbed: false }),
      Plugin.Description(),
      Plugin.Latex({ renderEngine: "katex" }),
    ],
    filters: [Plugin.RemoveDrafts()],
    emitters: [
      Plugin.AliasRedirects(),
      Plugin.ContentPage(),
      Plugin.Assets(),
      Plugin.Static(),
    ],
'''

EMITTERS_INDEX = '''export { ContentPage } from "./contentPage"
export { Assets } from "./assets"
'''

LAYOUT = '''import { PageLayout, SharedLayout } from "./quartz/cfg"
import * as Component from "./quartz/components"

// components shared across all pages
export const sharedPageComponents: SharedLayout = {
  head: Component.Head(),
  header: [],
  afterBody: [],
  footer: Component.Footer({}),
}

// components for pages that display a single page (e.g. a single note)
export const defaultContentPageLayout: PageLayout = {
  beforeBody: [
    Component.ArticleTitle(),
    Component.ContentMeta(),
  ],
}
'''


class WiringTests(unittest.TestCase):
    def setUp(self):
        self.output = Path(tempfile.mkdtemp(prefix="plantoir-wiring-"))
        (self.output / "quartz" / "components").mkdir(parents=True)
        (self.output / "quartz" / "plugins" / "transformers").mkdir(parents=True)
        (self.output / "quartz" / "plugins" / "emitters").mkdir(parents=True)
        self.files = {
            "components": self.output / "quartz" / "components" / "index.ts",
            "transformers": self.output / "quartz" / "plugins" / "transformers" / "index.ts",
            "emitters": self.output / "quartz" / "plugins" / "emitters" / "index.ts",
            "config": self.output / "quartz.config.ts",
            "layout": self.output / "quartz.layout.ts",
        }
        self.files["components"].write_text(COMPONENTS_INDEX, encoding="utf-8")
        self.files["transformers"].write_text(TRANSFORMERS_INDEX, encoding="utf-8")
        self.files["emitters"].write_text(EMITTERS_INDEX, encoding="utf-8")
        self.files["config"].write_text(CONFIG, encoding="utf-8")
        self.files["layout"].write_text(LAYOUT, encoding="utf-8")

    def tearDown(self):
        shutil.rmtree(self.output, ignore_errors=True)

    def text(self, name):
        return self.files[name].read_text(encoding="utf-8")

    def test_every_edit_is_made_once(self):
        build_site.wire_quartz_additions(self.output)
        components = self.text("components")
        self.assertEqual(components.count('import CodeRunner from "./CodeRunner"'), 1)
        self.assertEqual(components.count("  CodeRunner,\n"), 1)
        self.assertEqual(components.count('import PlantoirMetaLine from "./PlantoirMetaLine"'), 1)
        self.assertEqual(self.text("transformers").count('export { CodeRunnerFences } from "./codeRunner"'), 1)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.CodeRunnerFences(),"), 1)
        self.assertIn("      Plugin.CodeRunnerFences(),\n      Plugin.SyntaxHighlighting({", config,
                      "the runner's transformer goes straight before SyntaxHighlighting, at its indent")
        self.assertEqual(self.text("transformers").count('export { PlantoirQuizzes } from "./plantoirQuizzes"'), 1)
        self.assertEqual(config.count("Plugin.PlantoirQuizzes(),"), 1)
        # #578: the GeoGebra sketches' transformer stands between the two.
        self.assertEqual(config.count("Plugin.PlantoirGeoGebra(),"), 1)
        self.assertEqual(self.text("transformers").count('export { PlantoirGeoGebra } from "./plantoirGeoGebra"'), 1)
        # #674: the PhET simulations' transformer straight after GeoGebra's.
        self.assertEqual(config.count("Plugin.PlantoirPhet(),"), 1)
        self.assertEqual(self.text("transformers").count('export { PlantoirPhet } from "./plantoirPhet"'), 1)
        # #679: the tunes' transformer straight after PhET's.
        self.assertEqual(config.count("Plugin.PlantoirMusic(),"), 1)
        self.assertEqual(self.text("transformers").count('export { PlantoirMusic } from "./plantoirMusic"'), 1)
        # #487: the circuits' transformer straight after the tunes'.
        self.assertEqual(config.count("Plugin.PlantoirCircuits(),"), 1)
        self.assertEqual(self.text("transformers").count('export { PlantoirCircuits } from "./plantoirCircuits"'), 1)
        self.assertIn("      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirGeoGebra(),\n"
                      "      Plugin.PlantoirPhet(),\n      Plugin.PlantoirMusic(),\n      Plugin.PlantoirCircuits(),\n"
                      "      Plugin.PlantoirModels(),\n      Plugin.PlantoirQuizzes(),\n", config,
                      "the quizzes' transformer goes straight after the figures', so after Description, at its indent")
        self.assertEqual(self.text("transformers").count('export { PlantoirTasks } from "./plantoirTasks"'), 1)
        self.assertEqual(config.count("Plugin.PlantoirTasks(),"), 1)
        self.assertIn("      Plugin.PlantoirQuizzes(),\n      Plugin.PlantoirTasks(),\n", config,
                      "the task boxes' transformer goes straight after the quizzes', at its indent")
        self.assertEqual(self.text("transformers").count(
            'export { PlantoirPictureSizes } from "./plantoirPictureSizes"'), 1)
        self.assertEqual(config.count("Plugin.PlantoirPictureSizes(),"), 1)
        self.assertIn("      Plugin.PlantoirTasks(),\n      Plugin.PlantoirPictureSizes(),\n      Plugin.Latex(", config,
                      "the picture sizes' transformer (#612) goes straight after the task boxes', at its indent")
        self.assertEqual(self.text("emitters").count('export { PlantoirProgress } from "./plantoirProgress"'), 1)
        self.assertEqual(config.count("Plugin.PlantoirProgress(),"), 1)
        self.assertEqual(self.text("emitters").count('export { PlantoirSiteSaid } from "./plantoirSiteSaid"'), 1)
        self.assertEqual(config.count("Plugin.PlantoirSiteSaid(),"), 1)
        self.assertIn("      Plugin.ContentPage(),\n      Plugin.PlantoirProgress(),\n      Plugin.PlantoirSiteSaid(),\n"
                      "      Plugin.PlantoirAssets(), // PLANTOIR-SITE-FILES\n", config,
                      "My Progress's emitter (#545), then the one that says what the site found (#567), "
                      "straight before the assets line, at their indent; and Quartz's Assets swapped for "
                      "Plantoir's in its place (#901)")
        self.assertNotIn("Plugin.Assets()", config)
        self.assertEqual(self.text("emitters").count('export { PlantoirAssets } from "./plantoirAssets"'), 1)
        layout = self.text("layout")
        self.assertIn("afterBody: [Component.CodeRunner()],", layout)
        self.assertIn("Component.PlantoirMetaLine(Component.ContentMeta())", layout)

    def test_a_second_build_changes_nothing(self):
        build_site.wire_quartz_additions(self.output)
        first = {name: self.text(name) for name in self.files}
        build_site.wire_quartz_additions(self.output)
        for name in self.files:
            self.assertEqual(self.text(name), first[name], name)

    def test_a_section_wired_before_455_gets_the_runners_edits(self):
        self.files["components"].write_text(COMPONENTS_INDEX.replace(
            "\nexport {\n",
            '\nimport PlantoirMetaLine from "./PlantoirMetaLine" // PLANTOIR-ADDITIONS\n\nexport {\n  PlantoirMetaLine,\n', 1),
            encoding="utf-8")
        self.files["transformers"].write_text(
            TRANSFORMERS_INDEX + 'export { PlantoirFigures } from "./plantoirFigures" // PLANTOIR-ADDITIONS\n',
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        self.assertEqual(self.text("components").count("import PlantoirMetaLine from"), 1)
        self.assertEqual(self.text("components").count('import CodeRunner from "./CodeRunner"'), 1)
        self.assertEqual(self.text("transformers").count("PlantoirFigures"), 1)
        self.assertEqual(self.text("transformers").count("CodeRunnerFences"), 1)

    def test_a_section_wired_before_567_gets_the_site_said_emitter(self):
        """Plan review amendment 7: the emitters index already exports My
        Progress's emitter there, and that must not stop the second export."""
        self.files["emitters"].write_text(
            EMITTERS_INDEX + 'export { PlantoirProgress } from "./plantoirProgress" // PLANTOIR-ADDITIONS\n',
            encoding="utf-8")
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Assets(),\n", "      Plugin.PlantoirProgress(),\n      Plugin.Assets(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        emitters = self.text("emitters")
        self.assertEqual(emitters.count("export { PlantoirProgress }"), 1)
        self.assertEqual(emitters.count('export { PlantoirSiteSaid } from "./plantoirSiteSaid"'), 1)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirProgress("), 1)
        self.assertIn("      Plugin.PlantoirProgress(),\n      Plugin.PlantoirSiteSaid(),\n"
                      "      Plugin.PlantoirAssets(), // PLANTOIR-SITE-FILES\n", config)

    # ---- #901: Plantoir's emitter for the course's files ----------------------

    def test_a_config_already_swapped_still_takes_an_emitter_added_later(self):
        """The two emitters put before the assets line accept either line, or a
        section swapped before they existed would never get them (#901)."""
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Assets(),\n", "      Plugin.PlantoirAssets(), // PLANTOIR-SITE-FILES\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertIn("      Plugin.PlantoirProgress(),\n      Plugin.PlantoirSiteSaid(),\n"
                      "      Plugin.PlantoirAssets(), // PLANTOIR-SITE-FILES\n", config)
        self.assertEqual(config.count("Plugin.PlantoirAssets("), 1)
        self.assertEqual(build_site.assets_emitter_in(self.files["config"]), "plantoir")

    def test_a_config_of_the_wrong_shape_keeps_quartzs_emitter_and_says_which_ran(self):
        """Two assets lines: nothing is swapped, and the build is told it is
        Quartz's own emitter that runs, which the check after the build and
        every gate act on (siteFiles.check.gates)."""
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Assets(),\n", "      Plugin.Assets(),\n      Plugin.Assets(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.Assets(),"), 2)
        self.assertNotIn("Plugin.PlantoirAssets(", config)
        self.assertEqual(build_site.assets_emitter_in(self.files["config"]), "quartz")

    def test_the_emitter_is_quartzs_until_the_swap_is_exported(self):
        self.assertEqual(build_site.assets_emitter_in(self.files["config"]), "quartz")
        build_site.wire_quartz_additions(self.output)
        self.assertEqual(build_site.assets_emitter_in(self.files["config"]), "plantoir")
        self.files["emitters"].write_text(EMITTERS_INDEX, encoding="utf-8")
        self.assertEqual(build_site.assets_emitter_in(self.files["config"]), "quartz")

    def test_an_afterbody_that_already_holds_something_keeps_it(self):
        self.files["layout"].write_text(LAYOUT.replace("afterBody: [],", "afterBody: [Component.Comments()],"),
                                        encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        self.assertIn("afterBody: [Component.CodeRunner(), Component.Comments()],", self.text("layout"))

    def test_a_section_wired_before_563_gets_the_quizzes_after_its_figures(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n", "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirFigures("), 1)
        self.assertIn("Plugin.PlantoirFigures(),\n      Plugin.PlantoirGeoGebra(),\n      Plugin.PlantoirPhet(),\n"
                      "      Plugin.PlantoirMusic(),\n      Plugin.PlantoirCircuits(),\n"
                      "      Plugin.PlantoirModels(),\n      Plugin.PlantoirQuizzes(),\n", config)

    def test_a_section_wired_before_674_gets_the_simulations_after_its_sketches(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n",
            "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirGeoGebra(),\n"
            "      Plugin.PlantoirQuizzes(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirPhet("), 1)
        self.assertIn("Plugin.PlantoirGeoGebra(),\n      Plugin.PlantoirPhet(),\n      Plugin.PlantoirMusic(),\n"
                      "      Plugin.PlantoirCircuits(),\n      Plugin.PlantoirModels(),\n"
                      "      Plugin.PlantoirQuizzes(),\n", config)

    def test_a_section_wired_before_679_gets_the_tunes_after_its_simulations(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n",
            "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirGeoGebra(),\n"
            "      Plugin.PlantoirPhet(),\n      Plugin.PlantoirQuizzes(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirMusic("), 1)
        self.assertIn("Plugin.PlantoirPhet(),\n      Plugin.PlantoirMusic(),\n      Plugin.PlantoirCircuits(),\n"
                      "      Plugin.PlantoirModels(),\n      Plugin.PlantoirQuizzes(),\n", config)

    def test_a_section_wired_before_691_gets_the_models_after_its_tunes(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n",
            "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirGeoGebra(),\n"
            "      Plugin.PlantoirPhet(),\n      Plugin.PlantoirMusic(),\n      Plugin.PlantoirQuizzes(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirModels("), 1)
        self.assertEqual(self.text("transformers").count('export { PlantoirModels } from "./plantoirModels"'), 1)
        self.assertIn("Plugin.PlantoirMusic(),\n      Plugin.PlantoirCircuits(),\n"
                      "      Plugin.PlantoirModels(),\n      Plugin.PlantoirQuizzes(),\n", config)

    def test_a_section_wired_before_487_gets_the_circuits_after_its_tunes(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n",
            "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirGeoGebra(),\n"
            "      Plugin.PlantoirPhet(),\n      Plugin.PlantoirMusic(),\n      Plugin.PlantoirQuizzes(),\n", 1),
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirCircuits("), 1)
        self.assertIn("Plugin.PlantoirMusic(),\n      Plugin.PlantoirCircuits(),\n"
                      "      Plugin.PlantoirModels(),\n      Plugin.PlantoirQuizzes(),\n", config)

    def test_a_section_wired_before_519_gets_the_task_boxes_after_its_quizzes(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n",
            "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirQuizzes(),\n", 1),
            encoding="utf-8")
        self.files["transformers"].write_text(
            TRANSFORMERS_INDEX + 'export { PlantoirQuizzes } from "./plantoirQuizzes" // PLANTOIR-ADDITIONS\n',
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirQuizzes("), 1)
        self.assertIn("Plugin.PlantoirQuizzes(),\n      Plugin.PlantoirTasks(),\n", config)
        self.assertEqual(self.text("transformers").count("PlantoirTasks"), 1)

    def test_a_section_wired_before_612_gets_the_picture_sizes_after_its_task_boxes(self):
        self.files["config"].write_text(CONFIG.replace(
            "      Plugin.Description(),\n",
            "      Plugin.Description(),\n      Plugin.PlantoirFigures(),\n      Plugin.PlantoirQuizzes(),\n"
            "      Plugin.PlantoirTasks(),\n", 1),
            encoding="utf-8")
        self.files["transformers"].write_text(
            TRANSFORMERS_INDEX + 'export { PlantoirTasks } from "./plantoirTasks" // PLANTOIR-ADDITIONS\n',
            encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirTasks("), 1)
        self.assertIn("Plugin.PlantoirTasks(),\n      Plugin.PlantoirPictureSizes(),\n      Plugin.Latex(", config)
        self.assertEqual(self.text("transformers").count("PlantoirTasks"), 1)
        self.assertEqual(self.text("transformers").count("PlantoirPictureSizes"), 1)

    def test_picture_sizes_without_the_task_boxes_anchor_are_said_and_left_out(self):
        # Every anchor above it gone (Description is the first link), so the
        # task boxes are never wired and the picture sizes have nothing to
        # follow: said in plain words, and the settings left alone.
        import contextlib
        import io
        changed = CONFIG.replace("Plugin.Description(),", "Plugin.Summary(),")
        self.files["config"].write_text(changed, encoding="utf-8")
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            build_site.wire_quartz_additions(self.output)
        self.assertNotIn("PlantoirPictureSizes", self.text("config"))
        self.assertIn("⚠️ Could not reserve the pictures' space on the site's pages: the site's settings have changed shape.",
                      said.getvalue())

    def test_task_boxes_without_the_quizzes_anchor_are_said_and_left_out(self):
        changed = CONFIG.replace("Plugin.Description(),", "Plugin.Summary(),")
        self.files["config"].write_text(changed, encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        self.assertNotIn("PlantoirTasks", self.text("config"))

    def test_the_print_buttons_component_carries_the_task_boxes_script_and_styles(self):
        component = (Path(build_site.__file__).resolve().parent.parent / "support" / "quartz" / "components"
                     / "PlantoirMetaLine.tsx").read_text(encoding="utf-8")
        self.assertIn('import tasksStyle from "./styles/tasks.scss"', component)
        self.assertIn('import tasksScript from "./scripts/tasks.inline"', component)
        self.assertIn("quizStyle, tasksStyle, progressStyle)", component)
        self.assertIn("quizScript, tasksScript, progressScript, headingAnchorScript, pictureEnlargerScript)", component)
        self.assertIn('import headingAnchorScript from "./scripts/headingAnchor.inline"', component)

    def test_the_print_buttons_component_carries_my_progress(self):
        component = (Path(build_site.__file__).resolve().parent.parent / "support" / "quartz" / "components"
                     / "PlantoirMetaLine.tsx").read_text(encoding="utf-8")
        self.assertIn('import progressStyle from "./styles/progress.scss"', component)
        self.assertIn('import progressScript from "./scripts/progress.inline"', component)

    def test_the_print_buttons_component_carries_the_picture_rule(self):
        # #609: every picture laid out at its real height before it scrolls
        # into view, on every page (Quartz's base.scss gives an off-screen
        # img zero height). The selector must outrank Quartz's bare `img`,
        # because this stylesheet comes BEFORE base.scss in index.css.
        components = Path(build_site.__file__).resolve().parent.parent / "support" / "quartz" / "components"
        component = (components / "PlantoirMetaLine.tsx").read_text(encoding="utf-8")
        self.assertIn('import picturesStyle from "./styles/pictures.scss"', component)
        self.assertIn("sidebarPageMarkerStyle, picturesStyle, pictureEnlargerStyle, quizStyle", component)
        rules = []
        for line in (components / "styles" / "pictures.scss").read_text(encoding="utf-8").splitlines():
            if not line.strip().startswith("//") and line.strip() != "":
                rules.append(line.strip())
        self.assertEqual(rules, ["html body img {", "content-visibility: visible;", "}",
                                 "html body img[data-pl-sized] {", "height: auto;", "}"])

    def test_the_print_buttons_component_carries_the_picture_enlarger(self):
        # #1060. The behaviour itself is pressed in two browsers by
        # browser-checks/picture_enlarger.mjs; this holds what reaches a site.
        components = Path(build_site.__file__).resolve().parent.parent / "support" / "quartz" / "components"
        component = (components / "PlantoirMetaLine.tsx").read_text(encoding="utf-8")
        self.assertIn('import pictureEnlargerStyle from "./styles/pictureEnlarger.scss"', component)
        self.assertIn('import pictureEnlargerScript from "./scripts/pictureEnlarger.inline"', component)
        script = (components / "scripts" / "pictureEnlarger.inline.ts").read_text(encoding="utf-8")
        self.assertIn("view.showModal()", script)
        self.assertIn("close.textContent = words.close", script)
        self.assertIn('import read from "../../plantoir_picture_enlarger.json"', script)
        # Ruling 209.20: a typed description, or one word for the button on the
        # page and another for the open view.
        self.assertIn('picture.setAttribute("aria-label", describe(picture, words.enlarge))', script)
        self.assertIn('view.setAttribute("aria-label", describe(picture, words.noDescription))', script)
        self.assertIn("return picture.alt.trim() || whenNoneWasTyped", script)

    def test_the_videos_transformer_goes_straight_before_obsidian_flavored_markdown(self):
        # #692: OFM's own YouTube step replaces a picture's properties, so the
        # words in its brackets (the player's title) survive only if the
        # videos' transformer runs FIRST. Quartz runs html plugins in list order.
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirVideo(),"), 1)
        self.assertIn("      Plugin.PlantoirVideo(),\n      Plugin.ObsidianFlavoredMarkdown(", config,
                      "the videos' transformer goes straight before OFM, at its indent")
        self.assertEqual(self.text("transformers").count('export { PlantoirVideo } from "./plantoirVideo"'), 1)

    def test_a_section_wired_before_692_gets_the_videos_before_obsidian_flavored_markdown(self):
        build_site.wire_quartz_additions(self.output)
        wired = self.text("config").replace("      Plugin.PlantoirVideo(),\n", "", 1)
        self.files["config"].write_text(wired, encoding="utf-8")
        self.files["transformers"].write_text(self.text("transformers").replace(
            'export { PlantoirVideo } from "./plantoirVideo" // PLANTOIR-ADDITIONS\n', "", 1), encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        config = self.text("config")
        self.assertEqual(config.count("Plugin.PlantoirVideo("), 1)
        self.assertIn("      Plugin.PlantoirVideo(),\n      Plugin.ObsidianFlavoredMarkdown(", config)
        self.assertEqual(self.text("transformers").count("PlantoirVideo"), 1)

    def test_videos_without_the_obsidian_flavored_markdown_anchor_are_said_and_left_out(self):
        import contextlib
        import io
        changed = CONFIG.replace("Plugin.ObsidianFlavoredMarkdown(", "Plugin.ObsidianMarkdown(")
        self.files["config"].write_text(changed, encoding="utf-8")
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            build_site.wire_quartz_additions(self.output)
        self.assertNotIn("PlantoirVideo", self.text("config"))
        self.assertIn("⚠️ Could not add the YouTube and Vimeo players: the site's settings have changed shape.",
                      said.getvalue())

    def test_the_print_buttons_component_carries_the_video_rule(self):
        # #692: every player 600 px wide at most and 16:9. The selector must
        # outrank Quartz's `.external-embed.youtube` (width: 100%), because
        # this stylesheet comes BEFORE base.scss in index.css.
        components = Path(build_site.__file__).resolve().parent.parent / "support" / "quartz" / "components"
        component = (components / "PlantoirMetaLine.tsx").read_text(encoding="utf-8")
        self.assertIn('import videosStyle from "./styles/videos.scss"', component)
        self.assertIn("inner.css, style, videosStyle, figuresStyle", component)
        rules = []
        for line in (components / "styles" / "videos.scss").read_text(encoding="utf-8").splitlines():
            if not line.strip().startswith("//") and line.strip() != "":
                rules.append(line.strip())
        self.assertEqual(rules, ["html body iframe.external-embed.plantoir-video {", "display: block;",
                                 "width: 600px;", "max-width: 100%;", "height: auto;", "aspect-ratio: 16 / 9;",
                                 "border: 0;", "border-radius: 5px;", "}"])

    def test_quizzes_without_the_figures_anchor_are_said_and_left_out(self):
        changed = CONFIG.replace("Plugin.Description(),", "Plugin.Summary(),")
        self.files["config"].write_text(changed, encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        self.assertNotIn("PlantoirQuizzes", self.text("config"))

    def test_a_print_is_not_taken_for_the_computers_own_look(self):
        """#1261: darkmode.inline.ts, edited once over two builds; both edits
        or none. Quartz v4.5.0's own words around each place."""
        opening = 'document.addEventListener("nav", () => {\n  const switchTheme = () => {\n    switched()\n  }\n'
        listener = '  const themeChange = (e: MediaQueryListEvent) => {\n    const newTheme = e.matches ? "dark" : "light"\n  }\n})\n'
        with tempfile.TemporaryDirectory() as temporary:
            script = Path(temporary) / "darkmode.inline.ts"
            script.write_text(opening + listener, encoding="utf-8")
            build_site._wire_print_theme(script)
            once = script.read_text(encoding="utf-8")
            build_site._wire_print_theme(script)
            self.assertEqual(script.read_text(encoding="utf-8"), once)
            self.assertEqual(once.count(build_site.PRINT_THEME_MARKER), 1)
            self.assertIn("  const themeChange = (e: MediaQueryListEvent) => {\n    if (printing || computerDark.matches === computerIsDark) return\n", once)
            self.assertIn('window.addEventListener("beforeprint"', once)
            moved = opening + listener.replace("themeChange", "lookChange")
            script.write_text(moved, encoding="utf-8")
            build_site._wire_print_theme(script)
            self.assertEqual(script.read_text(encoding="utf-8"), moved)
            # Quartz's own file, where it is: the image, or a builder set up by hand.
            own = Path(os.environ.get("PLANTOIR_QUARTZ_DIR") or "/opt/quartz") / "quartz/components/scripts/darkmode.inline.ts"
            if own.is_file():
                shutil.copyfile(own, script)
                build_site._wire_print_theme(script)
                self.assertEqual(script.read_text(encoding="utf-8").count(build_site.PRINT_THEME_MARKER), 1)

    def test_a_moved_anchor_is_left_alone(self):
        changed = CONFIG.replace("Plugin.SyntaxHighlighting(", "Plugin.Highlighting(")
        self.files["config"].write_text(changed, encoding="utf-8")
        build_site.wire_quartz_additions(self.output)
        self.assertNotIn("CodeRunnerFences", self.text("config"))


if __name__ == "__main__":
    unittest.main()
