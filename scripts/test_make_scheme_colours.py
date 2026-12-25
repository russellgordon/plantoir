#!/usr/bin/env python3
"""
contracts/scheme-colours.json, which both apps read, says what a published
site wears (GitHub #1195).

    python3 scripts/test_make_scheme_colours.py
"""
import json
import sys
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import build_site  # noqa: E402
import make_scheme_colours  # noqa: E402

RUN_IT = "run python3 scripts/make_scheme_colours.py and commit what it writes"


def as_written():
    return json.loads(make_scheme_colours.SCHEMES_FILE.read_text(encoding="utf-8"))


class TheAppsColoursAreTheSites(unittest.TestCase):

    def setUp(self):
        self.contract = json.loads(make_scheme_colours.CONTRACT.read_text(encoding="utf-8"))

    def test_the_committed_file_is_what_the_generator_writes(self):
        # Line endings apart: a Windows checkout may have its own.
        committed = make_scheme_colours.CONTRACT.read_text(encoding="utf-8")
        self.assertTrue(committed == make_scheme_colours.contract_text(as_written()), RUN_IT)

    def test_every_look_is_what_the_build_gives_the_site(self):
        """Against what the build READS, not against the generator."""
        said = {}
        for look in self.contract["looks"]:
            said[(look["scheme"], look["look"])] = (look["written"], look["link"])
        self.assertEqual(len(said), len(self.contract["looks"]), "a look is there twice")
        built = build_site.load_colour_schemes()
        expected = {}
        for scheme in as_written():
            if scheme.get("listed", True):
                used = build_site.find_scheme_by_id(built, scheme["id"])
                for mode in ("lightMode", "darkMode"):
                    expected[(scheme["id"], mode)] = (scheme["colors"][mode]["secondary"],
                                                      used["colors"][mode]["secondary"])
        self.assertEqual(said, expected, RUN_IT)

    def test_an_unlisted_scheme_wears_what_the_one_it_names_wears(self):
        """The apps look it up there, so its two colours must be the same."""
        built = build_site.load_colour_schemes()
        for scheme in built:
            if scheme.get("listed", True) is False:
                named = build_site.find_scheme_by_id(built, scheme["sameAs"])
                self.assertEqual(scheme["colors"], named["colors"], scheme["name"])

    def test_11_light_looks_and_13_dark_ones_differ_from_the_scheme(self):
        """What the apps showed wrongly in light, so that a file with nothing
        changed in it cannot pass."""
        changed = {"lightMode": 0, "darkMode": 0}
        for look in self.contract["looks"]:
            changed[look["look"]] += look["written"] != look["link"]
        self.assertEqual(changed, {"lightMode": 11, "darkMode": 13})


if __name__ == "__main__":
    unittest.main()
