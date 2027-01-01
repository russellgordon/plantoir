#!/usr/bin/env python3
"""
Circuits students can try, from a page's fences (#487), against the CONTRACT.

The cases are not retyped here. They are deserialised from
`contracts/shared-rules.json` -> `circuitFences` (fences, keys, settings,
files, address, siteCarries, drawingPage, words.problems) and
`siteHealth.checks` (circuitsNotReady).

The simulator is never needed: a stand-in for its folder is made here, with a
`parts.json` naming a few parts. The real one is checked in the image by
verify.sh, and what the SITE does with the manifest in a browser
(browser-checks/rendered_features.mjs). The drawing page's own server half is
run in Node when Node is here. Stdlib only, so Windows' PythonToolchainTests
runs it too. Run with:

    python3 scripts/test_circuits.py
"""
import contextlib
import io
import json
import re
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

import circuits
import contracts
import page_features
import section_problems
import site_health
import toolchain_paths

REPO = Path(__file__).resolve().parent.parent
GOOD = '<cir f="1">\n<r x="1 2 3 4" r="100"/>\n<c x="1 2 3 4"/>\n</cir>\n'
PNG = b"\x89PNG\r\n\x1a\nstand-in"
FENCE = "```circuit\nfile: RC charging.txt\nalt: A capacitor charges through a resistor.\n```\n"


def use_the_repository_contract():
    if (REPO / "contracts").is_dir():
        toolchain_paths.CONTRACTS_DIR = REPO / "contracts"
    contracts.reset_cache()


def setUpModule():
    use_the_repository_contract()


def rules(*keys):
    return contracts.section("shared-rules", "circuitFences", *keys)


PARTS = {"tags": {"r", "w", "c", "adj", "o"}, "lines": {"$", "r", "w", "c", "209", "38", "o"}, "bytesToOpen": 359542}


class Scratch(unittest.TestCase):
    def setUp(self):
        use_the_repository_contract()
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-circuits-"))
        self.addCleanup(shutil.rmtree, self.root, True)
        self.content = self.root / "content"
        self.output = self.root / "output"
        self.vendor = self.root / "vendor"
        (self.content / "Unit 2").mkdir(parents=True)
        (self.content / "Media").mkdir()
        engine = self.vendor / circuits.ENGINE
        engine.mkdir(parents=True)
        (engine / "circuitjs.js").write_text("simulator\n", encoding="utf-8")
        (engine / "index.html").write_text("<html></html>\n", encoding="utf-8")
        (engine / "parts.json").write_text(json.dumps(
            {"tags": sorted(PARTS["tags"]), "lines": sorted(PARTS["lines"]), "bytesToOpen": 359542}),
            encoding="utf-8")
        self.said = []

    def page(self, text, path="Unit 2/Capacitors.md", source=None):
        return {"place": path[:-3], "path": path, "text": text, "source": text if source is None else source}

    def prepare(self, *pages):
        return circuits.prepare(list(pages), self.output, self.content, vendor_dir=self.vendor,
                                printer=self.said.append)

    def manifest(self):
        path = self.output / "quartz" / circuits.WORKSPACE / "manifest.json"
        return json.loads(path.read_text(encoding="utf-8")) if path.is_file() else None

    def site_files(self):
        folder = self.output / "quartz" / "static" / circuits.SITE_FOLDER
        return sorted(path.name for path in folder.iterdir()) if folder.is_dir() else []


class FenceTests(unittest.TestCase):
    def test_every_fences_case(self):
        for case in rules("fences", "cases"):
            with self.subTest(case["name"]):
                found = [{"block": item["block"], "line": item["line"]}
                         for item in circuits.circuits_on_page(case["page"])]
                self.assertEqual(found, case["found"])

    def test_every_key_case(self):
        for case in rules("keys", "cases"):
            with self.subTest(case["name"]):
                found = circuits.circuits_on_page(case["page"])
                self.assertEqual([item["key"] for item in found], [case["key"]])

    def test_every_settings_case(self):
        for case in rules("settings", "cases"):
            with self.subTest(case["name"]):
                read = circuits.read_fence(case["body"])
                for part in ("settings", "problems", "notes"):
                    self.assertEqual(read[part], case[part], part)

    def test_every_address_case(self):
        for case in rules("address", "cases"):
            with self.subTest(case["query"]):
                self.assertEqual(circuits.address_query(case["settings"], case["sliders"]), case["query"])

    def test_every_file_case(self):
        for case in rules("files", "cases"):
            with self.subTest(case["name"]):
                found = circuits.circuit_problem(case["text"], PARTS)
                self.assertEqual(found["reason"], case["reason"])
                if "value" in case:
                    self.assertEqual(found["value"], case["value"])
                if "sliders" in case:
                    self.assertEqual(found["sliders"], case["sliders"])


class WordTests(unittest.TestCase):
    def test_every_problem_case_has_its_parts(self):
        said = circuits.words()
        for case in rules("words", "problems", "cases"):
            with self.subTest(case["name"]):
                parts = circuits.problem_parts(case["problem"], said)
                for part in ("row", "title", "place", "paragraphs"):
                    self.assertEqual(parts[part], case[part], part)
                self.assertEqual(circuits.reason_sentence(case["problem"], said), case["oneCell"])

    def test_every_reason_the_build_can_give_has_ruling_306s_parts(self):
        """A short name with no page in it, a title, and what to do; every
        part a whole sentence but the name, and the cause left out rather
        than empty."""
        source = Path(circuits.__file__).read_text(encoding="utf-8")
        given = set(re.findall(r'"reason": "([A-Za-z]+)"', source))
        reasons = rules("words", "problems", "reasons")
        notes = rules("words", "notes")
        self.assertEqual(given - set(notes), set(reasons))
        self.assertEqual(given & set(notes), set(notes))
        for reason, about in reasons.items():
            with self.subTest(reason):
                self.assertLessEqual(len(about["name"].split()), 4)
                self.assertNotIn("{", about["name"])
                self.assertNotIn("{page}", json.dumps(about))
                self.assertEqual(set(about) - {"cause"}, {"name", "title", "fix"})
                for part in ("title", "cause", "fix"):
                    if part in about:
                        self.assertRegex(about[part], r"[.”]$")

    def test_every_site_health_case(self):
        table = {}
        for entry in contracts.section("shared-rules", "siteHealth", "checks"):
            table[entry["name"]] = entry
        for case in table["circuitsNotReady"]["cases"]:
            with self.subTest(case["name"]):
                made = site_health.circuit_finding({"circuit_problems": case["circuits"]}, case["course"],
                                                   case["section"], table)
                self.assertEqual(made.sentence, case["sentence"])
                self.assertEqual(made.detail, case["detail"])

    def test_the_finding_says_what_students_see_and_gives_each_fault_a_line(self):
        """Ruling 340, 4a, as page forty-seven draws it; a console says the
        same lines, each indented."""
        table = {entry["name"]: entry for entry in contracts.section("shared-rules", "siteHealth", "checks")}
        case = table["circuitsNotReady"]["cases"][1]
        made = site_health.circuit_finding({"circuit_problems": case["circuits"]}, "SNC2D", 2, table)
        self.assertEqual(made.sentence, "2 problems with circuits in SNC2D Section 2 need fixing.")
        paragraphs = [
            "Until a circuit can be shown, students see its block’s lines as you wrote them.",
            "“Unit 2/Capacitors”, circuit 1, line 12: “RC charging.txt” could not be found. It isn’t beside the "
            "page, in the course folder or in Media. It may have been renamed or moved. Put it in Media, or correct "
            "its name on the page.",
            "“Unit 2/Lamps”, circuit 2: This block doesn’t say which circuit to show. Add a line that names the "
            "file, such as “file: RC charging.txt”."]
        self.assertEqual(made.detail.split("\n\n"), paragraphs)
        said = []
        site_health.announce([made], printer=said.append)
        self.assertEqual(said[2:5], ["   " + paragraph for paragraph in paragraphs])

    def test_when_every_fault_is_about_a_picture_nothing_is_said_of_the_blocks_lines(self):
        """Ruling 349.4 (page forty-nine, 4a): students have those circuits.
        One circuit that cannot be shown brings the sentence back, even when
        it is past the last one named."""
        table = {entry["name"]: entry for entry in contracts.section("shared-rules", "siteHealth", "checks")}
        untrue = "Until a circuit can be shown, students see its block’s lines as you wrote them."

        def detail(reasons, **named):
            problems = []
            for at, reason in enumerate(reasons, start=1):
                problems.append({"page": "Unit 2/Capacitors", "block": at, "line": at, "reason": reason,
                                 "file": "RC charging.png"})
            return site_health.circuit_finding({"circuit_problems": problems}, "SNC2D", 1, table, **named).detail

        for reasons in (["pictureNotFound"], ["notAPicture"], ["pictureNotFound", "notAPicture"],
                        ["pictureNotFound"] * 11):
            with self.subTest(reasons):
                self.assertNotIn(untrue, detail(reasons))
                self.assertTrue(detail(reasons).startswith("“Unit 2/Capacitors”, circuit 1, line 1: "))
        for reasons in (["fileNotFound"], ["pictureNotFound", "fileNotFound"],
                        ["pictureNotFound"] * 11 + ["fileNotFound"]):
            with self.subTest(reasons):
                self.assertTrue(detail(reasons).startswith(untrue + "\n\n"))
        self.assertTrue(detail(["pictureNotFound", "fileNotFound"], most=1).startswith(untrue + "\n\n"))

    def test_the_faults_that_leave_the_circuit_are_the_ones_that_say_so(self):
        still_shows = set()
        for reason, about in rules("words", "problems", "reasons").items():
            if "The circuit shows without it." in about.get("cause", ""):
                still_shows.add(reason)
        table = {entry["name"]: entry for entry in contracts.section("shared-rules", "siteHealth", "checks")}
        self.assertEqual(set(table["circuitsNotReady"]["circuitStillShows"]), still_shows)

    def test_the_three_phrases_he_kept(self):
        """Ruling 340, 3a: no change."""
        site = rules("words", "site")
        self.assertEqual(site["loading"], "Opening the circuit…")
        self.assertEqual(site["couldNotLoad"], "This circuit couldn’t be opened. Check the connection, then try again.")
        self.assertEqual(site["untitled"], "A circuit to try.")

    def test_the_kind_is_a_section_problem_kind(self):
        kinds = section_problems.kinds()
        self.assertEqual(kinds["circuitsNotReady"]["label"], "Circuit")
        self.assertEqual(kinds["circuitsNotReady"]["facts"], "circuit_problems")
        self.assertIn("circuitsNotReady", section_problems._MAKERS)
        for listed in (contracts.section("shared-rules", "siteHealth", "repair", "neverOffered", "checks"),
                       contracts.section("shared-rules", "sectionProblems", "rowState", "clearsAcrossSections")):
            self.assertIn("circuitsNotReady", listed)


class PrepareTests(Scratch):
    def test_the_site_gets_the_circuit_and_its_picture(self):
        (self.content / "Media" / "RC charging.txt").write_text(GOOD, encoding="utf-8")
        (self.content / "Unit 2" / "RC charging.png").write_bytes(PNG)
        text = ("```circuit\nfile: RC charging.txt\nalt: A capacitor charges through a resistor.\n"
                "picture: RC charging.png\neditable: false\ncurrent: electron\n```\n")
        outcome = self.prepare(self.page(text))
        self.assertEqual(outcome["counts"], {"circuitjs": 1})
        self.assertEqual((outcome["problems"], outcome["notes"]), ([], []))
        manifest = self.manifest()
        entry = list(manifest["pages"]["Unit 2/Capacitors.md"].values())[0]
        self.assertEqual(entry["alt"], "A capacitor charges through a resistor.")
        self.assertEqual(entry["query"], "whiteBackground=true&running=true&conventionalCurrent=false"
                                         "&editable=false&hideMenu=true&hideSidebar=true")
        static = self.output / "quartz"
        self.assertEqual((static / entry["circuit"]).read_text(encoding="utf-8"), GOOD)
        self.assertEqual((static / entry["picture"]).read_bytes(), PNG)
        self.assertEqual(len(self.site_files()), 2)
        self.assertEqual(manifest["size"], "about 0.4 MB")
        self.assertEqual(manifest["licencePage"], "static/circuitjs/licence.html")

    def test_no_name_a_teacher_gave_a_file_is_on_the_site(self):
        (self.content / "Unit 2" / "Test 3 answer.txt").write_text(GOOD, encoding="utf-8")
        self.prepare(self.page("```circuit\nfile: Test 3 answer.txt\nalt: Try it.\n```\n"))
        self.assertEqual(len(self.site_files()), 1)
        self.assertNotIn("answer", json.dumps(self.manifest()) + "".join(self.site_files()))

    def test_every_site_carries_case(self):
        (self.content / "Media" / "RC charging.txt").write_text(GOOD, encoding="utf-8")
        for case in rules("siteCarries", "cases"):
            with self.subTest(case["name"]):
                pages = [self.page(page["text"], path=f"Page {index}.md")
                         for index, page in enumerate(case["pages"]) if page["visible"]]
                outcome = self.prepare(*pages)
                self.assertEqual(outcome["counts"], {"circuitjs": case["circuitjs"]})
                page_features.install_gated_assets(self.output, outcome["counts"], vendor_dir=self.vendor,
                                                   printer=self.said.append, support_dir=self.root)
                static = self.output / "quartz" / "static"
                self.assertEqual((static / "circuitjs").is_dir(), case["circuitjs"] > 0)
                self.assertEqual((static / circuits.SITE_FOLDER).is_dir(), case["circuitjs"] > 0)
                self.assertEqual(self.manifest() is not None, case["circuitjs"] > 0)

    def test_a_block_that_cannot_be_shown_is_a_problem_with_its_place(self):
        source = "---\ntitle: Capacitors\n---\n\nTry it.\n\n" + FENCE
        outcome = self.prepare(self.page("Try it.\n\n" + FENCE, source=source))
        self.assertIsNone(self.manifest())
        self.assertEqual(self.site_files(), [])
        problem = outcome["problems"][0]
        self.assertEqual((problem["page"], problem["block"], problem["line"], problem["reason"], problem["file"]),
                         ("Unit 2/Capacitors", 1, 8, "fileNotFound", "RC charging.txt"))
        self.assertIn("plantoir: error: Unit 2/Capacitors.md: circuit block 1, line 8: “RC charging.txt” "
                      "could not be found.", self.said[-1])

    def test_a_file_the_simulator_cannot_show_is_not_put_on_the_site(self):
        beside = self.content / "Unit 2" / "RC charging.txt"
        for data, reason in ((b"\xff\xfe\x00", "notACircuit"), (b"Notes.", "notACircuit"),
                             (GOOD.replace("<r ", "<Zapper ").encode("utf-8"), "partNotKnown"),
                             (b"$ 1\n" + b"r 1 2 3 4\n" * 130000, "fileTooLarge")):
            with self.subTest(reason):
                beside.write_bytes(data)
                outcome = self.prepare(self.page(FENCE))
                self.assertEqual([problem["reason"] for problem in outcome["problems"]], [reason])
                self.assertEqual(outcome["counts"], {"circuitjs": 0})
                self.assertNotIn("{", circuits.reason_sentence(outcome["problems"][0], circuits.words()))
                self.assertEqual(self.site_files(), [])

    def test_a_picture_that_cannot_be_used_is_a_problem_and_the_circuit_still_shows(self):
        (self.content / "Unit 2" / "RC charging.txt").write_text(GOOD, encoding="utf-8")
        for name, reason in (("Gone.png", "pictureNotFound"), ("RC charging.txt", "notAPicture")):
            with self.subTest(reason):
                outcome = self.prepare(self.page(f"```circuit\nfile: RC charging.txt\nalt: Try it.\npicture: {name}\n```\n"))
                self.assertEqual([(problem["reason"], problem["line"]) for problem in outcome["problems"]],
                                 [(reason, 4)])
                self.assertEqual(outcome["counts"], {"circuitjs": 1})
                self.assertIsNone(list(self.manifest()["pages"]["Unit 2/Capacitors.md"].values())[0]["picture"])

    def test_without_the_simulator_no_page_promises_a_circuit(self):
        (self.content / "Unit 2" / "RC charging.txt").write_text(GOOD, encoding="utf-8")
        shutil.rmtree(self.vendor / circuits.ENGINE)
        outcome = self.prepare(self.page(FENCE))
        self.assertEqual([problem["reason"] for problem in outcome["problems"]], ["engineMissing"])
        self.assertIsNone(self.manifest())

    def test_a_circuit_no_page_shows_leaves_the_site(self):
        beside = self.content / "Unit 2" / "RC charging.txt"
        beside.write_text(GOOD, encoding="utf-8")
        self.prepare(self.page(FENCE))
        first = self.site_files()
        beside.write_text(GOOD.replace("100", "200"), encoding="utf-8")
        self.prepare(self.page(FENCE))
        self.assertEqual(len(self.site_files()), 1)
        self.assertNotEqual(self.site_files(), first)
        self.prepare(self.page("Just words."))
        self.assertEqual((self.site_files(), self.manifest()), ([], None))


class DrawingPageTests(Scratch):
    """Ruling 305.2: the page a teacher draws on is in the preview and NEVER
    in a deployed site."""

    MODULE = REPO / "support" / "quartz" / "cli" / "plantoirDrawing.mjs"

    def test_nothing_of_the_drawing_page_is_ever_written_to_the_site(self):
        """What the build writes for a page WITH a circuit, which is when the
        site carries a simulator at all: nothing at the drawing page's
        address, and the copy it does carry shows a circuit only inside a
        course page."""
        (self.content / "Unit 2" / "RC charging.txt").write_text(GOOD, encoding="utf-8")
        outcome = self.prepare(self.page(FENCE))
        page_features.install_gated_assets(self.output, outcome["counts"], vendor_dir=self.vendor,
                                           printer=self.said.append, support_dir=self.root)
        address = rules("drawingPage", "address").strip("/")
        written = [path.relative_to(self.output).as_posix() for path in self.output.rglob("*")]
        self.assertIn("quartz/static/circuitjs/index.html", written)
        for path in written:
            self.assertNotIn(address.split("/")[-1], path)
        # Only the module that answers the address, and what wires it into the
        # preview's server, know the address or the module at all.
        knows = []
        for folder in ("scripts", "support/quartz"):
            for path in sorted((REPO / folder).rglob("*")):
                if path.suffix not in (".py", ".ts", ".tsx", ".mjs", ".js") or path.name.startswith("test_"):
                    continue
                text = path.read_text(encoding="utf-8")
                if address in text or "plantoirDrawing" in text:
                    knows.append(path.relative_to(REPO).as_posix())
        self.assertEqual(knows, ["scripts/build_site.py", "support/quartz/cli/plantoirDrawing.mjs"])

    def test_the_websites_copy_opened_by_itself_shows_no_simulator(self):
        start = (REPO / "support" / "circuits" / "start.js").read_text(encoding="utf-8")
        self.assertRegex(start, r'if \(!frame \|\| typeof frame\.plantoirCircuit !== "string"\) \{\s*'
                                r'window\.location\.replace\("licence\.html"\)\s*return')

    def test_the_previews_server_asks_for_it_before_the_sites_files(self):
        import build_site
        before = ("  if (argv.serve) {\n    const server = http.createServer(async (req, res) => {\n"
                  "      // strip baseDir prefix\n      req.url = req.url?.slice(argv.baseDir.length)\n\n"
                  "      const serve = async () => {}\n    })\n  }\n")
        handlers = self.root / "handlers.js"
        handlers.write_text(before, encoding="utf-8")
        build_site._wire_drawing_serve(handlers)
        build_site._wire_drawing_serve(handlers)
        after = handlers.read_text(encoding="utf-8")
        self.assertEqual(after.count(build_site.DRAWING_SERVE_MARKER), 1)
        self.assertLess(after.index("baseDir.length"), after.index("answerDrawing"))
        self.assertLess(after.index("answerDrawing"), after.index("const serve ="))
        # Answered once: the server goes no further with it.
        self.assertIn('if (drawing.answerDrawing(req.url ?? "/", res)) return', after)
        # Inside `if (argv.serve)`: a deploy's build has no server to answer it.
        self.assertLess(after.index("argv.serve"), after.index("answerDrawing"))

    def test_a_file_of_nothing_but_unknown_parts_is_given_up_on_at_the_third(self):
        """Two hundred thousand of them held the build for a minute."""
        looked = []

        class Known(dict):
            def __contains__(self, part):
                looked.append(part)
                return False

        parts = {"tags": Known(), "lines": Known()}
        old = "$ 1 0.000005 10.2 50 5 50\n" + "".join(f"{number} 1 2 3 4\n" for number in range(1000, 3000))
        new = "<cir>" + "".join(f"<P{number}/>" for number in range(2000)) + "</cir>"
        for text, first in ((old, "$, 1000, 1001"), (new, "P0, P1, P2")):
            looked.clear()
            self.assertEqual(circuits.circuit_problem(text, parts), {"reason": "partNotKnown", "value": first})
            self.assertEqual(len(looked), circuits.NAMED_PARTS)

    def test_the_preview_is_wired_for_the_drawing_page_on_every_build(self):
        import build_site
        handlers = self.output / "quartz" / "cli" / "handlers.js"
        handlers.parent.mkdir(parents=True)
        handlers.write_text("      // strip baseDir prefix\n      req.url = req.url?.slice(argv.baseDir.length)\n",
                            encoding="utf-8")
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.wire_quartz_additions(self.output)
        self.assertIn("answerDrawing", handlers.read_text(encoding="utf-8"))

    @unittest.skipIf(shutil.which("node") is None, "Node is not on this computer: the drawing page's server half")
    def test_every_drawing_page_case_in_node(self):
        (self.root / "secret.txt").write_text("secret", encoding="utf-8")
        script = self.root / "ask.mjs"
        script.write_text(
            "import { pathToFileURL } from 'url'\n"
            "const drawing = await import(pathToFileURL(process.argv[2]).href)\n"
            "const cases = JSON.parse(process.argv[3])\n"
            "const answer = (address, folder) => { const res = { writeHead(s, h) { this.status = s; this.headers = h },"
            " end(d) { this.body = String(d ?? '') } };"
            " const taken = drawing.answerDrawing(address, res, folder); return { taken, ...res } }\n"
            "console.log(JSON.stringify({ address: drawing.DRAWING_ADDRESS, opens: drawing.DRAWING_OPENS, missing: drawing.MISSING,"
            " files: cases.map((c) => drawing.drawingFile(c.address)),"
            " slash: answer('/plantoir/draw-a-circuit/', process.argv[4]),"
            " page: answer('/plantoir/draw-a-circuit/' + drawing.DRAWING_OPENS, process.argv[4]),"
            " bare: answer('/plantoir/draw-a-circuit', process.argv[4]),"
            " start: answer('/plantoir/draw-a-circuit/start.js', process.argv[4]),"
            " none: answer('/plantoir/draw-a-circuit/' + drawing.DRAWING_OPENS, process.argv[4] + '-gone'),"
            " other: answer('/Unit-2/Capacitors', process.argv[4]) }))\n", encoding="utf-8")
        said = subprocess.run(
            ["node", str(script), str(self.MODULE), json.dumps(rules("drawingPage", "cases")),
             str(self.vendor / circuits.ENGINE)], capture_output=True, text=True, encoding="utf-8")
        self.assertEqual(said.returncode, 0, said.stderr)
        answered = json.loads(said.stdout)
        self.assertEqual(answered["address"], rules("drawingPage", "address"))
        self.assertEqual(answered["missing"], rules("drawingPage", "missing"))
        self.assertEqual(answered["files"], [case["file"] for case in rules("drawingPage", "cases")])
        self.assertEqual((answered["page"]["status"], answered["page"]["body"]), (200, "<html></html>\n"))
        self.assertEqual(answered["opens"], rules("drawingPage", "opens"))
        for way in ("bare", "slash"):
            self.assertEqual((answered[way]["status"], answered[way]["headers"]["Location"]),
                             (302, rules("drawingPage", "address") + rules("drawingPage", "opens")))
        # Without this the simulator would go to its licence page.
        self.assertEqual((answered["start"]["status"], answered["start"]["body"]), (200, ""))
        self.assertEqual((answered["none"]["status"], answered["none"]["body"]),
                         (404, rules("drawingPage", "missing")))
        self.assertFalse(answered["other"]["taken"])


class NothingFromAnotherWebsiteTests(unittest.TestCase):
    """Ruling 289, for the files written here. The simulator's own are held to
    it by circuit_engine.py, in the image."""

    def test_no_file_of_ours_loads_anything_from_another_website(self):
        for path in (REPO / "support" / "circuits").iterdir():
            if path.suffix not in (".html", ".js", ".css"):
                continue
            text = path.read_text(encoding="utf-8")
            self.assertEqual(re.findall(r'(?:src|srcset)\s*=\s*["\'](?:https?:)?//', text), [], path.name)
            self.assertEqual(re.findall(r'<link[^>]*href\s*=\s*["\'](?:https?:)?//', text), [], path.name)
            self.assertEqual(re.findall(r'url\(\s*["\']?(?:https?:)?//', text), [], path.name)
        loader = (REPO / "support/quartz/components/scripts/circuits.inline.ts").read_text(encoding="utf-8")
        self.assertNotIn("http", loader)

    def test_a_preview_and_a_published_site_let_the_same_frames_open_beside_live_input(self):
        """The preview's own list is the contract's, the simulator among them."""
        listed = contracts.section("shared-rules", "codeRunnerBlocks", "isolation", "engineFolders")
        listed = listed.get("folders", listed) if isinstance(listed, dict) else listed
        preview = (REPO / "support/quartz/cli/plantoirIsolation.mjs").read_text(encoding="utf-8")
        folders = re.findall(r'"([^"]+)"', re.search(r"ENGINE_FOLDERS = \[(.*?)\]", preview, re.S).group(1))
        self.assertIn("static/circuitjs", folders)
        self.assertEqual(sorted(folders), sorted(listed))


if __name__ == "__main__":
    unittest.main()
