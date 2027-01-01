#!/usr/bin/env python3
"""
What the website builder carries to make a PDF (#1254): the pins in
contracts/toolchain.json, the recipe, the licences and the program that
fetches them (scripts/typesetting_files.py) name the same things. Nothing is
downloaded here; verify.sh typesets a page inside the image with no network.

    python3 scripts/test_typesetting_files.py
"""
import contextlib
import io
import json
import struct
import sys
import tempfile
import unittest
from io import BytesIO
from pathlib import Path
from unittest import mock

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
        self.assertEqual(pin["filesCopyUrls"], list(carried.FILES_COPY_ADDRESSES))
        self.assertEqual(pins()["translationFonts"]["value"], carried.CJK_VERSION)
        rules = pins()["lineBreakRules"]
        self.assertEqual((rules["value"], rules["sha256"], rules["url"]),
                         (carried.ICU_VERSION, carried.ICU_SHA256, carried.ICU_ADDRESS))
        fonts = {}
        for name, (address, sha256) in carried.FONTS.items():
            fonts[name] = {"url": address, "sha256": sha256}
        self.assertEqual(pins()["translationFonts"]["files"], fonts)

    def test_the_recipe_pins_the_two_it_installs_itself(self):
        recipe = text_of("Dockerfile")
        self.assertIn(f"Pygments=={pins()['pygments']['value']} --hash=sha256:{pins()['pygments']['sha256']}", recipe)
        for name in ("pygments", "popplerUtils"):
            self.assertIn(pins()[name]["value"], pins()[name]["dockerfileContains"])
            self.assertIn(pins()[name]["dockerfileContains"], recipe, name)

    def test_the_recipe_runs_it_and_bakes_it(self):
        recipe = text_of("Dockerfile")
        self.assertIn("typesetting_files.py programs /opt/vendor/typesetting\n", recipe)
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            carried.main(["versions"])
        self.assertIn(f'typesetting_files.py versions)" = "{said.getvalue().strip()}"', recipe)
        self.assertIn("typesetting_files.py files /opt/vendor/typesetting /tmp/typesetting/warm", recipe)
        self.assertIn("\nCOPY scripts/typeset.py /opt/scripts/typeset.py\n", recipe)

    def test_every_licence_is_recorded(self):
        licences = text_of("THIRD_PARTY_LICENSES.md")
        for name, version in (
            ("**Tectonic** ", carried.TECTONIC_VERSION + " | **MIT and GNU GPL version 2 or later"), ("**ICU's", carried.ICU_VERSION),
            ("**Pygments**", pins()["pygments"]["value"]), ("**Poppler**", pins()["popplerUtils"]["value"]),
            ("**Noto Sans, and", "SIL Open Font License 1.1"),
        ):
            rows = []
            for line in licences.splitlines():
                if line.startswith("| " + name) and version in line:
                    rows.append(line)
            self.assertEqual(len(rows), 1, name)


class SecondAddressTests(unittest.TestCase):
    """Tectonic's server refused, or giving other files: the copy is asked.
    Tectonic itself is a stand-in, and nothing is downloaded."""

    COPY = "https://copy.example/files.tar.gz"

    def setUp(self):
        place = tempfile.TemporaryDirectory()
        self.addCleanup(place.cleanup)
        self.folder = Path(place.name) / "typesetting"
        original = Path(place.name) / "original"
        data = carried.data_folder(original)
        data.mkdir(parents=True)
        (data / "a.sty").write_bytes(b"A")
        (data / "b.tfm").write_bytes(b"BB")
        self.pin = carried.hash_of_files(data)
        self.archive = carried.packed_files(original)
        self.asked = []
        self.typeset_offline = []

    def refused(self, folder, pages):
        self.asked.append("Tectonic's server")
        raise carried.NotGiven("connection refused")

    def other_files(self, folder, pages):
        self.asked.append("Tectonic's server")
        carried.data_folder(folder).mkdir(parents=True)
        (carried.data_folder(folder) / "a.sty").write_bytes(b"CHANGED")

    def open_address(self, address, timeout):
        self.asked.append(address)
        return BytesIO(self.archive)

    def typeset_every(self, folder, pages, and_families, only_cached=False):
        self.typeset_offline.append(only_cached)

    def get(self, server, *copies: str) -> str:
        said = io.StringIO()
        with mock.patch.object(carried, "from_tectonics_server", server), \
                mock.patch.object(carried, "FILES_COPY_ADDRESSES", copies), \
                mock.patch.object(carried, "FILES_SHA256", self.pin), \
                mock.patch.object(carried.https_trust, "open_address", self.open_address), \
                mock.patch.object(carried, "typeset_every", self.typeset_every), \
                contextlib.redirect_stdout(said):
            try:
                carried.get_files(self.folder, Path("pages"))
            except SystemExit as stopped:
                return str(stopped)
        return "went on"

    def test_the_note_beside_the_copy_says_what_is_in_it(self):
        note = (ROOT / "support" / "typesetting" / "spare-copy.txt").read_text(encoding="utf-8")
        names = (ROOT / "support" / "typesetting" / "warm" / "files.txt").read_text(encoding="utf-8").split()
        self.assertIn(f"holds {len(names):,} files", note)
        for licence in ("The LaTeX Project Public License", "GNU GENERAL PUBLIC LICENSE", "GUST Font License", "SIL OPEN FONT LICENSE", "Bitstream Vera Fonts Copyright"):
            self.assertIn(licence, note)

    def test_github_is_asked_first_and_plantoir_app_last(self):
        """#1273, ruling 382: plantoir.app's bandwidth is limited."""
        self.assertTrue(carried.FILES_COPY_ADDRESSES[0].startswith(
            "https://github.com/russellgordon/plantoir/releases/download/mirror-typesetting-"))
        for address in carried.FILES_COPY_ADDRESSES[:-1]:
            self.assertFalse(address.startswith("https://plantoir.app/"), address)

    def test_with_the_first_refused_the_second_is_used(self):
        for server in (self.refused, self.other_files):
            self.asked = []
            self.assertEqual(self.get(server, self.COPY), "went on")
            self.assertEqual(self.asked, ["Tectonic's server", self.COPY])
            data = carried.data_folder(self.folder)
            self.assertEqual((data / "b.tfm").read_bytes(), b"BB")
            self.assertEqual(data.with_name(carried.BUNDLE_DIGEST + ".index").read_text(), "a.sty 0 1\nb.tfm 0 2\n")
        self.assertEqual(self.typeset_offline, [True, True], "the copy is used with no network")

    def test_with_the_second_refused_the_third_is_used(self):
        def second_refuses(address, timeout):
            self.asked.append(address)
            if address == "https://away.example/files.tar.gz":
                raise OSError("no answer")
            return BytesIO(self.archive)

        self.open_address = second_refuses
        self.assertEqual(self.get(self.refused, "https://away.example/files.tar.gz", self.COPY), "went on")
        self.assertEqual(self.asked, ["Tectonic's server", "https://away.example/files.tar.gz", self.COPY])

    def test_with_no_second_address_it_stops(self):
        self.assertEqual(self.get(self.refused), "No address gave the pinned typesetting files.")
        self.assertEqual(self.asked, ["Tectonic's server"])

    def test_a_copy_that_is_not_the_pinned_files_is_passed_over(self):
        whole = self.archive
        for archive, pin in ((b"a school's sign-in page", self.pin), (whole[:40], self.pin), (whole, "0" * 64)):
            self.archive, self.pin = archive, pin
            self.assertEqual(self.get(self.refused, self.COPY), "No address gave the pinned typesetting files.")

    def test_the_copy_is_the_same_bytes_every_time(self):
        carried.unpack_files(self.folder, self.archive)
        self.assertEqual(carried.packed_files(self.folder), self.archive)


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
