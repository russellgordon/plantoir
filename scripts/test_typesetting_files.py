#!/usr/bin/env python3
"""
What the website builder carries to make a PDF (#1254): the pins in
contracts/toolchain.json, the recipe, the licences and the program that
fetches them (scripts/typesetting_files.py) name the same things. Nothing is
downloaded here; verify.sh typesets a page inside the image with no network.

    python3 scripts/test_typesetting_files.py
"""
import json
import struct
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parent
ROOT = SCRIPTS.parent
sys.path.insert(0, str(SCRIPTS))
import typesetting_files as carried  # noqa: E402


def text_of(name: str) -> str:
    return (ROOT / name).read_text(encoding="utf-8")


def pins() -> dict:
    found = {}
    for pin in json.loads(text_of("contracts/toolchain.json"))["pins"]:
        found[pin["pin"]] = pin
    return found


class PinTests(unittest.TestCase):

    def test_the_program_fetches_what_the_contract_pins(self):
        pin = pins()["tectonic"]
        self.assertEqual(pin["value"], carried.TECTONIC_VERSION)
        self.assertEqual(pin["sha256"], carried.TECTONIC_SHA256)
        self.assertEqual(pin["bundleDigest"], carried.BUNDLE_DIGEST)
        self.assertEqual(pin["filesSha256"], carried.FILES_SHA256)
        rules = pins()["lineBreakRules"]
        self.assertEqual((rules["value"], rules["sha256"], rules["url"]),
                         (carried.ICU_VERSION, carried.ICU_SHA256, carried.ICU_ADDRESS))
        fonts = {}
        for name, (address, sha256) in carried.FONTS.items():
            fonts[name] = {"url": address, "sha256": sha256}
        self.assertEqual(pins()["translationFonts"]["files"], fonts)

    def test_the_recipe_pins_the_two_it_installs_itself(self):
        recipe = text_of("Dockerfile")
        for name in ("pygments", "popplerUtils"):
            self.assertIn(pins()[name]["value"], pins()[name]["dockerfileContains"])
            self.assertIn(pins()[name]["dockerfileContains"], recipe, name)

    def test_the_recipe_runs_it_and_bakes_it(self):
        recipe = text_of("Dockerfile")
        self.assertIn("typesetting_files.py programs /opt/vendor/typesetting\n", recipe)
        self.assertIn("typesetting_files.py files /opt/vendor/typesetting /tmp/typesetting/warm", recipe)
        self.assertIn("\nCOPY scripts/typeset.py /opt/scripts/typeset.py\n", recipe)

    def test_every_licence_is_recorded(self):
        licences = text_of("THIRD_PARTY_LICENSES.md")
        for name, version in (
            ("**Tectonic**", carried.TECTONIC_VERSION), ("**ICU's", carried.ICU_VERSION),
            ("**Pygments**", pins()["pygments"]["value"]), ("**Poppler**", pins()["popplerUtils"]["value"]),
            ("**Noto Sans, and", "SIL Open Font License 1.1"),
        ):
            rows = []
            for line in licences.splitlines():
                if line.startswith("| " + name) and version in line:
                    rows.append(line)
            self.assertEqual(len(rows), 1, name)


class FetchingTests(unittest.TestCase):

    def test_the_line_breaking_rules_are_taken_out_of_icus_package(self):
        names = [b"icudt71l/brkitr/line.brk", b"icudt71l/coll/root.res", b"icudt71l/brkitr/root.res"]
        contents = [b"LINE", b"NOT THIS", b"ROOT"]
        header = struct.pack("<H", 8) + b"\0" * 6
        table = 4 + 8 * len(names)
        name_bytes = b"".join(name + b"\0" for name in names)
        entries, name_at, content_at = b"", table, table + len(name_bytes)
        for name, content in zip(names, contents):
            entries += struct.pack("<II", name_at, content_at)
            name_at += len(name) + 1
            content_at += len(content)
        package = header + struct.pack("<I", len(names)) + entries + name_bytes + b"".join(contents)
        self.assertEqual(carried.files_in_icu_package(package, "brkitr"),
                         {"icudt71l/brkitr/line.brk": b"LINE", "icudt71l/brkitr/root.res": b"ROOT"})

    def test_what_tests_and_task_cards_use_is_carried(self):
        """Eleven of 95 real handouts stopped for want of these (the audit of
        2027-01-01), though every vocabulary set was typeset."""
        names = (ROOT / "support/typesetting/warm/files.txt").read_text(encoding="utf-8").split()
        for name in ("ragged2e.sty", "footmisc.sty", "pifont.sty", "upzd.fd", "uzdr.pfb", "ts1lmss.fd",
                     "DejaVuSansMono.ttf", "exam.cls"):
            self.assertIn(name, names)

    def test_whole_families_are_taken_and_nothing_else(self):
        index = "SVNREV 512 6\ncmsy7.pfb 1 2\ncmsy7.tfm 1 2\nrussianb.ldf 1 2\nec-lmr10.tfm 1 2\nfontawesome.sty 1 2\ncmsy7.pfb 9 2\n"
        names = carried.names_in_families(index)
        self.assertEqual(names, ["cmsy7.pfb", "cmsy7.tfm", "ec-lmr10.tfm", "russianb.ldf"])
        page = carried.page_that_opens(names)
        self.assertIn("\\openin\\carried=cmsy7.pfb\\relax", page)

    def test_a_changed_file_or_name_changes_the_one_hash(self):
        with tempfile.TemporaryDirectory() as folder:
            place = Path(folder)
            (place / "a.sty").write_bytes(b"one")
            first = carried.hash_of_files(place)
            self.assertEqual(first, carried.hash_of_files(place))
            (place / "a.sty").write_bytes(b"two")
            second = carried.hash_of_files(place)
            (place / "a.sty").rename(place / "b.sty")
            self.assertEqual(len({first, second, carried.hash_of_files(place)}), 3)

    def test_tectonic_is_given_only_what_is_carried(self):
        around = carried.surroundings(Path("/carried"))
        for name in ("TECTONIC_CACHE_DIR", "ICU_DATA", "FONTCONFIG_FILE"):
            self.assertTrue(around[name].replace("\\", "/").startswith("/carried/"), name)
        listed = carried.font_list(Path("/carried/fonts"), Path("/carried/font-cache"))
        self.assertEqual(listed.count("<dir>"), 1)


if __name__ == "__main__":
    unittest.main()
