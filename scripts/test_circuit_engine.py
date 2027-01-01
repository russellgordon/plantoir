#!/usr/bin/env python3
"""
The recipe that makes the site's copy of the circuit simulator (#487):
scripts/circuit_engine.py, its pin in contracts/toolchain.json, and the
Dockerfile layer that runs it.

A small stand-in for the simulator's source is made here from the recipe's own
list of changes, so nothing is downloaded and Node is not needed. The real
source is tried only when PLANTOIR_CIRCUITJS_SOURCE names it (and
PLANTOIR_CIRCUITJS_MODULES a node_modules with esbuild 0.25.1); verify.sh
checks what the image really carries. Stdlib only. Run with:

    python3 scripts/test_circuit_engine.py
"""
import hashlib
import html
import io
import json
import os
import re
import shutil
import subprocess
import tarfile
import tempfile
import unittest
import zipfile
from pathlib import Path
from urllib.parse import unquote
from xml.etree import ElementTree

import circuit_engine

REPO = Path(__file__).resolve().parent.parent
SUPPORT = REPO / "support" / "circuits"


def the_pin() -> dict:
    for pin in json.loads((REPO / "contracts" / "toolchain.json").read_text(encoding="utf-8"))["pins"]:
        if pin["pin"] == "circuitjs":
            return pin
    raise AssertionError("contracts/toolchain.json has no circuitjs pin")


MENU_LABEL = '<span class="itemLabel">${Locale.LS(label)}</span>'
HELP_LINK = 'return `<a href="${file}" target="_blank">${text}</a>`;'


def a_source() -> dict:
    """Every file a change touches, holding what the change looks for, and the
    few others the recipe reads."""
    files = {}
    for file, _purpose, start, end, _put in circuit_engine.CHANGES:
        text = files.get(file, "")
        if start not in text:
            text += start + "// taken out\n"
        if end is not None and end not in text[text.index(start):]:
            text += end + "\n"
        files[file] = text
    # Two lines as the simulator has them, whatever the list of changes says.
    for file, line in (("ts/Menus.ts", MENU_LABEL), ("ts/EditInfo.ts", HELP_LINK)):
        if line not in files.get(file, ""):
            files[file] = files.get(file, "") + line + "\n"
    files["ts/registerElements.ts"] = (
        'registerLazy({ dumpType: 209, xmlDumpType: "PolarCapacitor" });\nregisterClass("ResistorElm");\n')
    files["ts/ResistorElm.ts"] = ("export class ResistorElm {\n  getDumpType(): number { return 'r'.charCodeAt(0); }\n}\n")
    files["ts/style.css"] = "body { margin: 0 }\n"
    files["ts/circuitjs.html"] = '<script src="https://www.dropbox.com/dropins.js"></script>\n'
    files["ts/public/setuplist.txt"] = "blank.txt Blank\n"
    files["ts/ui-tests/a.ts"] = "// tests\n"
    files["ts/Menus.test.ts"] = "// tests\n"
    files["COPYING.txt"] = "GNU GENERAL PUBLIC LICENSE\n"
    files["src/Old.java"] = "// not used\n"
    files["ts/public/circuitjs/font/fontello.css"] = "/* the author's icon font */\n"
    files["ts/public/circuitjs/font/webfontlicense.html"] = "Flaticon\n"
    return files


class EngineTestCase(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="plantoir-circuitjs-"))
        self.addCleanup(shutil.rmtree, self.root, True)
        self.out = self.root / "vendor" / "circuitjs"
        self.built = []

    def tarball(self, files: dict, extra=()) -> Path:
        path = self.root / "source.tar.gz"
        with tarfile.open(path, "w:gz") as bundle:
            for name, text in list(files.items()) + list(extra):
                data = text.encode("utf-8")
                info = tarfile.TarInfo(("circuitjs1-x/" + name) if not name.startswith("..") else name)
                info.size = len(data)
                bundle.addfile(info, io.BytesIO(data))
        return path

    def build(self, recipe, source, out, _modules):
        self.built.append((recipe.name, sorted(path.name for path in Path(source).iterdir())))
        (Path(out) / "circuitjs.js").write_text("built\n", encoding="utf-8")

    def adapt(self, files, **more):
        source = self.tarball(files, **more)
        return circuit_engine.adapt(source, self.out, SUPPORT, self.root, build=self.build,
                                    expected_sha256=hashlib.sha256(source.read_bytes()).hexdigest())


class AdaptTests(EngineTestCase):
    def test_the_program_its_licence_and_its_source_are_together(self):
        self.adapt(a_source())
        carried = json.loads((REPO / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))[
            "circuitFences"]["licence"]["carried"]
        for name in carried + ["licence.html", "index.html", "start.js", "circuitjs.js", "about.html",
                               "setuplist.txt", "parts.json"]:
            self.assertTrue((self.out / name).is_file(), name)
        page = (self.out / "licence.html").read_text(encoding="utf-8")
        for name in carried:
            self.assertIn(f'href="{name}"', page)
        source = zipfile.ZipFile(self.out / "source.zip")
        names = source.namelist()
        for name in ("circuitjs1/ts/Menus.ts", "circuitjs1/COPYING.txt", "circuitjs1/plantoir/build-engine.mjs",
                     "circuitjs1/plantoir/start.js", "circuitjs1/README-PLANTOIR.txt"):
            self.assertIn(name, names)
        # The changed source, not the source as it came.
        changed = source.read("circuitjs1/ts/Menus.ts").decode("utf-8")
        self.assertIn("Changed for Plantoir on " + circuit_engine.CHANGED_ON, changed.split("\n")[0])
        self.assertNotIn("importFromDropboxItem", changed)

    def changed_file(self, name: str) -> str:
        self.adapt(a_source())
        return zipfile.ZipFile(self.out / "source.zip").read("circuitjs1/" + name).decode("utf-8")

    def test_a_parts_name_in_a_circuits_file_is_never_read_as_html(self):
        """A circuit may bring parts of its own, and their names go in a menu.
        Anybody can have made the file, so a name is text and nothing else."""
        menus = self.changed_file("ts/Menus.ts")
        self.assertNotIn(MENU_LABEL, menus)
        label = menus[menus.index('<span class="itemLabel">'):]
        label = label[:label.index("</span>") + len("</span>")]
        self.assertIn('.replace(/&/g, "&amp;").replace(/</g, "&lt;")', label)
        node = shutil.which("node")
        if node is None:
            return
        hostile = "<img src='https://example.org/x' onerror='top.ran=1'> & <b>"
        made = subprocess.run(
            [node, "-e", "const Locale = { LS: (s) => s }; const label = process.argv[1]; "
                         "process.stdout.write(`" + label + "`)", hostile],
            capture_output=True, text=True, encoding="utf-8", check=True).stdout
        inside = made[len('<span class="itemLabel">'):-len("</span>")]
        self.assertNotIn("<", inside)
        self.assertEqual(html.unescape(inside), hostile)

    def test_no_setting_links_to_a_help_page_the_site_does_not_carry(self):
        self.assertNotIn("<a href=", self.changed_file("ts/EditInfo.ts"))

    def test_what_is_not_used_is_left_out(self):
        self.adapt(a_source())
        for name in zipfile.ZipFile(self.out / "source.zip").namelist():
            for left_out in ("ui-tests", ".test.ts", "Old.java", "ts/circuitjs.html"):
                self.assertNotIn(left_out, name)

    def test_every_change_is_said_in_the_readme(self):
        self.adapt(a_source())
        said = (self.out / "README.txt").read_text(encoding="utf-8")
        for file, purpose, _start, _end, _put in circuit_engine.CHANGES:
            self.assertIn(f"- {file}: {purpose}\n", said)
        for needed in (circuit_engine.VERSION, "NO WARRANTY", "source.zip", "Paul Falstad", "Iain Sharp"):
            self.assertIn(needed, said)

    def test_the_parts_come_from_the_simulators_own_list(self):
        self.adapt(a_source())
        parts = json.loads((self.out / "parts.json").read_text(encoding="utf-8"))
        for tag in ("r", "PolarCapacitor", "adj"):
            self.assertIn(tag, parts["tags"])
        for line in ("r", "209", "$", "38"):
            self.assertIn(line, parts["lines"])
        self.assertGreater(parts["bytesToOpen"], 0)

    def refused(self, files, **more):
        self.out.mkdir(parents=True)
        (self.out / "kept.txt").write_text("the copy before\n", encoding="utf-8")
        with self.assertRaises(circuit_engine.Refusal):
            self.adapt(files, **more)
        self.assertEqual([path.name for path in self.out.iterdir()], ["kept.txt"])
        self.assertEqual([path.name for path in self.out.parent.iterdir()], ["circuitjs"])

    def test_a_change_whose_text_is_missing_refuses_and_writes_nothing(self):
        files = a_source()
        files["ts/main.ts"] = files["ts/main.ts"].replace('import "./ImportFromDropboxDialog";\n', "")
        self.refused(files)

    def test_a_change_whose_text_appears_twice_refuses_and_writes_nothing(self):
        files = a_source()
        files["ts/main.ts"] += 'import "./ImportFromDropboxDialog";\n'
        self.refused(files)

    def test_a_file_that_would_still_reach_another_website_refuses(self):
        files = a_source()
        files["ts/public/helper.js"] = 'fetch("https://www.dropbox.com/")\n'
        self.refused(files)

    def test_a_name_that_climbs_out_of_the_folder_refuses(self):
        self.refused(a_source(), extra=[("../../escaped.txt", "no")])

    def test_a_source_that_is_not_the_pinned_one_refuses(self):
        with self.assertRaises(circuit_engine.Refusal):
            circuit_engine.adapt(self.tarball(a_source()), self.out, SUPPORT, self.root, build=self.build)
        self.assertEqual(self.built, [])
        self.assertFalse(self.out.exists())


class SpareCopyTests(EngineTestCase):
    """Ruling 315.1: the copy of the source Plantoir hands on (plantoir.app
    and the GitHub pre-release) is the author's, less his icon font, and says so."""

    def make(self, source: Path, name: str = "copy.tar.gz") -> Path:
        copy = self.root / name
        circuit_engine.spare_copy(source, copy, SUPPORT, expected_source=circuit_engine.sha256_of(source),
                                  expected_copy=None)
        return copy

    @staticmethod
    def held(path: Path) -> dict:
        files = {}
        with tarfile.open(path, "r:gz") as bundle:
            for member in bundle:
                if member.isfile():
                    files[member.name] = bundle.extractfile(member).read()
        return files

    def test_it_is_the_authors_file_less_the_icon_font_and_says_so(self):
        source = self.tarball(a_source())
        before, after = self.held(source), self.held(self.make(source))
        said = after.pop("circuitjs1-x/" + circuit_engine.COPY_NOTICE)
        # A Windows checkout may hold the notice with CR LF; the copy is one pinned
        # file wherever it is made, so what goes in it has LF alone.
        self.assertEqual(said, (SUPPORT / "spare-copy.txt").read_bytes().replace(b"\r\n", b"\n"))
        self.assertNotIn(b"\r", said)
        self.assertIn(circuit_engine.ICON_FONT.encode(), said)
        self.assertIn(b"Flaticon", said)
        fonts = [name for name in before if "/" + circuit_engine.ICON_FONT in name]
        self.assertEqual(len(fonts), 2)
        for name in fonts:
            before.pop(name)
        self.assertEqual(after, before)

    def test_made_twice_it_is_the_same_file(self):
        source = self.tarball(a_source())
        self.assertEqual(self.make(source, "one.tar.gz").read_bytes(), self.make(source, "two.tar.gz").read_bytes())

    def test_the_simulator_made_from_it_is_the_same_simulator(self):
        source = self.tarball(a_source())
        copy = self.make(source)
        made = []
        for tarball in (source, copy):
            circuit_engine.adapt(tarball, self.out, SUPPORT, self.root, build=self.build,
                                 expected_sha256=circuit_engine.sha256_of(tarball))
            made.append({path.relative_to(self.out).as_posix(): path.read_bytes()
                         for path in self.out.rglob("*") if path.is_file()})
        self.assertEqual(made[0], made[1])

    def test_a_source_without_the_font_or_a_result_that_is_not_the_pinned_one_leaves_no_file(self):
        without = a_source()
        for name in list(without):
            if name.startswith(circuit_engine.ICON_FONT):
                without.pop(name)
        for files, expected_copy in ((without, None), (a_source(), "0" * 64)):
            source = self.tarball(files)
            copy = self.root / "copy.tar.gz"
            with self.assertRaises(circuit_engine.Refusal):
                circuit_engine.spare_copy(source, copy, SUPPORT, expected_copy=expected_copy,
                                          expected_source=circuit_engine.sha256_of(source))
            self.assertFalse(copy.exists())


class IconTests(unittest.TestCase):
    """Rulings 315.2 and 315.3: no icon from Flaticon, and the ones drawn
    instead are the ones the owner chose."""

    # Font Awesome 4's three bars (fontawesome-webfont.svg, U+F0C9).
    BAR = "q0 -26 -19 -45t-45 -19h-1408q-26 0 -45 19t-19 45v128q0 26 19 45t45 19h1408q26 0 45 -19t19 -45z"

    def setUp(self):
        self.css = (SUPPORT / "icons.css").read_text(encoding="utf-8")
        self.icons = {}
        for name, drawing in re.findall(r'^\.cirjsicon-([\w-]+) \{\n  --icon: url\("data:image/svg\+xml,([^"]*)"\);\n\}',
                                        self.css, re.M):
            self.icons[name] = unquote(drawing)

    def test_every_icon_is_drawn_and_is_a_whole_picture(self):
        self.assertEqual(len(self.icons), 36)
        for name, drawing in self.icons.items():
            self.assertTrue(ElementTree.fromstring(drawing).tag.endswith("svg"), name)

    def test_the_scopes_two_icons_are_font_awesomes_bars(self):
        for name in ("lines", "columns"):
            self.assertEqual(self.icons[name].count(self.BAR), 3, name)
        self.assertNotIn("rotate(", self.icons["lines"])
        self.assertIn("rotate(90 ", self.icons["columns"])

    def test_zoom_100_is_a_magnifying_glass_with_one_to_one_inside(self):
        root = ElementTree.fromstring(self.icons["zoom-11"])
        space = "{http://www.w3.org/2000/svg}"
        glass = root.find(f".//{space}circle")
        self.assertIsNotNone(glass, "no glass")
        self.assertIn("stroke-linecap='round'", self.icons["zoom-11"])
        figures = root.findall(f"{space}path")
        self.assertEqual(len(figures), 1)
        # Two figures and two dots.
        self.assertEqual(figures[0].get("d").count("z"), 4)

    def test_the_licences_page_counts_them_as_they_are(self):
        page = (REPO / "THIRD_PARTY_LICENSES.md").read_text(encoding="utf-8")
        row = [line for line in page.split("\n") if line.startswith("| **The simulator's icons**")][0]
        self.assertIn("32 unchanged", row)
        self.assertIn("three more made from Font Awesome's", row)
        self.assertIn("one, Select All, is Plantoir's own", row)
        self.assertIn("Font Awesome Free is free, open source, and GPL friendly.", row)
        self.assertIn("https://fontawesome.com/license/free", row)
        self.assertIn("Font Awesome, Copyright (C) 2016 by Dave Gandy",
                      (SUPPORT / "icons-licence.txt").read_text(encoding="utf-8"))


@unittest.skipUnless(os.environ.get("PLANTOIR_CIRCUITJS_SOURCE"), "PLANTOIR_CIRCUITJS_SOURCE names no copy of the source")
class RealSourceTests(EngineTestCase):
    def test_the_pinned_source_gives_exactly_the_pinned_files(self):
        pin = the_pin()
        outcome = circuit_engine.adapt(os.environ["PLANTOIR_CIRCUITJS_SOURCE"], self.out, SUPPORT,
                                       os.environ["PLANTOIR_CIRCUITJS_MODULES"])
        self.assertEqual(outcome["files"], pin["fileCount"])
        for name, digest in pin["files"].items():
            self.assertEqual(hashlib.sha256((self.out / name).read_bytes()).hexdigest(), digest, name)

    def test_the_pinned_source_gives_the_pinned_spare_copy_and_the_same_simulator(self):
        pin = the_pin()
        copy = self.root / "copy.tar.gz"
        circuit_engine.spare_copy(os.environ["PLANTOIR_CIRCUITJS_SOURCE"], copy, SUPPORT)
        self.assertEqual(circuit_engine.sha256_of(copy), pin["copy"]["sha256"])
        self.assertEqual(copy.stat().st_size, pin["copy"]["bytes"])
        with tarfile.open(copy, "r:gz") as bundle:
            for member in bundle:
                self.assertNotIn("/circuitjs/font", member.name)
                self.assertFalse(member.isfile() and b"flaticon.com" in bundle.extractfile(member).read(), member.name)
        outcome = circuit_engine.adapt(copy, self.out, SUPPORT, os.environ["PLANTOIR_CIRCUITJS_MODULES"])
        self.assertEqual(outcome["files"], pin["fileCount"])
        for name, digest in pin["files"].items():
            self.assertEqual(circuit_engine.sha256_of(self.out / name), digest, name)


def the_layer() -> str:
    layer = (REPO / "Dockerfile").read_text(encoding="utf-8")
    layer = layer[layer.index("ARG CIRCUITJS_COMMIT="):]
    return layer[:layer.index("\n\n")]


@unittest.skipUnless(os.name == "posix", "the layer is a shell command, run in the website builder's Linux")
class SourcesTests(unittest.TestCase):
    """The Dockerfile's own command, with stand-ins for curl, sha256sum and
    python3 and no network (test_geogebra_engine.py's way)."""

    def run_the_layer(self, answers: dict):
        pin = the_pin()
        folder = Path(tempfile.mkdtemp(prefix="plantoir-circuitjs-sources-"))
        self.addCleanup(shutil.rmtree, folder, True)
        (folder / "bin").mkdir()
        (folder / "served").mkdir()
        for place, text in answers.items():
            (folder / "served" / str(place)).write_text(text, encoding="utf-8")
        cases = [f"  '{url}') place={place} ;;" for place, url in enumerate(pin["urls"])]
        self.stand_in(folder / "bin" / "curl", [
            'for word in "$@"; do last="$word"; done', 'case "$last" in', *cases, "  *) exit 3 ;;", "esac",
            f'echo "$place" >> "{folder}/asked"', f'[ -f "{folder}/served/$place" ] || exit 28',
            f'cp "{folder}/served/$place" "{folder}/circuitjs.tar.gz"'])
        # The author's own file has one fingerprint, Plantoir's copies another.
        self.stand_in(folder / "bin" / "sha256sum", [
            "read -r digest file", 'case "$(cat "$file")" in', f'"the author\'s") [ "$digest" = "{pin["sha256"]}" ] ;;',
            f'"the copy") [ "$digest" = "{pin["copy"]["sha256"]}" ] ;;', "*) exit 1 ;;", "esac"])
        self.stand_in(folder / "bin" / "python3", [
            f'if [ "$2" = version ]; then echo "{pin["value"]}"; exit 0; fi', f'cp "$3" "{folder}/adapted"'])
        layer = the_layer()
        lines = [line[len("ARG "):] for line in layer.split("\n") if line.startswith("ARG ")]
        command = layer[layer.index("\nRUN ") + len("\nRUN "):]
        ran = subprocess.run(["/bin/sh", "-c", "\n".join(lines) + "\n" + command.replace("/tmp/", f"{folder}/")],
                             env={"PATH": f"{folder}/bin:/usr/bin:/bin"}, capture_output=True, text=True)
        asked = (folder / "asked").read_text(encoding="utf-8").split()
        return ran.returncode, asked, (folder / "adapted").is_file()

    def stand_in(self, path: Path, lines: list):
        path.write_text("#!/bin/sh\n" + "\n".join(lines) + "\n", encoding="utf-8")
        path.chmod(0o755)

    def test_each_address_is_asked_only_when_the_ones_before_did_not_give_the_source(self):
        self.assertEqual(self.run_the_layer({0: "the author's", 1: "the copy"}), (0, ["0"], True))
        self.assertEqual(self.run_the_layer({1: "the copy"}), (0, ["0", "1"], True))
        self.assertEqual(self.run_the_layer({0: "sign in", 1: "sign in", 2: "the copy"}), (0, ["0", "1", "2"], True))

    def test_the_file_with_the_icon_font_is_never_taken_from_plantoirs_own_addresses(self):
        code, asked, adapted = self.run_the_layer({1: "the author's", 2: "the author's"})
        self.assertNotEqual(code, 0)
        self.assertEqual((asked, adapted), (["0", "1", "2"], False))

    def test_another_file_from_every_address_stops_the_layer(self):
        code, asked, adapted = self.run_the_layer({0: "sign in", 1: "sign in", 2: "sign in"})
        self.assertNotEqual(code, 0)
        self.assertEqual((asked, adapted), (["0", "1", "2"], False))


class PinTests(unittest.TestCase):
    """The recipe, the contract, the Dockerfile, the mirror and Windows'
    runtime name one source."""

    def test_the_installers_rehearsal_takes_away_the_folders_the_installer_does(self):
        """run-harness.ps1 stops when the two lists differ, order included."""
        def taken_away(script):
            text = (REPO / "windows-app" / script).read_text(encoding="utf-8-sig")
            return re.findall(r'^Type: filesandordirs; Name: "(\{app\}[^"]*)"', text, re.M)

        listed = taken_away("installer.iss")
        self.assertIn("{app}\\runtime\\vendor\\circuitjs", listed)
        self.assertEqual(taken_away("installer-tests/harness.iss"), listed)

    def test_one_source_is_named_everywhere(self):
        pin = the_pin()
        self.assertEqual(circuit_engine.VERSION, pin["value"])
        self.assertEqual(circuit_engine.TARBALL_SHA256, pin["sha256"])
        self.assertEqual(circuit_engine.COPY_SHA256, pin["copy"]["sha256"])
        self.assertEqual(circuit_engine.ICON_FONT, pin["copy"]["leavesOut"])
        dockerfile = (REPO / "Dockerfile").read_text(encoding="utf-8")
        self.assertIn(pin["dockerfileContains"], dockerfile)
        for name, url in zip(("CIRCUITJS_URL", "CIRCUITJS_GITHUB", "CIRCUITJS_MIRROR"), pin["urls"]):
            self.assertIn(f"ARG {name}={url}\n", dockerfile)
            self.assertIn(pin["value"], url)
        self.assertEqual(dockerfile.count(pin["sha256"]), 1)
        self.assertEqual(dockerfile.count(pin["copy"]["sha256"]), 1)
        # Ruling 315.1: what Plantoir hands on is its own copy, named so.
        for url in pin["urls"][1:]:
            self.assertTrue(url.endswith(f"/circuitjs1-{pin['value']}-no-icon-font.tar.gz"), url)
        # Its tag can never be taken for a version of Plantoir (#1231).
        self.assertIn("/releases/download/mirror-circuitjs-", pin["urls"][1])
        # plantoir.app last, for its bandwidth (#1273, ruling 382).
        self.assertTrue(pin["urls"][2].startswith("https://plantoir.app/mirror/"))
        # An installed Windows app carries this file's folder without these two.
        runtime = REPO / "windows-app" / "Vendor" / "fetch-runtime.ps1"
        if runtime.is_file():
            text = runtime.read_text(encoding="utf-8-sig")
            self.assertIn(pin["windowsRuntimeContains"], text)
            self.assertIn(pin["sha256"], text)
            self.assertIn(f'$CircuitjsCopySha256 = "{pin["copy"]["sha256"]}"', text)
            self.assertIn(f'$CircuitjsCopyLength = {pin["copy"]["bytes"]}\n', text.replace("\r\n", "\n"))
            places = []
            for name, digest, length in (("Url", "Sha256", "Length"), ("GitHubUrl", "CopySha256", "CopyLength"),
                                         ("MirrorUrl", "CopySha256", "CopyLength")):
                row = f"@($Circuitjs{name}, $Circuitjs{digest}, $Circuitjs{length})"
                self.assertIn(row, text)
                places.append(text.index(row))
            self.assertEqual(places, sorted(places), "asked in the contract's order")
            for url in pin["urls"]:
                self.assertIn(f'"{url}"', text)

    @unittest.skipUnless((REPO / "windows-app" / "Vendor" / "fetch-runtime.ps1").is_file(), "no Windows app here")
    def test_windows_checks_each_address_against_its_own_fingerprint(self):
        """Read, not run: the loop fetches and checks with the row it is on."""
        text = (REPO / "windows-app" / "Vendor" / "fetch-runtime.ps1").read_text(encoding="utf-8-sig")
        start = text.index("foreach ($circuitSource in @(")
        loop = text[start:text.index("if (-not $circuitFetched)", start)]
        lines = []
        for line in loop.splitlines():
            if line.strip() and not line.strip().startswith("#"):
                lines.append(line.strip())
        self.assertEqual(lines[4:10], [
            "$circuitAddress, $circuitSha256, $circuitLength = $circuitSource",
            "try {",
            "Fetch $circuitAddress $circuitTar $circuitSha256 $ggbCurl",
            "Assert-Sha256 $circuitTar $circuitSha256 $circuitLength",
            "$circuitFetched = $true",
            "break",
        ])

    def test_the_layer_comes_after_quartzs_packages_and_before_the_scripts(self):
        dockerfile = (REPO / "Dockerfile").read_text(encoding="utf-8")
        layer = dockerfile.index("ARG CIRCUITJS_COMMIT=")
        self.assertLess(dockerfile.index("npm install --no-audit"), layer)
        self.assertLess(layer, dockerfile.index("COPY scripts/toolchain_paths.py"))


if __name__ == "__main__":
    unittest.main()
