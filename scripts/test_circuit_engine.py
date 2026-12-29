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


@unittest.skipUnless(os.environ.get("PLANTOIR_CIRCUITJS_SOURCE"), "PLANTOIR_CIRCUITJS_SOURCE names no copy of the source")
class RealSourceTests(EngineTestCase):
    def test_the_pinned_source_gives_exactly_the_pinned_files(self):
        pin = the_pin()
        outcome = circuit_engine.adapt(os.environ["PLANTOIR_CIRCUITJS_SOURCE"], self.out, SUPPORT,
                                       os.environ["PLANTOIR_CIRCUITJS_MODULES"])
        self.assertEqual(outcome["files"], pin["fileCount"])
        for name, digest in pin["files"].items():
            self.assertEqual(hashlib.sha256((self.out / name).read_bytes()).hexdigest(), digest, name)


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
        self.stand_in(folder / "bin" / "sha256sum", [
            "read -r digest file", f'[ "$digest" = "{pin["sha256"]}" ] && [ "$(cat "$file")" = "right" ]'])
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
        self.assertEqual(self.run_the_layer({0: "right", 1: "right"}), (0, ["0"], True))
        self.assertEqual(self.run_the_layer({1: "right"}), (0, ["0", "1"], True))
        self.assertEqual(self.run_the_layer({0: "sign in", 1: "sign in", 2: "right"}), (0, ["0", "1", "2"], True))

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
        dockerfile = (REPO / "Dockerfile").read_text(encoding="utf-8")
        self.assertIn(pin["dockerfileContains"], dockerfile)
        for name, url in zip(("CIRCUITJS_URL", "CIRCUITJS_MIRROR", "CIRCUITJS_GITHUB"), pin["urls"]):
            self.assertIn(f"ARG {name}={url}\n", dockerfile)
            self.assertIn(pin["value"], url)
        self.assertEqual(dockerfile.count(pin["sha256"]), 1)
        # Its tag can never be taken for a version of Plantoir (#1231).
        self.assertIn("/releases/download/mirror-circuitjs-", pin["urls"][2])
        # An installed Windows app carries this file's folder without these two.
        runtime = REPO / "windows-app" / "Vendor" / "fetch-runtime.ps1"
        if runtime.is_file():
            text = runtime.read_text(encoding="utf-8-sig")
            self.assertIn(pin["windowsRuntimeContains"], text)
            self.assertIn(pin["sha256"], text)
            for url in pin["urls"]:
                self.assertIn(f'"{url}"', text)

    def test_the_layer_comes_after_quartzs_packages_and_before_the_scripts(self):
        dockerfile = (REPO / "Dockerfile").read_text(encoding="utf-8")
        layer = dockerfile.index("ARG CIRCUITJS_COMMIT=")
        self.assertLess(dockerfile.index("npm install --no-audit"), layer)
        self.assertLess(layer, dockerfile.index("COPY scripts/toolchain_paths.py"))


if __name__ == "__main__":
    unittest.main()
