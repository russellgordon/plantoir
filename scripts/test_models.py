#!/usr/bin/env python3
"""
3D models a student can turn (#691): scripts/models.py against
contracts/shared-rules.json -> modelFences (embeds, fences, settings, files,
stl, view, siteCarries, keys, words) and siteHealth.checks (modelsNotReady),
over cubes made in code (model_samples.py). No network; the page's own
arithmetic (support/gated/three/plantoir-view-rules.js) runs in this
computer's Node, and says it was skipped without one.
"""

import inspect
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(HERE.parent / "contracts"))
sys.path.insert(0, str(HERE))

import contracts  # noqa: E402
import figures  # noqa: E402
import model_samples  # noqa: E402
import models  # noqa: E402
import page_features  # noqa: E402
import quizzes  # noqa: E402
import section_problems  # noqa: E402
import site_files  # noqa: E402
import site_health  # noqa: E402

REPOSITORY = HERE.parent
QUARTZ = REPOSITORY / "support" / "quartz"
VIEWER = REPOSITORY / "support" / "gated" / "three"
rules = models.rules


class InAFolder(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-models-"))
        self.addCleanup(shutil.rmtree, self.root, ignore_errors=True)
        self.content = self.root / "content"
        self.content.mkdir()
        self.output = self.root / "site"
        (self.output / "quartz" / "static").mkdir(parents=True)
        self.vendor = self.root / "vendor"
        (self.vendor / "three").mkdir(parents=True)
        (self.vendor / "three" / "three.module.js").write_text("// stand-in\n")

    def put(self, place, data=b""):
        path = self.content / place
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data.encode("utf-8") if isinstance(data, str) else data)
        return path

    def prepare(self, text, place="Unit 1/Lesson", source=None, vendor=None):
        """One page, as the build does it: embeds first, then the pass."""
        prepared, _ = models.with_embeds_as_blocks(text)
        said = []
        outcome = models.prepare(
            [{"place": place, "text": prepared, "source": text if source is None else source, "path": place + ".md"}],
            self.output, self.content, vendor_dir=vendor or self.vendor, printer=said.append)
        return outcome, said

    def manifest(self):
        path = self.output / "quartz" / "plantoir-models" / "manifest.json"
        return json.loads(path.read_text(encoding="utf-8")) if path.is_file() else None


class ContractCases(InAFolder):
    def test_every_embed_case(self):
        for case in rules("embeds", "cases"):
            with self.subTest(case["name"]):
                changed, count = models.with_embeds_as_blocks(case["page"])
                if case["becomes"] is None:
                    self.assertEqual((changed, count), (case["page"], 0))
                    self.assertEqual(models.models_on_page(changed), [])
                else:
                    self.assertEqual((changed, count), (case["becomes"], 1))
                    self.assertEqual(len(models.models_on_page(changed)), 1)

    def test_every_fence_case(self):
        for case in rules("fences", "cases"):
            with self.subTest(case["name"]):
                found = [{"block": one["block"], "line": one["line"]} for one in models.models_on_page(case["page"])]
                self.assertEqual(found, case["found"])

    def test_a_block_opened_in_a_list_item(self):
        """On the marker's own line it is a model; behind a second marker
        there it stays code, as a sketch and a tune do."""
        self.assertEqual(len(models.models_on_page("- ```3d\n  file: a.stl\n  ```\n")), 1)
        self.assertEqual(models.models_on_page("- - ```3d\n    file: a.stl\n    ```\n"), [])

    def test_every_settings_case(self):
        for case in rules("settings", "cases"):
            with self.subTest(case["name"]):
                read = models.read_block(case["body"])
                self.assertEqual(read["settings"], case["settings"])
                for kind in ("problems", "notes"):
                    found = [{"reason": one["reason"], "blockLine": one["blockLine"]} for one in read[kind]]
                    self.assertEqual(found, case[kind])

    def test_every_file_case(self):
        for case in rules("files", "cases"):
            with self.subTest(case["name"]):
                shutil.rmtree(self.content)
                self.content.mkdir()
                for place in case["files"]:
                    self.put(place)
                found = models.CourseFiles(self.content).find(case["value"], case["page"])
                self.assertEqual(found, case["found"])

    def test_every_key_case(self):
        for case in rules("keys", "cases"):
            with self.subTest(case["name"]):
                self.assertEqual([one["key"] for one in models.models_on_page(case["page"])], [case["key"]])

    def test_every_site_carries_case(self):
        self.put("cube.stl", model_samples.binary_stl())
        self.put("cube.glb", model_samples.glb())
        for case in rules("siteCarries", "cases"):
            with self.subTest(case["name"]):
                for old in self.content.rglob("*.md"):
                    os.remove(old)
                hidden = []
                for number, one in enumerate(case["pages"]):
                    self.put(f"Page {number}.md", one["text"])
                    if not one["visible"]:
                        hidden.append(models.with_embeds_as_blocks(one["text"])[0])
                models.embeds_become_blocks_in_the_builds_copy(self.content)
                pages = models.pages_students_see(self.content, lambda text: text in hidden,
                                                  lambda path: path.stem, lambda path: None)
                outcome = models.prepare(pages, self.output, self.content, vendor_dir=self.vendor,
                                         printer=lambda line: None)
                self.assertEqual(outcome["counts"], {"three": case["three"]})
                page_features.install_gated_assets(self.output, outcome["counts"], vendor_dir=self.vendor,
                                                   support_dir=REPOSITORY / "support", printer=lambda line: None)
                carried = self.output / "quartz" / "static" / "three" / "plantoir-viewer.js"
                self.assertEqual(carried.is_file(), case["three"] > 0)

    def test_every_case_of_a_problems_parts(self):
        for case in rules("words", "partsCases"):
            with self.subTest(case["name"]):
                self.assertEqual(models.problem_parts(case["problem"], models.words()), case["parts"])

    def test_every_reason_has_its_parts_and_can_be_said(self):
        said = models.words()
        for reason, written in said["reasons"].items():
            with self.subTest(reason):
                self.assertEqual(list(written), ["name", "wentWrong", "likelyCause", "whatToDo"])
                self.assertLessEqual(len(written["name"].split()), 5, "the row's few words")
                self.assertFalse(written["name"].endswith("."))
                for part in ("wentWrong", "whatToDo"):
                    self.assertTrue(written[part].endswith("."), written[part])
                line = models.reason_sentence({"reason": reason, "file": "a.stl", "value": "x"}, said)
                self.assertNotIn("{", line)
                self.assertNotIn("None", line)
        self.assertEqual(list(said["notes"]), ["unknownSetting"])


class FileTests(InAFolder):
    def read(self, name, data):
        return models.read_model(self.put(name, data))

    def test_a_binary_stl_that_says_solid_is_binary(self):
        read = self.read("a.stl", model_samples.binary_stl(b"solid made in code"))
        self.assertEqual(read, {"ok": True, "kind": "stl", "triangles": 12, "bytes": 684})
        read = self.read("b.stl", model_samples.binary_stl(b"solid made in code", b"more"))
        self.assertEqual((read["ok"], read["triangles"], read["bytes"]), (True, 12, 688))

    def test_a_text_stl_is_text(self):
        read = self.read("a.stl", model_samples.text_stl())
        self.assertEqual((read["ok"], read["kind"], read["triangles"]), (True, "stl", None))

    def test_stls_that_cannot_be_shown(self):
        for name, data, reason in (
                ("no triangles", b" " * 80 + struct.pack("<I", 0), "emptyModel"),
                ("text with none", b"solid nothing\nendsolid nothing\n", "emptyModel"),
                ("cut short", model_samples.binary_stl()[:400], "notAModel"),
                ("a page of text", b"This is not a model.\n" * 20, "notAModel"),
                ("nothing", b"", "notAModel")):
            with self.subTest(name):
                self.assertEqual(self.read("a.stl", data), {"ok": False, "reason": reason})

    def test_a_glb(self):
        read = self.read("a.GLB", model_samples.glb())
        self.assertEqual((read["ok"], read["kind"], read["triangles"]), (True, "glb", None))

    def test_a_glb_that_holds_its_picture_as_data_is_whole(self):
        def change(said):
            said["images"] = [{"uri": "data:image/png;base64,AAAA"}]
        self.assertTrue(self.read("a.glb", model_samples.glb(change))["ok"])

    def test_glbs_that_cannot_be_shown(self):
        def outside_buffer(said):
            said["buffers"][0]["uri"] = "cube.bin"

        def outside_picture(said):
            said["images"] = [{"uri": "https://example.com/wood.png"}]

        def draco(said):
            said["extensionsUsed"] = ["KHR_draco_mesh_compression"]

        def ktx(said):
            said["extensionsUsed"] = said["extensionsRequired"] = ["KHR_texture_basisu"]

        def empty(said):
            said["meshes"] = []
        whole = model_samples.glb()
        glb_of_version_1 = whole[:4] + struct.pack("<I", 1) + whole[8:]
        for name, data, reason in (
                ("its shapes are in another file", model_samples.glb(outside_buffer), "pointsOutside"),
                ("its picture is on another website", model_samples.glb(outside_picture), "pointsOutside"),
                ("draco", model_samples.glb(draco), "packed"),
                ("pictures it cannot be read without", model_samples.glb(ktx), "packed"),
                ("no shapes", model_samples.glb(empty), "emptyModel"),
                ("cut short", model_samples.glb()[:200], "notAModel"),
                ("the first version of the kind", glb_of_version_1, "notAModel"),
                ("an stl by another name", model_samples.binary_stl(), "notAModel")):
            with self.subTest(name):
                self.assertEqual(self.read("a.glb", data), {"ok": False, "reason": reason})

    def test_a_glb_whose_lists_are_not_lists_is_one_problem(self):
        """Its fault stays its own: the course's other models are shown."""
        self.put("Media/cube.stl", model_samples.binary_stl())
        for name in ("buffers", "images", "meshes", "extensionsUsed", "extensionsRequired"):
            for value in (5, True, {"0": "x"}, None):
                with self.subTest(name, value=value):
                    def change(said):
                        said[name] = value
                    self.put("Media/odd.glb", model_samples.glb(change))
                    outcome, _ = self.prepare("![[odd.glb]]\n\n![[cube.stl]]\n")
                    self.assertEqual(([one["reason"] for one in outcome["problems"]], outcome["shown"]),
                                     (["notAModel"], 1))

    def test_pictures_it_can_be_read_without_are_not_a_problem(self):
        def ktx(said):
            said["extensionsUsed"] = ["KHR_texture_basisu"]
        self.assertTrue(self.read("a.glb", model_samples.glb(ktx))["ok"])


class PassTests(InAFolder):
    def setUp(self):
        super().setUp()
        self.put("Media/cube.stl", model_samples.binary_stl())

    def test_what_the_site_is_handed(self):
        self.put("Media/cube.png", b"picture")
        outcome, said = self.prepare(
            '```3d\nfile: cube.stl\ntitle: A cube\nalt: Ten a side.\ncolour: "#d35400"\n'
            "download: true\npicture: cube.png\n```\n")
        self.assertEqual((outcome["problems"], outcome["notes"], outcome["shown"]), ([], [], 1))
        manifest = self.manifest()
        self.assertEqual(manifest["words"], rules("words", "site"))
        self.assertEqual(manifest["steps"], rules("view", "steps"))
        key = figures.key_of('file: cube.stl\ntitle: A cube\nalt: Ten a side.\ncolour: "#d35400"\n'
                             "download: true\npicture: cube.png")
        entry = manifest["pages"]["Unit 1/Lesson.md"][key]
        self.assertEqual(entry, {
            "ok": True, "title": "A cube", "alt": "Ten a side.", "kind": "stl", "triangles": 12, "height": 400,
            "view": {"azimuth": 45, "elevation": 30, "distance": 1}, "colour": "#d35400", "colourAsked": True,
            "download": True, "model": "Media/cube.stl", "picture": "Media/cube.png", "size": "about 0.5 MB"})
        self.assertEqual(len(said), 1)

    def test_without_a_word_from_the_teacher_the_name_of_the_file_stands_without_its_ending(self):
        """Ruling 349.8 (page forty-nine, 8a). The website and paper both
        print `alt`; the address keeps the whole name."""
        self.put("Media/Not_Connected.stl", model_samples.binary_stl())
        self.put("Media/robot.glb", model_samples.glb())
        for typed, shown, model in (("Not_Connected.stl", "Not_Connected", "Media/Not_Connected.stl"),
                                    ("robot.glb|300", "robot", "Media/robot.glb")):
            with self.subTest(typed):
                self.prepare(f"![[{typed}]]\n")
                entry = list(self.manifest()["pages"]["Unit 1/Lesson.md"].values())[0]
                self.assertEqual((entry["title"], entry["alt"], entry["model"], entry["download"], entry["picture"]),
                                 (None, shown, model, False, None))

    def test_the_teachers_words_take_the_place_of_the_files_name(self):
        for page, title, alt in (("![[cube.stl|Two parts that do not touch]]\n", None, "Two parts that do not touch"),
                                 ("```3d\nfile: cube.stl\ntitle: A cube\n```\n", "A cube", None)):
            with self.subTest(page):
                self.prepare(page)
                entry = list(self.manifest()["pages"]["Unit 1/Lesson.md"].values())[0]
                self.assertEqual((entry["title"], entry["alt"]), (title, alt))

    def test_the_size_counts_the_model_and_the_viewer(self):
        first = int(rules("viewer", "firstLoadBytes", "gzipped"))
        self.put("Media/big.stl", model_samples.binary_stl(after=b" " * (3_900_000 - 684)))
        self.prepare("![[big.stl]]\n")
        entry = list(self.manifest()["pages"]["Unit 1/Lesson.md"].values())[0]
        self.assertEqual(entry["size"], f"about {(3_900_000 + first) / 1_000_000:.1f} MB")

    def test_a_problem_names_its_own_line_in_the_teachers_file(self):
        outcome, said = self.prepare("Words.\n\n```3d\nfile: cube.stl\nview: sideways\n```\n\n![[part.3mf]]\n")
        places = [(one["block"], one["line"], one["reason"]) for one in outcome["problems"]]
        self.assertEqual(places, [(1, 5, "viewNotKnown"), (2, 8, "notAKind")])
        self.assertEqual(outcome["shown"], 1, "a view that cannot be read does not stop the model")
        self.assertIn("plantoir: error: Unit 1/Lesson.md: model 2, line 8: “part.3mf” can’t be shown. "
                      "It isn’t a kind of model the website can show. Save it again as STL or GLB.", said)

    def test_one_problem_a_model_what_stops_it_first(self):
        outcome, _ = self.prepare("```3d\nheight: tall\nfile: nowhere.stl\n```\n")
        self.assertEqual([one["reason"] for one in outcome["problems"]], ["fileNotFound"])

    def test_a_picture_that_cannot_be_shown_leaves_the_model(self):
        self.put("Media/notes.pdf", b"x")
        for value, reason in (("nowhere.png", "pictureNotFound"), ("notes.pdf", "pictureNotAPicture")):
            with self.subTest(value):
                outcome, _ = self.prepare(f"```3d\nfile: cube.stl\npicture: {value}\n```\n")
                self.assertEqual([one["reason"] for one in outcome["problems"]], [reason])
                self.assertEqual(outcome["problems"][0]["line"], 3)
                self.assertEqual(outcome["shown"], 1)

    def test_an_unknown_setting_is_only_a_note(self):
        outcome, said = self.prepare("```3d\nfile: cube.stl\ncamera: iso\n```\n")
        self.assertEqual((outcome["problems"], outcome["shown"]), ([], 1))
        self.assertIn("plantoir: note: Unit 1/Lesson.md: model 1, line 3: camera isn’t a setting of a 3D model, "
                      "so it was left out.", said)

    def test_without_the_viewer_every_model_is_a_problem_and_nothing_is_handed_over(self):
        self.prepare("![[cube.stl]]\n")
        self.assertIsNotNone(self.manifest())
        outcome, _ = self.prepare("![[cube.stl]]\n", vendor=self.root / "nothing")
        self.assertEqual([one["reason"] for one in outcome["problems"]], ["viewerMissing"])
        self.assertEqual(outcome["counts"], {"three": 0})
        self.assertIsNone(self.manifest(), "the last build's models would be placed")

    def test_the_teachers_file_is_never_changed(self):
        page = self.put("Lesson.md", "![[cube.stl]]\n")
        media = self.put("Media/Notes.md", "![[cube.stl]]\n")
        self.assertEqual(models.embeds_become_blocks_in_the_builds_copy(self.content, skip=lambda part: part == "Media"), 1)
        self.assertIn("```3d\nfile: cube.stl\n```", page.read_text(encoding="utf-8"))
        self.assertEqual(media.read_text(encoding="utf-8"), "![[cube.stl]]\n")


class SupportsTests(InAFolder):
    """modelFences.files.supports (#1236, ruling 309): one file is one model,
    and what the page-authoring skill tells an assistant about supports."""

    SKILL = REPOSITORY / "support" / "agent_guidance" / "skills" / "plantoir-page-authoring" / "SKILL.md"

    def advice(self):
        text = self.SKILL.read_text(encoding="utf-8")
        start = text.index("- **Supports for 3D printing")
        return text[start:text.index("\n- ", start + 1)]

    def test_a_file_of_supports_beside_the_model_is_neither_needed_nor_looked_for(self):
        self.put("Media/bracket.stl", model_samples.binary_stl())
        page = "![[bracket.stl]]\n"
        alone, _ = self.prepare(page)
        handed = self.manifest()
        self.put("Media/bracket-supports.stl", model_samples.binary_stl())
        beside, _ = self.prepare(page)
        self.assertEqual((alone["shown"], alone["problems"], alone["notes"]), (1, [], []))
        self.assertEqual(beside, alone)
        self.assertEqual(self.manifest(), handed)

    def test_the_skills_two_models_are_two_ordinary_embeds(self):
        embeds = re.findall(r"`(!\[\[[^`]+\]\])`", self.advice())
        self.assertEqual(len(embeds), 2)
        for embed in embeds:
            name = re.match(r"!\[\[([^|\]]+)", embed).group(1)
            self.put("Media/" + name, model_samples.binary_stl())
        outcome, _ = self.prepare("\n".join(embeds) + "\n")
        self.assertEqual((outcome["models"], outcome["shown"], outcome["problems"], outcome["notes"]),
                         (2, 2, [], []))

    def test_the_skill_says_the_three_points(self):
        said = " ".join(self.advice().split())
        for point in ("One file is one model", "a separate file of only the supports is not needed",
                      "Plantoir does not look for one",
                      "neither makes supports nor finds them", "is shown as it is",
                      "a picture of the slicer"):
            with self.subTest(point):
                self.assertIn(point, said)


class HelpTests(unittest.TestCase):
    """What Help's page on 3D models says of the button (ruling 349.7)."""

    def test_help_says_what_the_size_counts_on_every_copy(self):
        page = (REPOSITORY / "help" / "pages" / "models-3d.md").read_text(encoding="utf-8")
        seen = page.split("\n## What students see\n")[1].split("\n## ")[0]
        self.assertIn("\n- **A button named Open the model**, with the size of what it brings. The size counts what "
                      "opens the model as well as the model's file, so even a small model says about 0.5 MB. The "
                      "model opens in place on the page when a student presses it, and never before.\n", seen)
        self.assertNotIn("{{", seen.split("**A button named Open the model**")[0].split("marked.")[1],
                         "the line stands on one platform's copy only")
        first = int(rules("viewer", "firstLoadBytes", "gzipped"))
        self.assertEqual(f"{first / 1_000_000:.1f}", "0.5", "Help names a size the button no longer says")


class BuildTests(unittest.TestCase):
    """The pass stands where it must in the build."""

    def test_the_build_runs_it_before_the_checks_and_after_the_pasted_frames(self):
        import build_site
        source = inspect.getsource(build_site.build_section_site)
        frames = source.index("pasted_frames.replace_in_the_builds_copy(")
        embeds = source.index("models.embeds_become_blocks_in_the_builds_copy(")
        drawn = source.index("_prepare_figures(")
        ready = source.index("_prepare_models(content_root, output_dir)")
        checked = source.index("_check_quizzes(content_root, output_dir)")
        told = source.index('"model_problems": models.health_finding_facts(models_here)')
        carried = source.index('gated_counts.update(models_here["counts"])')
        self.assertEqual(sorted([frames, embeds, drawn, ready, checked, told, carried]),
                         [frames, embeds, drawn, ready, checked, told, carried])

    def test_a_fault_in_the_pass_leaves_the_blocks_as_text(self):
        import contextlib
        import io
        import build_site
        with tempfile.TemporaryDirectory() as folder:
            output = Path(folder)
            (output / "quartz" / models.WORKSPACE).mkdir(parents=True)
            real = models.prepare

            def broken(*args, **kwargs):
                raise OSError(28, "No space left on device")
            models.prepare = broken
            try:
                with contextlib.redirect_stdout(io.StringIO()):
                    outcome = build_site._prepare_models(output, output)
            finally:
                models.prepare = real
            self.assertEqual((outcome["counts"], outcome["problems"]), ({"three": 0}, []))
            self.assertFalse((output / "quartz" / models.WORKSPACE).exists())


class FolderProblemTests(unittest.TestCase):
    def test_every_case_of_the_finding(self):
        table = {entry["name"]: entry for entry in contracts.section("shared-rules", "siteHealth", "checks")}
        for case in table["modelsNotReady"]["cases"]:
            with self.subTest(case["name"]):
                found = site_health.models_finding({"model_problems": case["models"]}, case["course"],
                                                   case["section"], table)
                self.assertEqual((found.sentence, found.detail), (case["sentence"], case["detail"]))

    def test_the_problems_tab_has_the_kind(self):
        kinds = {one["kind"]: one for one in contracts.section("shared-rules", "sectionProblems", "kinds")}
        self.assertEqual((kinds["modelsNotReady"]["label"], kinds["modelsNotReady"]["facts"]),
                         ("3D model", "model_problems"))
        self.assertIn("modelsNotReady", section_problems._MAKERS)

    def test_a_model_in_a_choice_is_refused(self):
        page = "> [!quiz] Which?\n> - [x] This\n>   ![[cube.stl]]\n> - [ ] That\n"
        prepared, _ = models.with_embeds_as_blocks(page)
        self.assertEqual([one["problem"] for one in quizzes.quizzes_on_page(prepared)], ["modelInAChoice"])


class SiteTests(unittest.TestCase):
    """The site's half, read as text (it runs in the image and a browser)."""

    def setUp(self):
        self.transformer = (QUARTZ / "plugins" / "transformers" / "plantoirModels.ts").read_text(encoding="utf-8")
        self.loader = (QUARTZ / "components" / "scripts" / "models.inline.ts").read_text(encoding="utf-8")
        self.viewer = (VIEWER / "plantoir-viewer.js").read_text(encoding="utf-8")

    def test_the_buttons_are_the_contracts_in_its_order(self):
        listed = re.search(r"const CONTROLS = \[(.*?)\]", self.transformer).group(1)
        self.assertEqual(re.findall(r'"([a-zA-Z]+)"', listed), rules("page", "controls"))
        for name in rules("page", "controls"):
            self.assertIn(name, rules("words", "site"))

    def test_both_files_are_declared_to_the_sites_emitter(self):
        self.assertIn("declared.push(entry.model)", self.transformer)
        self.assertIn("declared.push(entry.picture)", self.transformer)

    def test_the_check_of_a_sites_files_reads_the_models_address(self):
        html = '<figure class="pl-model" data-model-file="Media/phone-stand.stl"></figure>'
        self.assertEqual(site_files.addresses_in_html(html), ["/Media/phone-stand.stl"])
        self.assertIn("node.properties.dataModelFile = model", self.transformer)

    def test_the_download_link_is_left_to_the_browser(self):
        """The site's router takes every other link: it would go to the file."""
        start = self.transformer.index('className: ["pl-model-download"]')
        link = self.transformer[start:self.transformer.index("text(words.download)", start)]
        self.assertIn("download: name", link)
        self.assertIn("dataRouterIgnore: true", link)

    def test_a_model_that_does_not_open_gives_the_keyboard_back(self):
        ending = self.loader[self.loader.index("} finally {"):self.loader.index("// A picture of every open model")]
        self.assertGreater(ending.index("button.focus({ preventScroll: true })"),
                           ending.index("button.disabled = false"))

    def test_nothing_is_fetched_before_a_press(self):
        opening = self.loader.index("async function openInPlace(")
        self.assertGreater(self.loader.index("import(address("), opening)
        self.assertNotIn("import(", self.loader[:opening])
        self.assertIn('button.addEventListener("click", pressed)', self.loader)

    def test_the_viewer_asks_only_for_files_beside_it(self):
        for file in VIEWER.iterdir():
            text = file.read_text(encoding="utf-8")
            self.assertNotRegex(text, r"https?://", file.name)
            for address in re.findall(r'from "([^"]+)"', text):
                self.assertTrue(address.startswith("./"), address)
                name = address[2:]
                self.assertIn(name, rules("viewer", "files"))
        self.assertIn('address.startsWith("blob:") || address.startsWith("data:") ? address : "data:,"', self.viewer)

    def test_the_words_a_browser_shows_come_from_the_contract(self):
        for sentence in rules("words", "site").values():
            for text in (self.transformer, self.loader, self.viewer):
                self.assertNotIn(f'"{sentence}"', text)


@unittest.skipUnless(shutil.which("node"), "no Node on this computer: the page's arithmetic was not run")
class ViewArithmeticTests(unittest.TestCase):
    """plantoir-view-rules.js against modelFences.view and .stl, in Node."""

    def test_every_case(self):
        with tempfile.TemporaryDirectory() as folder:
            shutil.copyfile(VIEWER / "plantoir-view-rules.js", Path(folder) / "rules.mjs")
            script = Path(folder) / "run.mjs"
            script.write_text(
                'import * as rules from "./rules.mjs"\n'
                "import { readFileSync } from 'fs'\n"
                "const given = JSON.parse(readFileSync(0, 'utf8'))\n"
                "const pressed = given.view.map((c) => rules.pressed(c.from, c.press, given.steps))\n"
                "const bytes = given.stl.map((c) => rules.stlBytes(new ArrayBuffer(c.bytes), c.triangles).byteLength)\n"
                "const there = given.named.map((v) => rules.viewOf(rules.cameraAt(v, 7), 7))\n"
                "const front = rules.cameraAt(given.named[0], 7)\n"
                "const fits = [rules.fittingDistance(1, 40, 800, 400), rules.fittingDistance(1, 40, 200, 400)]\n"
                "console.log(JSON.stringify({ pressed, bytes, there, front, fits }))\n", encoding="utf-8")
            named = list(rules("view", "named").values())
            given = {"view": rules("view", "cases"), "steps": rules("view", "steps"),
                     "stl": rules("stl", "cases"), "named": named}
            run = subprocess.run(["node", str(script)], input=json.dumps(given), capture_output=True, text=True,
                                 encoding="utf-8", timeout=60)
            self.assertEqual(run.returncode, 0, run.stderr)
            answer = json.loads(run.stdout)
        for case, got in zip(rules("view", "cases"), answer["pressed"]):
            with self.subTest(case["name"]):
                for part, wanted in case["to"].items():
                    self.assertAlmostEqual(got[part], wanted, places=6)
        self.assertEqual(answer["bytes"], [case["given"] for case in rules("stl", "cases")])
        for wanted, got in zip(named, answer["there"]):
            for part in wanted:
                self.assertAlmostEqual(got[part], wanted[part], places=6)
        self.assertAlmostEqual(answer["front"]["z"], 7)
        self.assertAlmostEqual(answer["front"]["x"], 0)
        self.assertGreater(answer["fits"][1], answer["fits"][0], "a narrow page needs the camera farther off")


if __name__ == "__main__":
    unittest.main()
