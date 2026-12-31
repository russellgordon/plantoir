#!/usr/bin/env python3
"""
The rule check_fonts_on_the_site.py holds a built site to (#566): no page asks
another website for a font, a page of the course links the site's own, and a
page carried whole with somebody else's program (#487, #674) is not asked to.
Made-up sites in a temporary folder; no network, nothing built.
"""
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.dont_write_bytecode = True

import check_fonts_on_the_site as check  # noqa: E402

OWN = '<link rel="stylesheet" href="../static/fonts/fonts.css" spa-preserve/>'
SIMULATOR = HERE.parent / "support" / "circuits"


class FontsOnTheSiteTests(unittest.TestCase):

    def setUp(self) -> None:
        held = tempfile.TemporaryDirectory()
        self.addCleanup(held.cleanup)
        self.public = Path(held.name)
        self.put("Lessons/Day-1.html", f"<html><head>{OWN}</head><body></body></html>")

    def put(self, name: str, text: str) -> None:
        path = self.public.joinpath(*name.split("/"))
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def problems(self) -> list:
        return check.problems_with(self.public)[0]

    def test_a_course_page_links_the_sites_own_fonts(self) -> None:
        self.assertEqual(self.problems(), [])
        self.put("Lessons/Day-2.html", "<html><head></head><body></body></html>")
        self.assertEqual(self.problems(), ["Lessons/Day-2.html does not link the site's own fonts"])

    def test_a_page_that_only_sends_the_reader_on_need_not(self) -> None:
        self.put("old.html", '<html><head><meta http-equiv="refresh" content="0; url=new"></head></html>')
        self.assertEqual(self.problems(), [])

    def test_a_page_carried_whole_is_not_asked_to_link_them(self) -> None:
        self.put("static/phet/a-sim/index.html", "<html><head><title>A sim</title></head></html>")
        self.put("static/circuitjs/index.html", '<html><head><link rel="stylesheet" href="style.css"></head></html>')
        problems, _, carried = check.problems_with(self.public)
        self.assertEqual(problems, [])
        self.assertEqual(carried, ["static/circuitjs/index.html", "static/phet/a-sim/index.html"])

    def test_another_programs_page_is_a_fault_until_its_kind_is_decided(self) -> None:
        self.put("static/another/index.html", "<html><head></head></html>")
        self.assertEqual(self.problems(), ["static/another/index.html does not link the site's own fonts"])

    def test_no_page_of_either_kind_asks_another_website(self) -> None:
        asking = {
            "a stylesheet": '<link rel="stylesheet" href="https://fonts.example.org/css?family=A">',
            "a stylesheet, no scheme": '<link href="//fonts.example.org/css" rel="stylesheet">',
            "a connection made early": '<link rel="preconnect" href="https://fonts.gstatic.com">',
            "an import": '<style>@import url("https://fonts.example.org/a.css");</style>',
            "a typeface": "<style>@font-face{font-family:A;src:url(https://example.org/a)}</style>",
            "a script's typeface": '<script>new FontFace("A", "url(https://example.org/a)")</script>',
            "a font file": '<script>get("https://example.org/a.woff2")</script>',
        }
        for page, own in (("static/phet/a-sim/index.html", ""), ("static/circuitjs/licence.html", ""),
                          ("Lessons/Day-1.html", OWN)):
            for name, markup in asking.items():
                with self.subTest(page=page, asks=name):
                    self.put(page, f"<html><head>{own}{markup}</head></html>")
                    problems = self.problems()
                    self.assertTrue(problems)
                    for problem in problems:
                        self.assertIn(f"{page} asks another website for a font", problem)
            self.put(page, f"<html><head>{own}</head></html>")

    def test_a_carried_programs_own_files_are_read_too(self) -> None:
        self.put("static/circuitjs/index.html", "<html><head></head></html>")
        self.put("static/circuitjs/style.css", "@font-face { font-family: A; src: url('font/a.woff2') }")
        self.assertEqual(self.problems(), [])
        self.put("static/circuitjs/style.css", "@font-face { font-family: A; src: url('https://example.org/a') }")
        self.assertEqual(len(self.problems()), 1)
        self.assertIn("static/circuitjs/style.css asks another website", self.problems()[0])

    def test_an_address_only_named_is_not_asked_for(self) -> None:
        self.put("Lessons/Day-1.html", f'<html><head>{OWN}<link rel="canonical" href="https://example.org/a">'
                                       "</head><body>fonts.googleapis.com</body></html>")
        self.put("static/circuitjs/icons.css", "/* https://fontawesome.com */ .a { background: url(a.svg) }")
        self.assertEqual(self.problems(), [])

    def test_the_simulators_own_pages_as_plantoir_writes_them(self) -> None:
        if not SIMULATOR.is_dir():
            self.skipTest("support/circuits is not beside scripts here")
        for name in ("index.html", "licence.html", "start.js", "icons.css"):
            self.put("static/circuitjs/" + name, (SIMULATOR / name).read_text(encoding="utf-8"))
        self.assertEqual(self.problems(), [])

    def test_a_site_with_no_page_proves_nothing(self) -> None:
        (self.public / "Lessons" / "Day-1.html").unlink()
        self.assertEqual(len(self.problems()), 1)


if __name__ == "__main__":
    unittest.main()
