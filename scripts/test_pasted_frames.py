#!/usr/bin/env python3
"""
GeoGebra's and PhET's pasted frames (#1207, #1205): every
contracts/shared-rules.json -> pastedFrames case, that no built page is left
naming either host in a frame, that the teacher's file is untouched, and that
the sketch and simulation passes take the blocks from there. Nothing here
asks geogebra.org or phet.colorado.edu for anything.
"""

import io
import json
import os
import re
import shutil
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
os.environ["PLANTOIR_CONTRACTS_DIR"] = str(ROOT / "contracts")
sys.path.insert(0, str(ROOT / "scripts"))

import contracts
import geogebra
import kept_downloads
import markdown_code
import pasted_frames
import phet

RULES = contracts.section("shared-rules", "pastedFrames")
SKETCH = '<iframe src="https://www.geogebra.org/m/ju3f2kbg?embed" title="Slopes"></iframe>'
SIMULATION = '<iframe src="https://phet.colorado.edu/sims/html/ph-scale/latest/ph-scale_en.html"></iframe>'
OUTSIDE_FRAME = re.compile(r"<iframe[^>]*(?:geogebra\.org|phet\.colorado\.edu)", re.IGNORECASE)


def a_sketch() -> bytes:
    held = io.BytesIO()
    with zipfile.ZipFile(held, "w") as sketch:
        sketch.writestr("geogebra.xml", '<geogebra format="5.0" app="classic"><euclidianView>'
                                        '<size width="640" height="360"/></euclidianView></geogebra>')
    return held.getvalue()


class OneSketch:
    """Stands in for geogebra.org."""

    def __init__(self, answer=None):
        self.asked = []
        self.answer = answer

    def material(self, material_id):
        self.asked.append(material_id)
        return dict(self.answer or {"ok": True, "ggb": a_sketch(), "title": "Slopes", "author": "A. Teacher"})


class ContractCases(unittest.TestCase):
    def test_every_case(self):
        self.assertGreater(len(RULES["cases"]), 10)
        for case in RULES["cases"]:
            with self.subTest(case["name"]):
                changed, count = pasted_frames.without_pasted_frames(case["page"])
                if case["becomes"] is None:
                    self.assertEqual((changed, count), (case["page"], 0))
                    continue
                self.assertEqual(changed, case["becomes"])
                self.assertIsNone(OUTSIDE_FRAME.search(changed))
                # The site opens every block that took a frame's place.
                blocks = []
                for block in markdown_code.fenced_blocks_the_site_shows(changed):
                    if block["lang"] in RULES["providers"] and not block["nested"]:
                        blocks.append(block)
                self.assertEqual(len(blocks), count)

    def test_a_second_pass_changes_nothing(self):
        for case in RULES["cases"]:
            once, _ = pasted_frames.without_pasted_frames(case["page"])
            self.assertEqual(pasted_frames.without_pasted_frames(once), (once, 0))


class FrameTests(unittest.TestCase):
    def body(self, attributes):
        return pasted_frames.block_for(attributes)["body"]

    def test_a_title_may_hold_a_greater_than_sign(self):
        text, count = pasted_frames.without_pasted_frames(SKETCH.replace("Slopes", "When a > 2") + "\n")
        self.assertEqual(count, 1)
        self.assertIn("alt: When a > 2\n", text)
        self.assertNotIn("iframe", text)

    def test_the_address_written_other_ways(self):
        for src in ('src="//www.geogebra.org/m/ju3f2kbg"', "src=https://geogebra.org/m/ju3f2kbg",
                    "SRC='http://www.geogebra.org/m/ju3f2kbg'", 'width="1"\nsrc = "https://tube.geogebra.org/m/ju3f2kbg"'):
            self.assertEqual(self.body(" " + src), "material_id: ju3f2kbg", src)

    def test_the_html_after_it_does_not_become_code(self):
        text = f"<div>\n  <div>\n    {SKETCH}\n    </div>\n</div>\n\nAfter.\n"
        changed, _ = pasted_frames.without_pasted_frames(text)
        self.assertTrue(changed.endswith("```\n\n</div>\n</div>\n\nAfter.\n"), changed)

    def test_two_frames_on_lines_together(self):
        changed, count = pasted_frames.without_pasted_frames(f"{SKETCH}\n{SIMULATION}\n")
        self.assertEqual(count, 2)
        languages = []
        for block in markdown_code.fenced_blocks_the_site_shows(changed):
            languages.append(block["lang"])
        self.assertEqual(languages, ["geogebra", "phet"])

    def test_only_the_providers_own_hosts(self):
        for address in ("https://notgeogebra.org/m/ju3f2kbg", "https://geogebra.org.example.com/m/ju3f2kbg",
                        "https://example.com/?u=https://phet.colorado.edu/", "../Media/page.html", ""):
            self.assertIsNone(pasted_frames.block_for(f' src="{address}"'), address)

    def test_a_frame_named_in_the_pages_settings_is_left(self):
        text = f"---\ntitle: One\ndescription: '{SKETCH}'\n---\nWords.\n"
        self.assertEqual(pasted_frames.without_pasted_frames(text), (text, 0))

    def test_all_languages_is_not_a_language(self):
        self.assertEqual(self.body(' src="https://phet.colorado.edu/sims/html/ph-scale/latest/ph-scale_all.html"'),
                         "sim: ph-scale")


class PassTests(unittest.TestCase):
    def setUp(self):
        self.folder = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.folder)
        self.teacher = self.folder / "course" / "Slopes.md"
        self.content = self.folder / "output" / "content"
        self.teacher.parent.mkdir()
        self.content.mkdir(parents=True)

    def build(self, text, passes=geogebra):
        self.teacher.write_text(text, encoding="utf-8")
        shutil.copyfile(self.teacher, self.content / "Slopes.md")
        said = []
        pasted_frames.replace_in_the_builds_copy(self.content, printer=said.append)
        pages = passes.pages_students_see(self.content, lambda text: False, lambda page: page.stem,
                                            lambda page: self.teacher)
        return pages, said

    def prepare(self, pages, fetcher):
        vendor = self.folder / "vendor"
        (vendor / "geogebra").mkdir(parents=True, exist_ok=True)
        (vendor / "geogebra" / "deployggb.js").write_text("", encoding="utf-8")
        lines = []
        outcome = geogebra.prepare(pages, self.folder / "output", self.content, vendor_dir=vendor,
                                   printer=lines.append, cache_root=self.folder / "cache", fetcher=fetcher)
        return outcome, lines

    def test_the_sketch_is_shown_from_the_sites_own_copy(self):
        text = f"# Slopes\n\nDrag it.\n\n{SKETCH}\n"
        pages, said = self.build(text)
        self.assertEqual(len(said), 1)
        self.assertEqual(self.teacher.read_text(encoding="utf-8"), text)
        self.assertIsNone(OUTSIDE_FRAME.search((self.content / "Slopes.md").read_text(encoding="utf-8")))
        fetcher = OneSketch()
        outcome, _ = self.prepare(pages, fetcher)
        self.assertEqual((outcome["shown"], outcome["counts"], outcome["problems"]), (1, {"geogebra": 1}, []))
        manifest = json.loads((self.folder / "output" / "quartz" / geogebra.WORKSPACE / "manifest.json")
                              .read_text(encoding="utf-8"))
        entry = list(manifest["pages"]["Slopes.md"].values())[0]
        self.assertTrue(entry["source"]["storePath"].startswith("static/geogebra-sketches/"))
        self.assertEqual((entry["alt"], entry["attribution"]["author"]), ("Slopes", "A. Teacher"))
        self.assertTrue((self.folder / "output" / "quartz" / entry["source"]["storePath"]).is_file())
        # Kept: the next build asks geogebra.org nothing.
        self.prepare(self.build(text)[0], fetcher)
        self.assertEqual(fetcher.asked, ["ju3f2kbg"])

    def test_a_sketch_that_cannot_be_fetched_names_the_frames_own_line(self):
        pages, _ = self.build(f"# Slopes\n\nDrag it.\n\n{SKETCH}\n")
        outcome, lines = self.prepare(pages, OneSketch({"ok": False, "reason": "materialCouldNotBeFetched"}))
        self.assertEqual([(one["reason"], one["line"]) for one in outcome["problems"]],
                         [("materialCouldNotBeFetched", 5)])
        self.assertIn("geogebra block 1, line 5:", lines[-1])
        self.assertIsNone(OUTSIDE_FRAME.search(pages[0]["text"]))

    def test_a_simulation_not_kept_and_no_internet_stops_the_build(self):
        class Down:
            def metadata(self, sim):
                raise kept_downloads.DownloadFailed("offline", "down")
        pages, _ = self.build(f"{SIMULATION}\n", phet)
        outcome = phet.prepare(pages, self.folder / "output", self.folder / "kept", site=Down(), printer=lambda line: None)
        self.assertEqual(outcome["stop"]["missing"], [{"item": "ph-scale", "page": "Slopes"}])
        self.assertEqual(outcome["notes"], [])

    def test_a_simulation_phet_does_not_have_names_the_frames_own_line(self):
        class NoSuch:
            def metadata(self, sim):
                return None

            def all_names(self):
                return []
        pages, _ = self.build(f"Words.\n\n{SIMULATION}\n", phet)
        outcome = phet.prepare(pages, self.folder / "output", self.folder / "kept", site=NoSuch(), printer=lambda line: None)
        self.assertEqual([(one["reason"], one["line"]) for one in outcome["problems"]], [("simulationNotFound", 3)])


class WiringTests(unittest.TestCase):
    def test_the_build_replaces_them_before_any_pass_reads_the_blocks(self):
        text = (ROOT / "scripts" / "build_site.py").read_text(encoding="utf-8")
        at = text.index("    pasted_frames.replace_in_the_builds_copy(content_root, skip=_is_media_name)")
        for later in ("    figures_here = _prepare_figures(", "    geogebra_here = _prepare_geogebra(",
                      "    phet_here = _prepare_phet("):
            self.assertLess(at, text.index(later))

    def test_the_rendered_checks_embeds_page_holds_neither(self):
        page = (ROOT / "browser-checks" / "fixtures" / "rendered" / "Embeds.md").read_text(encoding="utf-8")
        self.assertIsNone(OUTSIDE_FRAME.search(page))
        rows = json.loads((ROOT / "browser-checks" / "rendered_rows.json").read_text(encoding="utf-8"))["rows"]
        allowed = [row["allowedFrames"] for row in rows if row["name"] == "embeds"][0]
        for address in allowed:
            self.assertIsNone(pasted_frames.provider_of(f"https://{address}/"), address)


if __name__ == "__main__":
    unittest.main()
