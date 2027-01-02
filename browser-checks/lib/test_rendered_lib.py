"""
Tests for the rendered check's two Python helpers (#597): planting the
fixture pages and taking them out again, and the sabotages' guard rails.

    python3 browser-checks/lib/test_rendered_lib.py

No Docker, no browser, no network. verify.sh runs it in 6h-r before the
rendered check, so a planting that would leave a course changed fails there
first.
"""
from __future__ import annotations

import json
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import plant_rendered  # noqa: E402
import sabotage  # noqa: E402



def run_node_test(case, name):
    """One of the Node tests beside this file, which print OK: or FAIL: a case."""
    ran = subprocess.run(["node", str(HERE / name)], capture_output=True, text=True, encoding="utf-8", timeout=60)
    case.assertEqual(ran.returncode, 0, ran.stdout + ran.stderr)


ROWS = json.loads((HERE.parent / "rendered_rows.json").read_text(encoding="utf-8"))


def make_course(root: Path, config: dict) -> Path:
    course = root / "courses" / "ABC1O"
    course.mkdir(parents=True)
    # Written as the app writes it, byte for byte what remove must restore.
    (course / "course_config.json").write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")
    return course


class PlantAndRemove(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-rendered-test-"))

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_plant_then_remove_leaves_the_course_byte_for_byte(self):
        course = make_course(self.root, {"course_code": "ABC1O", "shared_folders": ["Concepts"], "fonts": "{'a': 1}"})
        before = (course / "course_config.json").read_bytes()
        self.assertEqual(plant_rendered.plant(course), 0)
        folder = course / plant_rendered.FOLDER
        pages = sorted(path.name for path in folder.glob("*.md"))
        self.assertEqual(pages, sorted(path.name for path in plant_rendered.PAGES.glob("*.md")))
        self.assertIn(plant_rendered.FOLDER, json.loads((course / "course_config.json").read_text())["shared_folders"])
        with zipfile.ZipFile(folder / plant_rendered.SKETCH_NAME) as sketch:
            self.assertIn('label="A"', sketch.read("geogebra.xml").decode("utf-8"))
        self.assertTrue((folder / plant_rendered.CIRCUIT_NAME).read_text(encoding="utf-8").startswith("$ "))
        self.assertTrue((folder / plant_rendered.PDF_NAME).read_bytes().startswith(b"%PDF-"))
        self.assertTrue((folder / plant_rendered.PICTURE_NAME).read_bytes().startswith(b"\x89PNG"))
        self.assertEqual(plant_rendered.remove(course), 0)
        self.assertFalse(folder.exists())
        self.assertEqual((course / "course_config.json").read_bytes(), before)

    def test_remove_after_the_settings_changed_takes_out_only_its_entry(self):
        course = make_course(self.root, {"course_code": "ABC1O", "shared_folders": ["Concepts"]})
        plant_rendered.plant(course)
        config = json.loads((course / "course_config.json").read_text())
        config["hidden"] = ["Media"]
        (course / "course_config.json").write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")
        plant_rendered.remove(course)
        after = json.loads((course / "course_config.json").read_text())
        self.assertEqual(after["shared_folders"], ["Concepts"])
        self.assertEqual(after["hidden"], ["Media"])

    def test_a_folder_of_the_teachers_own_is_never_replaced(self):
        course = make_course(self.root, {"shared_folders": []})
        own = course / plant_rendered.FOLDER
        own.mkdir()
        (own / "Mine.md").write_text("a teacher's page\n", encoding="utf-8")
        self.assertEqual(plant_rendered.plant(course), 1)
        self.assertEqual(plant_rendered.remove(course), 0)
        self.assertTrue((own / "Mine.md").is_file())

    def test_an_already_shared_folder_is_left_shared(self):
        course = make_course(self.root, {"shared_folders": [plant_rendered.FOLDER]})
        before = (course / "course_config.json").read_bytes()
        plant_rendered.plant(course)
        self.assertEqual((course / "course_config.json").read_bytes(), before)
        plant_rendered.remove(course)
        self.assertEqual((course / "course_config.json").read_bytes(), before)


class Sabotages(unittest.TestCase):
    def test_every_sabotage_has_a_way_to_be_done_and_aims_at_a_real_row(self):
        rows = {row["name"]: row for row in ROWS["rows"]}
        named = [one["name"] for one in ROWS["sabotages"]]
        self.assertEqual(sorted(named), sorted(sabotage.DOERS))
        for one in ROWS["sabotages"]:
            self.assertIn(one["aims"], rows, one["name"])
            self.assertIn(one["page"], ROWS["pages"], one["name"])
            target = rows[one["aims"]]
            self.assertIn(target["page"], (one["page"], "*"), one["name"])
            for other in one["alsoRed"]:
                self.assertIn(other, rows, one["name"])
            self.assertTrue(one["reason"].strip(), one["name"])

    def test_every_row_is_proven_red_by_some_sabotage(self):
        aimed = {one["aims"] for one in ROWS["sabotages"]}
        unproven = [row["name"] for row in ROWS["rows"] if row["name"] not in aimed]
        self.assertEqual(unproven, [])

    def test_a_deployed_only_row_is_proven_only_on_its_hosts(self):
        # Embeds run on deployed sites only (597b): their sabotage names the
        # same hosts, so verify.sh's local --expect-red all says NOTE for it.
        rows = {row["name"]: row for row in ROWS["rows"]}
        for one in ROWS["sabotages"]:
            if rows[one["aims"]].get("hosts"):
                self.assertEqual(one.get("hosts"), rows[one["aims"]]["hosts"], one["name"])

    def test_every_fixture_page_is_named(self):
        pages = {path.stem for path in plant_rendered.PAGES.glob("*.md")}
        self.assertEqual(pages, set(ROWS["pages"]))
        for page, address in ROWS["pages"].items():
            self.assertEqual(address, "Rendered-Check/" + page.replace(" ", "-"))

    def test_the_dialog_sabotage_says_it_is_due_before_the_sketch_can_open(self):
        # #974: the drag row read a marker the sabotage set only once the
        # sketch was open, so a drag in the gap before it met an unbroken
        # sketch and passed. The page now says so on <html> as its script's
        # first act, the drag row waits on that, and a sabotage that never
        # finishes is not read as the row's own reason ("did not move").
        root = Path(tempfile.mkdtemp(prefix="plantoir-rendered-test-"))
        try:
            page = sabotage.page_file(root, "Sketch")
            page.parent.mkdir(parents=True)
            page.write_text("<html><head></head><body></body></html>", encoding="utf-8")
            sabotage.geogebra_dialog(root)
            script = (root / "static" / "rendered-sabotage" / "geogebra-dialog.js").read_text(encoding="utf-8")
            first = script.strip().splitlines()[1].strip()
            self.assertEqual(first, 'document.documentElement.dataset.renderedSabotage = "dialog pending"')
            self.assertIn('document.documentElement.dataset.renderedSabotage = "dialog removed"', script)
        finally:
            shutil.rmtree(root)
        checks = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        drag = checks[checks.index('ROW_CHECKS["geogebra drag"]'):checks.index('ROW_CHECKS["geogebra reset"]')]
        self.assertIn("document.documentElement.dataset.renderedSabotage", drag)
        self.assertNotIn("f.dataset.renderedSabotage", drag)
        reason = [one["reason"] for one in ROWS["sabotages"] if one["name"] == "geogebra dialog"][0]
        never_finished = drag[drag.index("if (!settled)"):].split("\n")[0]
        self.assertNotIn(reason, never_finished)

    def test_a_sabotage_that_never_answers_is_given_up_at_its_limit(self):
        # One hung the whole pass at the gate of 2026-12-29.
        if shutil.which("node") is None:
            self.skipTest("no Node on this computer")
        ran = subprocess.run(["node", str(HERE / "test_time_limit.mjs")], capture_output=True, text=True, timeout=60)
        self.assertEqual(ran.returncode, 0, ran.stdout + ran.stderr)
        checks = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        self.assertIn("withinLimit(runPage(browser, name, base, sabotage.page", checks)

    def test_the_long_tune_is_drawn_as_one_line(self):
        root = Path(tempfile.mkdtemp(prefix="plantoir-rendered-test-"))
        try:
            page = sabotage.page_file(root, "Music")
            page.parent.mkdir(parents=True)
            one = ('<figure><div style="padding-bottom:24%;" class="abcjs-container pl-music-drawing">'
                   '<svg viewBox="0 0 770 187.05"></svg></div>{}</figure>')
            long = ('<figure><div style="padding-bottom:77.8%;" class="abcjs-container pl-music-drawing">'
                    '<svg viewBox="0 0 770 599.7"></svg></div>plantoir-rendered-music-long</figure>')
            page.write_text(one.format("first") + long + one.format("last"), encoding="utf-8")
            sabotage.music_long_line(root)
            sliver = long.replace("77.8%", "7.780%").replace("0 0 770 ", "0 0 7700 ")
            self.assertEqual(page.read_text(encoding="utf-8"), one.format("first") + sliver + one.format("last"))
        finally:
            shutil.rmtree(root)

    def test_refuses_a_folder_without_the_pages(self):
        empty = Path(tempfile.mkdtemp(prefix="plantoir-rendered-test-"))
        try:
            answer = subprocess.run([sys.executable, str(HERE / "sabotage.py"), "apply", str(empty), "clean page"],
                                    capture_output=True, text=True)
            self.assertEqual(answer.returncode, 1)
            self.assertIn("none of the rendered check's pages", answer.stdout)
        finally:
            shutil.rmtree(empty)

    def test_refuses_a_courses_real_site(self):
        root = Path(tempfile.mkdtemp(prefix="plantoir-rendered-test-"))
        try:
            site = root / "EXC2O" / ".merged_output" / "section1" / "public"
            (site / "Rendered-Check").mkdir(parents=True)
            (site / "Rendered-Check" / "Diagrams.html").write_text("<head></head>", encoding="utf-8")
            answer = subprocess.run([sys.executable, str(HERE / "sabotage.py"), "apply", str(site), "tikz size"],
                                    capture_output=True, text=True)
            self.assertEqual(answer.returncode, 1)
            self.assertIn("refuses a course's real site", answer.stdout)
            self.assertEqual((site / "Rendered-Check" / "Diagrams.html").read_text(encoding="utf-8"), "<head></head>")
        finally:
            shutil.rmtree(root)


class ModelsAndTunesOnAWebsite(unittest.TestCase):
    """#1233, ruling 318.6: the website check opens 3D models and plays tunes."""

    def test_models_and_tunes_are_judged_by_what_the_page_and_the_website_say(self):
        run_node_test(self, "test_website_check_models_and_tunes.mjs")


class TheSitesOwnFiles(unittest.TestCase):
    """#669: a GitHub Pages website stands in a folder of its address, and the
    first real run there failed a tune that played from the site's own copy."""

    def test_a_site_in_a_folder_of_its_address_is_judged_by_its_own_files(self):
        run_node_test(self, "test_site_path.mjs")

    def test_a_line_set_aside_by_ruling_is_known_on_a_site_in_a_folder(self):
        run_node_test(self, "test_allowed_by_ruling.mjs")


class ThisDeploysFiles(unittest.TestCase):
    """#597: on 2026-12-31 a deploy without its diagram engine passed on
    Cloudflare, whose main address answered from a copy saved before it."""

    def test_a_file_missing_from_the_deploy_fails_whatever_a_saved_copy_answers(self):
        run_node_test(self, "test_this_deploy.mjs")

    def test_every_file_the_site_was_asked_for_is_judged_on_a_deployed_site(self):
        checks = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        self.assertIn('if (request.method() === "GET" && !askedOfTheSite.has(withoutFragment(request.url()))) askedOfTheSite.set(withoutFragment(request.url()), false)', checks)
        self.assertIn("if (response.ok() && askedOfTheSite.has(withoutFragment(response.url()))) askedOfTheSite.set(withoutFragment(response.url()), true)", checks)
        self.assertIn("  if (options.base) {\n    const outcome = toOutcome(\"this deploy's files\", saidOfThisDeploy(await judgeThisDeploy(askedOfTheSite, new URL(base).origin)))\n    say(", checks)

    def test_a_linked_file_counts_as_given_only_when_it_was(self):
        # A PDF or a licence page that is nowhere is never said to be in a
        # saved copy: its own row says what it answered.
        checks = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        for name in ("href", "address"):
            self.assertIn(f"askedOfTheSite.set(withoutFragment({name}), answer.ok())", checks)
        self.assertNotIn(", true)\n    const answer", checks)

    def in_the_checks_own_context(self, root, then):
        """What `then` prints, run after the real openContext, cut from the
        check, has opened a stand-in context for the site at `root`: no
        browser, but every name it uses must be there."""
        checks = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        begin = checks.index("const askedOfTheSite = new Map()")
        cut = checks[begin:checks.index("\nfunction watchPage(", begin)]
        script = f"""
import {{ answersFrom, pathAsked }} from "{(HERE / "site_path.mjs").as_uri()}"
const ROOT = "{root}"
""" + """
const ROWS = { thirdPartyHostsToday: { hosts: [] }, rows: [] }, PAGE_WATCH = "", MEDIA = /[.]mp3$/
""" + cut + """
const heard = {}
let router
const context = { exposeBinding: async () => {}, addInitScript: async () => {}, on: (name, hear) => { heard[name] = hear }, route: async (_, take) => { router = take } }
const { record } = await openContext({ newContext: async () => context }, "webkit", ROOT, "Python")
const ask = async (url, ok) => {
  const request = { url: () => url, method: () => "GET", isNavigationRequest: () => false, resourceType: () => "script" }
  await router({ request: () => request, continue: async () => {}, abort: async () => {} })
  if (ok !== null) heard.response({ ok: () => ok, url: () => url })
}
""" + then
        ran = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, encoding="utf-8", timeout=60)
        self.assertEqual(ran.returncode, 0, ran.stderr)
        return json.loads(ran.stdout)

    def test_the_checks_own_context_writes_down_what_was_asked_and_given(self):
        said = self.in_the_checks_own_context("https://a.example/", """
await ask("https://a.example/given.js#x", true)
await ask("https://a.example/given.js", false)
await ask("https://a.example/refused.js", false)
await ask("https://a.example/worker.js", null)
console.log(JSON.stringify(Object.fromEntries(askedOfTheSite)))
""")
        self.assertEqual(said, {"https://a.example/given.js": True, "https://a.example/refused.js": False, "https://a.example/worker.js": False})


    def test_a_file_fetched_before_a_press_is_seen_on_a_site_in_a_folder(self):
        # #669: on GitHub Pages the rows that say "nothing was fetched before a
        # press" looked for /static/... and could never have found it.
        said = self.in_the_checks_own_context("https://a.example/abc1o-s1-2027/", """
await ask("https://a.example/abc1o-s1-2027/static/three/three.js", true)
await ask("https://a.example/static/three/three.js", false)
await ask("https://a.example/another-site/a.js", true)
console.log(JSON.stringify(record.sitePaths))
""")
        self.assertEqual(said, ["/static/three/three.js", "/static/three/three.js", "/another-site/a.js"])


class ModelRowsLookAgain(unittest.TestCase):
    """No row judges a 3D model by one look (#1237): on a PC the picture of the
    canvas is empty until the machine has drawn it, and the rows that looked
    once failed there while the model was fine."""

    def test_only_the_wait_takes_a_single_look(self):
        code = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        start = code.index("async function lookUntil(")
        end = code.index("\n}\n", start)
        self.assertEqual(code[start:end].count("await look(canvas)"), 2)
        elsewhere = code[:start] + code[end:]
        self.assertNotIn("await look(", elsewhere, "a row looks once: use lookUntil, or hand.lookFor and hand.still")
        # Each kind of look is taken in one place: a screenshot by the look at
        # a model in hand, and that one by what modelInHand gives lookUntil.
        for name, taken in (("lookAt(", "  const screen = await lookAt(canvas)"),
                            ("lookInHand(", "    const seen = await lookInHand(canvas, engine)")):
            uses = [line for line in elsewhere.splitlines() if name in line and not line.startswith(("async function", "//"))]
            self.assertEqual(uses, [taken], "a row looks once: use lookUntil, or hand.lookFor and hand.still")


class ABrokenResetIsSeen(unittest.TestCase):
    """#1237: the rows that take the model in hand judge the canvas's own
    pixels, so every way Reset can break must turn all four red."""

    FOUR = {"model turn", "model zoom", "model move", "model moved reset"}
    BREAKS = ("model reset", "model reset empty", "model reset aside", "model reset size")

    def test_every_broken_reset_must_turn_all_four_rows_red(self):
        by_name = {one["name"]: one for one in ROWS["sabotages"]}
        for name in self.BREAKS:
            one = by_name[name]
            self.assertLessEqual(self.FOUR, {one["aims"], *one["mustRed"]}, name)
        for one in ROWS["sabotages"]:
            self.assertLessEqual(set(one.get("mustRed", [])), set(one["alsoRed"]), one["name"])
        checks = (HERE.parent / "rendered_features.mjs").read_text(encoding="utf-8")
        self.assertIn("problems.push(...mustRedProblems(sabotage, outcomes))", checks)
        # Each says the words the rows that press Reset first fail with.
        begin = checks.index("    async start() {")
        start = checks[begin:checks.index("\n    },\n", begin)]
        for name in self.BREAKS:
            self.assertIn(by_name[name].get("mustRedReason", by_name[name]["reason"]), start, name)

    def test_a_row_red_for_another_reason_proves_nothing(self):
        run_node_test(self, "test_must_red.mjs")

    def test_a_sketch_loading_what_its_lines_built_is_no_reset(self):
        run_node_test(self, "test_sketch_lines.mjs")

    def test_a_row_that_ran_out_of_time_says_what_it_was_waiting_for(self):
        run_node_test(self, "test_why_it_failed.mjs")

    def test_a_canvas_emptied_after_it_was_drawn_has_no_kept_picture(self):
        run_node_test(self, "test_kept_drawing.mjs")

    def test_each_break_finds_its_line_in_the_viewer(self):
        viewer = HERE.parent.parent / "support" / "gated" / "three" / sabotage.VIEWER
        for name in self.BREAKS:
            with tempfile.TemporaryDirectory(prefix="plantoir-rendered-test-") as root:
                copy = Path(root) / "static" / "three" / sabotage.VIEWER
                copy.parent.mkdir(parents=True)
                shutil.copyfile(viewer, copy)
                sabotage.DOERS[name](Path(root))
                self.assertNotEqual(copy.read_text(encoding="utf-8"), viewer.read_text(encoding="utf-8"), name)


if __name__ == "__main__":
    unittest.main()
