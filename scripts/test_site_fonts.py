"""
A class website serves its own fonts (#566): scripts/site_fonts.py, the files
in support/webfonts/, and Head.tsx, against contracts/shared-rules.json ->
siteFonts. Asks the network for nothing: Google is played by a function.
"""

import contextlib
import hashlib
import io
import json
import os
import re
import shutil
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))

REPOSITORY = Path(__file__).resolve().parents[1]
# Outside the container the contracts are the repository's own.
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY / "contracts"))

import build_site  # noqa: E402
import contracts  # noqa: E402
import setup_course  # noqa: E402
import site_fonts  # noqa: E402

SUPPORT = REPOSITORY / "support"
WEBFONTS = SUPPORT / "webfonts"
GOOGLE = re.compile(r"fonts\.(?:googleapis|gstatic)\.com")


LICENCE = b"Copyright 2014 The Authors\r\nSIL OPEN FONT LICENSE Version 1.1\r\n"


def face(contents: bytes) -> bytes:
    """A made-up font file: as long as its own header says."""
    return b"wOF2" + b"true" + (12 + len(contents)).to_bytes(4, "big") + contents


class PretendGoogle:
    """Answers like Google, and like its collection on GitHub, for the fonts
    it knows, and counts what is asked."""

    def __init__(self, known=(), reachable=True, licence_file="ofl/dmsans/OFL.txt", licence=LICENCE):
        self.known = known
        self.reachable = reachable
        self.licence_file = licence_file
        self.licence = licence
        self.asked = []

    def __call__(self, address):
        self.asked.append(address)
        if not self.reachable:
            raise site_fonts.NotReachable("no network")
        if address.startswith(site_fonts.STYLESHEET_ADDRESS):
            family = re.search(r"family=([^:&]+)", address).group(1).replace("%20", " ")
            if family not in self.known:
                raise site_fonts.NoSuchFont(address)
            sheet = ""
            for weight in (400, 700):
                sheet += (f"/* latin */\n@font-face {{\n  font-family: '{family}';\n  font-weight: {weight};\n"
                          f"  font-display: swap;\n  src: url(https://fonts.gstatic.com/s/x/{weight}.woff2) "
                          "format('woff2');\n  unicode-range: U+0000-00FF;\n}\n")
            return sheet.encode("utf-8")
        if address.startswith("https://raw.githubusercontent.com/"):
            if self.licence_file is None or not address.endswith("/google/fonts/main/" + self.licence_file):
                raise site_fonts.NoSuchFont(address)
            return self.licence
        return face(address.encode("utf-8"))


class SiteFontsTests(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp())
        self.site = self.folder / "site"
        self.cache = self.folder / "builds" / ".font-cache"
        self.fonts = self.site / "quartz" / "static" / "fonts"
        self.said = []

    def tearDown(self):
        shutil.rmtree(self.folder)

    def install(self, header, body, code, google=None):
        return site_fonts.install(
            self.site, {"header": header, "body": body, "code": code}, self.cache,
            support_dir=SUPPORT, ask_for=google or PretendGoogle(reachable=False), printer=self.said.append)

    def sheet(self):
        return (self.fonts / "fonts.css").read_text(encoding="utf-8")

    def assert_whole(self):
        """Every address is a file of the site's own, and no file is spare."""
        named = set(re.findall(r"url\(([^)]+)\)", self.sheet()))
        for address in named:
            self.assertRegex(address, r"^[a-z0-9-]+/[0-9a-f]{20}\.woff2$")
            self.assertTrue((self.fonts / address).is_file(), address)
        there = set()
        for path in self.fonts.rglob("*.woff2"):
            there.add(path.relative_to(self.fonts).as_posix())
        self.assertEqual(there, named)

    # ---- the contract

    def test_the_contracts_cases(self):
        for case in site_fonts.rules("cases"):
            with self.subTest(case["name"]):
                google = PretendGoogle(known=["DM Sans"])
                carried = site_fonts.install(self.site, case["typography"], self.cache, support_dir=SUPPORT,
                                             ask_for=google, printer=self.said.append)
                self.assertEqual(sorted(carried), sorted(case["carries"]))
                families = []
                for address in google.asked:
                    if address.startswith(site_fonts.STYLESHEET_ADDRESS):
                        families.append(re.search(r"family=([^:&]+)", address).group(1).replace("%20", " "))
                self.assertEqual(families, case["asksGoogleAtBuild"])
                self.assertIsNone(GOOGLE.search(self.sheet()))
                self.assert_whole()

    def test_every_font_the_apps_offer_is_carried(self):
        offered = contracts.section("shared-rules", "socialCardFonts", "fonts")
        manifest = json.loads((WEBFONTS / "webfonts.json").read_text(encoding="utf-8"))["families"]
        self.assertEqual(sorted(manifest), sorted(site_fonts.rules("carried")))
        for name in offered:
            self.assertIn(name, manifest)

    def test_the_constants_are_the_contracts(self):
        self.assertEqual(site_fonts.CACHE_FOLDER, site_fonts.rules("cacheFolder"))
        self.assertEqual("static/" + site_fonts.STATIC_FOLDER + "/" + site_fonts.STYLESHEET,
                         site_fonts.rules("stylesheet"))

    # ---- the files Plantoir carries

    def test_every_carried_file_is_the_one_that_was_pinned(self):
        manifest = json.loads((WEBFONTS / "webfonts.json").read_text(encoding="utf-8"))["families"]
        for name, family in manifest.items():
            folder = WEBFONTS / family["folder"]
            there = {}
            for path in folder.iterdir():
                there[path.name] = hashlib.sha256(path.read_bytes()).hexdigest()
            self.assertEqual(there, family["files"], name)
            licence = (folder / family["licence"]).read_text(encoding="utf-8")
            self.assertIn("copyright", licence.lower(), name)
            for role in site_fonts.ROLES:
                self.assertIsNotNone(site_fonts.read_faces(folder, role), f"{name}, {role}")

    def test_each_role_has_the_weights_quartz_asked_for(self):
        """Read from the carried stylesheets: what a page can be set in."""
        wanted = {"header": {"400", "700"}, "body": {"400", "600"}, "code": {"400", "600"}}
        manifest = json.loads((WEBFONTS / "webfonts.json").read_text(encoding="utf-8"))["families"]
        no_italics = {"Fira Code", "Inconsolata"}
        for name, family in manifest.items():
            for role in site_fonts.ROLES:
                sheet = (WEBFONTS / family["folder"] / f"{role}.css").read_text(encoding="utf-8")
                weights = set(re.findall(r"font-weight: (\d+);", sheet))
                if name == "Ubuntu Mono" and role != "header":
                    # Drawn in 400 and 700 only.
                    self.assertIn("400", weights)
                else:
                    self.assertEqual(weights, wanted[role], f"{name}, {role}")
                if role == "body" and name not in no_italics:
                    self.assertIn("font-style: italic", sheet, name)
                self.assertEqual(set(re.findall(r"font-family: '([^']+)'", sheet)), {name})
                self.assertEqual(sheet.count("font-display: swap"), sheet.count("@font-face"))

    # ---- a site

    def test_a_second_build_changes_nothing(self):
        self.install("Montserrat", "Lora", "IBM Plex Mono")
        before = {}
        for path in self.fonts.rglob("*"):
            before[path] = path.stat().st_mtime_ns
        self.install("Montserrat", "Lora", "IBM Plex Mono")
        after = {}
        for path in self.fonts.rglob("*"):
            after[path] = path.stat().st_mtime_ns
        self.assertEqual(after, before)
        self.assertEqual(self.said, [])

    def test_a_changed_choice_takes_the_earlier_font_out(self):
        self.install("Montserrat", "Lora", "IBM Plex Mono")
        self.assertTrue((self.fonts / "montserrat" / "OFL.txt").is_file())
        self.install("Helvetica, Arial", "Helvetica, Arial", "Fira Code")
        folders = []
        for path in self.fonts.iterdir():
            if path.is_dir():
                folders.append(path.name)
        self.assertEqual(folders, ["fira-code"])
        self.assert_whole()

    def test_the_devices_own_fonts_leave_an_empty_stylesheet(self):
        self.install("Helvetica, Arial", "Helvetica, Arial", "Menlo")
        self.assertNotIn("@font-face", self.sheet())

    # ---- a font a teacher typed

    def test_a_typed_font_is_downloaded_once(self):
        google = PretendGoogle(known=["DM Sans"])
        self.install("DM Sans", "Inter", "Fira Code", google)
        first = self.sheet()
        # The stylesheet, two faces and the licence.
        self.assertEqual(len(google.asked), 4)
        self.assertEqual(self.said, [site_fonts.rules("words", "downloaded").replace("{font}", "DM Sans")])
        # The next build is offline: the kept copy serves it, and says nothing.
        self.said.clear()
        shutil.rmtree(self.site)
        self.install("DM Sans", "Inter", "Fira Code")
        self.assertEqual(self.sheet(), first)
        self.assertEqual(self.said, [])
        self.assert_whole()

    def test_offline_before_it_was_ever_downloaded_says_so_and_heals(self):
        self.install("DM Sans", "DM Sans", "IBM Plex Mono")
        self.assertEqual(self.said, [site_fonts.rules("words", "notDownloaded").replace("{font}", "DM Sans")])
        self.assertNotIn("DM Sans", self.sheet())
        self.assertIn("IBM Plex Mono", self.sheet())
        self.install("DM Sans", "DM Sans", "IBM Plex Mono", PretendGoogle(known=["DM Sans"]))
        self.assertIn("DM Sans", self.sheet())
        self.assert_whole()

    def test_a_name_google_does_not_know(self):
        self.install("Dm Snas\n", "Inter", "Fira Code", PretendGoogle())
        self.assertEqual(self.said, [site_fonts.rules("words", "noSuchFont").replace("{font}", "Dm Snas")])

    def test_a_damaged_kept_copy_is_downloaded_again(self):
        google = PretendGoogle(known=["DM Sans"])
        self.install("DM Sans", "Inter", "Fira Code", google)
        for path in self.cache.rglob("*.woff2"):
            path.write_bytes(b"wOF2 damaged")
        self.install("DM Sans", "Inter", "Fira Code", google)
        self.assert_whole()
        # The second time without the licence, which was not damaged.
        self.assertEqual(len(google.asked), 7)

    def test_a_file_from_anywhere_but_googles_font_host_is_refused(self):
        asked = []

        def elsewhere(address):
            asked.append(address)
            if address.startswith(site_fonts.STYLESHEET_ADDRESS):
                return b"@font-face { font-family: 'X'; src: url(https://example.com/x.woff2); }"
            if address.startswith("https://raw.githubusercontent.com/"):
                return LICENCE
            return face(b"a font from elsewhere")

        self.install("X", "Inter", "Fira Code", elsewhere)
        self.assert_not_downloaded("X")
        self.assertNotIn("https://example.com/x.woff2", asked)

    def assert_not_downloaded(self, name):
        """The build says so, and neither the site nor the kept copies hold it;
        the two fonts Plantoir carries are there."""
        self.assertEqual(self.said, [site_fonts.rules("words", "notDownloaded").replace("{font}", name)])
        folder = site_fonts.slug_of(name)
        self.assertFalse((self.fonts / folder).exists())
        self.assertFalse((self.cache / folder).exists())
        self.assertIn("'Inter'", self.sheet())
        self.assertIn("'Fira Code'", self.sheet())
        self.assert_whole()

    def test_a_typed_fonts_licence_is_beside_it_in_the_site_and_in_the_kept_copy(self):
        self.install("DM Sans", "Inter", "Fira Code", PretendGoogle(known=["DM Sans"]))
        text = LICENCE.replace(b"\r\n", b"\n")
        folder = site_fonts.slug_of("DM Sans")
        self.assertEqual((self.fonts / folder / "OFL.txt").read_bytes(), text)
        self.assertEqual((self.cache / folder / "OFL.txt").read_bytes(), text)
        # A later build with no network still carries it.
        shutil.rmtree(self.site)
        self.install("DM Sans", "Inter", "Fira Code")
        self.assertEqual((self.fonts / folder / "OFL.txt").read_bytes(), text)

    def test_a_typed_font_under_another_licence(self):
        google = PretendGoogle(known=["Rock Salt"], licence_file="apache/rocksalt/LICENSE.txt",
                               licence=b"Apache License Version 2.0")
        self.install("Rock Salt", "Inter", "Fira Code", google)
        folder = site_fonts.slug_of("Rock Salt")
        self.assertEqual((self.fonts / folder / "LICENSE.txt").read_bytes(), b"Apache License Version 2.0")

    def test_a_typed_font_is_never_used_without_its_licence(self):
        cases = {
            "no licence to be found": PretendGoogle(known=["DM Sans"], licence_file=None),
            "another page in its place": PretendGoogle(known=["DM Sans"], licence=b"<html>Please sign in</html>"),
        }
        for case, google in cases.items():
            with self.subTest(case):
                self.said.clear()
                self.install("DM Sans", "Inter", "Fira Code", google)
                self.assert_not_downloaded("DM Sans")

    def test_a_kept_font_that_lost_its_licence_is_not_used_without_it(self):
        self.install("DM Sans", "Inter", "Fira Code", PretendGoogle(known=["DM Sans"]))
        folder = site_fonts.slug_of("DM Sans")
        (self.cache / folder / "OFL.txt").unlink()
        self.install("DM Sans", "Inter", "Fira Code")
        self.assertFalse((self.fonts / folder).exists())
        self.install("DM Sans", "Inter", "Fira Code", PretendGoogle(known=["DM Sans"]))
        self.assertTrue((self.fonts / folder / "OFL.txt").is_file())
        self.assert_whole()

    # ---- a network that answers badly, or not at all

    def test_a_font_cut_short_in_transit_is_never_kept(self):
        google = PretendGoogle(known=["DM Sans"])

        def cut_short(address):
            data = google(address)
            return data[:-5] if data.startswith(b"wOF2") else data

        self.install("DM Sans", "Inter", "Fira Code", cut_short)
        self.assert_not_downloaded("DM Sans")

    def test_an_answer_shorter_than_it_promised_is_refused(self):
        class Answer(io.BytesIO):
            headers = {"Content-Length": "100"}

        for length, whole in ((100, True), (60, False)):
            with self.subTest(length):
                with mock.patch.object(site_fonts.https_trust, "open_address",
                                       return_value=Answer(b"x" * length)):
                    if whole:
                        self.assertEqual(len(site_fonts.ask("https://fonts.googleapis.com/css2")), 100)
                    else:
                        with self.assertRaises(site_fonts.NotReachable):
                            site_fonts.ask("https://fonts.googleapis.com/css2")

    def test_an_answer_that_is_not_utf_8_stops_only_its_own_font(self):
        self.install("DM Sans", "Inter", "Fira Code", lambda address: "Connexion à l'école".encode("latin-1"))
        self.assert_not_downloaded("DM Sans")

    def test_a_network_that_never_answers_costs_one_limit_for_all_the_fonts(self):
        let_go = threading.Event()
        self.addCleanup(let_go.set)
        asked = []

        def never(address):
            asked.append(address)
            let_go.wait(5)
            raise site_fonts.NotReachable("no answer")

        self.assertEqual(site_fonts.MOST_SECONDS_FOR_ALL_FONTS, site_fonts.rules("mostSecondsForAllFonts"))
        with mock.patch.object(site_fonts, "MOST_SECONDS_FOR_ALL_FONTS", 0.2):
            began = time.monotonic()
            self.install("DM Sans", "Pacifico", "Cascadia Code", never)
            took = time.monotonic() - began
        self.assertLess(took, 4)
        self.assertEqual(len(asked), 1)
        self.assertEqual(len(self.said), 3)
        self.assertNotIn("@font-face", self.sheet())

    # ---- the six sentences, as the owner approved them (ruling 325)

    def approved(self, word):
        """(what the case is given, the sentence as a teacher reads it)."""
        for case in site_fonts.rules("wordCases"):
            if case["word"] == word:
                return case["given"], case["says"]
        self.fail(f"siteFonts.wordCases has no case for {word}")

    def printed_by(self, action):
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            action()
        return printed.getvalue()

    def test_every_sentence_has_its_case(self):
        words = []
        for case in site_fonts.rules("wordCases"):
            words.append(case["word"])
        self.assertEqual(words, list(site_fonts.rules("words")))

    def test_a_downloaded_font_says_the_approved_sentence(self):
        given, sentence = self.approved("downloaded")
        self.install(given["font"], "Inter", "Fira Code",
                     PretendGoogle([given["font"]], licence_file="ofl/pacifico/OFL.txt"))
        self.assertEqual(self.said, [sentence])

    def test_a_font_not_downloaded_says_the_approved_sentence(self):
        given, sentence = self.approved("notDownloaded")
        self.install(given["font"], "Inter", "Fira Code")
        self.assertEqual(self.said, [sentence])

    def test_a_font_google_does_not_have_says_the_approved_sentence(self):
        given, sentence = self.approved("noSuchFont")
        self.install(given["font"], "Inter", "Fira Code", PretendGoogle())
        self.assertEqual(self.said, [sentence])

    def test_a_font_missing_from_this_copy_says_the_approved_sentence(self):
        given, sentence = self.approved("missing")
        support = self.folder / "support"
        (support / "webfonts").mkdir(parents=True)
        shutil.copy(WEBFONTS / "webfonts.json", support / "webfonts" / "webfonts.json")
        site_fonts.install(self.site, {"header": given["font"], "body": "", "code": ""}, self.cache,
                           support_dir=support, ask_for=PretendGoogle(), printer=self.said.append)
        self.assertEqual(self.said, [sentence])

    def test_fonts_that_could_not_be_set_up_say_the_approved_sentence(self):
        given, sentence = self.approved("notSetUp")
        for reason in (given["reason"], given["reason"] + "."):
            with self.subTest(reason=reason):
                with mock.patch.object(build_site, "typography_in", side_effect=OSError(28, reason, "/a/place")):
                    printed = self.printed_by(lambda: build_site.install_site_fonts(
                        self.site, self.folder / "quartz.config.ts", self.folder))
                self.assertEqual(printed, sentence + "\n")

    def test_a_typed_pair_says_the_approved_sentence_in_the_set_up_script(self):
        _, sentence = self.approved("typedPair")
        with mock.patch.object(setup_course, "answer_to", side_effect=["8", "Pacifico", "Inter"]):
            printed = self.printed_by(lambda: setup_course.prompt_font_pairing(None))
        self.assertIn(sentence, " ".join(printed.split()))

    # ---- the page and the build

    def test_the_page_links_the_sites_own_stylesheet_and_never_google(self):
        head = (REPOSITORY / "patches" / "Head.tsx").read_text(encoding="utf-8")
        self.assertIn('href={joinSegments(baseDir, "static/fonts/fonts.css")} spa-preserve', head)
        self.assertNotIn("googleFontHref", head)
        self.assertIsNone(GOOGLE.search(head))

    def test_the_build_reads_the_names_the_pages_are_set_in(self):
        config = self.folder / "quartz.config.ts"
        config.write_text('theme: {\n  typography: {\n    header: "Schibsted Grotesk",\n'
                          '    body: "Source Sans Pro",\n    code: "IBM Plex Mono",\n  },\n}', encoding="utf-8")
        self.assertEqual(build_site.typography_in(config),
                         {"header": "Schibsted Grotesk", "body": "Source Sans Pro", "code": "IBM Plex Mono"})
        build_site.patch_typography_fonts(config, 'A "quoted" name', "Helvetica, Arial", "Fira Code")
        self.assertEqual(build_site.typography_in(config),
                         {"header": 'A "quoted" name', "body": "Helvetica, Arial", "code": "Fira Code"})

    def test_the_build_installs_them_on_every_build(self):
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        reused = source.index("♻️ Reusing existing (hidden) output directory")
        self.assertGreater(source.index("    install_site_fonts(output_dir, config_path, course_dir)"), reused)


if __name__ == "__main__":
    unittest.main()
