#!/usr/bin/env python3
"""
The engine that draws statistical plots (#1093, piece A): Vega and Vega-Lite,
carried by the website builder itself, pinned and checked, and never in a
class website.

Two halves. The PINS: the image's recipe, Windows' recipe, the audits and the
licences all name the versions and hashes `contracts/toolchain.json` holds.
The LOADER, support/figures/plot-engine.mjs, through its smoke script
plot-engine-smoke.mjs: stand-in engines, so that a changed byte, an outside
address and a drawing that is not one are each refused. The real two files
are run where the builder has them: inside the image with no network
(verify.sh), by Windows' fetch-runtime.ps1 once they are in place, and here when
PLANTOIR_VENDOR_DIR names a folder that holds them.

Stdlib only, so Windows' PythonToolchainTests discovers and runs it too. The
loader's cases need a node of 22 or later on PATH and SKIP without one.

Run with:

    python3 scripts/test_plot_engine.py
"""
import hashlib
import json
import re
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

import page_features
import toolchain_paths

REPOSITORY = Path(__file__).resolve().parent.parent
CONTRACT = REPOSITORY / "contracts" / "toolchain.json"
FIGURES = REPOSITORY / "support" / "figures"
SMOKE = FIGURES / "plot-engine-smoke.mjs"

# pin, npm name, the file kept, PowerShell's name for it, the licence's name
ENGINES = [
    ("vega", "vega", "vega.min.js", "Vega", "LICENSE-vega"),
    ("vegaLite", "vega-lite", "vega-lite.min.js", "VegaLite", "LICENSE-vega-lite"),
]


def text_of(*parts) -> str:
    return REPOSITORY.joinpath(*parts).read_text(encoding="utf-8")


def toolchain() -> dict:
    return json.loads(CONTRACT.read_text(encoding="utf-8"))


def pins() -> dict:
    found = {}
    for pin in toolchain()["pins"]:
        found[pin["pin"]] = pin
    return found


class PinTests(unittest.TestCase):
    """One version and one hash of each, wherever it is written."""

    def test_the_contract_pins_both_files(self):
        held = pins()
        for name, package, file_name, _, _ in ENGINES:
            pin = held[name]
            address = f"{package}/-/{package}-{pin['value']}.tgz"
            self.assertEqual(pin["dockerfileContains"], address)
            self.assertEqual(pin["windowsRuntimeContains"], address)
            for hash_name in ("sha256", "fileSha256"):
                self.assertRegex(pin[hash_name], r"^[0-9a-f]{64}$")
            self.assertIn(file_name, pin["why"])

    def test_the_image_fetches_them_checks_them_and_keeps_their_licences(self):
        recipe = text_of("Dockerfile")
        for name, package, file_name, _, licence in ENGINES:
            pin = pins()[name]
            self.assertIn("https://registry.npmjs.org/" + pin["dockerfileContains"], recipe)
            self.assertRegex(recipe, r'echo "' + pin["sha256"] + r'  /tmp/\S+" \| sha256sum -c -')
            self.assertIn(f"package/build/{file_name} /opt/vendor/vega/{file_name}", recipe)
            self.assertIn(f"package/LICENSE /opt/vendor/vega/{licence}", recipe)

    def test_windows_fetches_the_same_bytes_and_keeps_their_licences(self):
        recipe = text_of("windows-app", "Vendor", "fetch-runtime.ps1")
        for name, package, file_name, variable, licence in ENGINES:
            pin = pins()[name]
            self.assertRegex(recipe, r'(?m)^\$' + variable + r'Version\s*= "' + re.escape(pin["value"]) + '"')
            self.assertIn('"https://registry.npmjs.org/' + pin["windowsRuntimeContains"] + '"', recipe)
            self.assertIn(f'@(${variable}Url, "{package}-${variable}Version.tgz")', recipe)
            self.assertRegex(recipe, r'(?m)^\$' + variable + r'TgzSha256\s*= "' + pin["sha256"] + '"')
            self.assertRegex(recipe, r'(?m)^\$' + variable + r'JsSha256\s*= "' + pin["fileSha256"] + '"')
            self.assertRegex(recipe, r"(?m)^    " + name + r"\s+= \$" + variable + r"Version$")
            self.assertIn(f'Fetch ${variable}Url', recipe)
            self.assertIn(f'(Join-Path $vegaDir "{file_name}") ${variable}JsSha256', recipe)
            self.assertIn(f'(Join-Path $vegaDir "{licence}")', recipe)

    def test_windows_draws_once_with_the_node_it_just_fetched(self):
        recipe = text_of("windows-app", "Vendor", "fetch-runtime.ps1")
        self.assertRegex(recipe, r'& "\$nodeDir\\node\.exe" \(Join-Path \$RepoRoot "support\\figures\\plot-engine-smoke\.mjs"\)')

    def test_a_windows_runtime_without_them_stops_the_build(self):
        project = text_of("windows-app", "Plantoir", "Plantoir.csproj")
        for name, _, _, _, _ in ENGINES:
            self.assertIn(f"!$(_PlantoirRuntimeManifest.Contains('&quot;{name}&quot;'))", project)

    def test_the_apps_own_pin_test_reads_both(self):
        tests = text_of("windows-app", "Plantoir.Tests", "ToolchainContractTests.cs")
        listed = re.search(r"var vendorPins = new\[\] \{([^}]*)\}", tests).group(1)
        for name, _, _, _, _ in ENGINES:
            self.assertIn(f'"{name}"', listed)

    def test_both_are_audited_on_both_platforms(self):
        trees = {}
        for tree in toolchain()["npmAudit"]["trees"]:
            trees[tree["tree"]] = tree
        gate = text_of("verify.sh")
        windows = text_of("windows-app", "audit-runtime.ps1")
        for name, package, file_name, _, _ in ENGINES:
            self.assertEqual(trees[package]["pin"], name)
            self.assertEqual(trees[package]["image"], "/opt/vendor/vega/" + file_name)
            self.assertEqual(trees[package]["windowsRuntime"], "runtime\\vendor\\vega")
            self.assertIn(f'echo "=====TREE {package}"\n', gate)
            self.assertIn(f'pins["{name}"]["value"]', gate)
            self.assertIn(f'synthesise(work / "{package}", "{package}", pins["{name}"]["value"])', windows)

    def test_the_gate_draws_in_the_image_with_no_network(self):
        gate = text_of("verify.sh")
        self.assertRegex(gate, r'docker run --rm --network none "\$DEV_TEST_IMAGE" \\\n'
                               r"\s+node /opt/support/figures/plot-engine-smoke\.mjs")

    def test_the_licences_are_recorded(self):
        record = text_of("THIRD_PARTY_LICENSES.md")
        inside_the_builder = record.split("## Carried inside the website builder only")[1].split("\n## ")[0]
        for title, name in (("**Vega**", "vega"), ("**Vega-Lite**", "vegaLite")):
            rows = [row for row in inside_the_builder.splitlines() if row.startswith("| " + title)]
            self.assertEqual(len(rows), 1, title)
            self.assertIn("| " + pins()[name]["value"] + " | BSD-3-Clause", rows[0])

    def test_everything_inside_the_two_files_is_recorded_with_its_notice(self):
        """The list is read from a rebuilt bundle and its comments
        (testdata/plot-engine/bundled.json says how). It names the versions it
        was read for, so moving a pin turns this red until it is read again."""
        bundled = json.loads((REPOSITORY / "scripts" / "testdata" / "plot-engine" / "bundled.json")
                             .read_text(encoding="utf-8"))
        for name, _, _, _, _ in ENGINES:
            self.assertEqual(bundled[name], pins()[name]["value"], "read what is inside the new file")
        rows = [row for row in text_of("THIRD_PARTY_LICENSES.md").splitlines()
                if row.startswith("| **Inside vega.min.js and vega-lite.min.js**")]
        self.assertEqual(len(rows), 1)
        notices = text_of("support", "figures", "NOTICES-vega.txt")
        for piece in bundled["packages"] + bundled["copied"]:
            name = piece["name"]
            if name == "vega" or name.startswith("vega-"):
                self.assertEqual(piece["licence"], "BSD-3-Clause", name)
                continue
            with self.subTest(name):
                whole_name = r"(?<![\w-])" + re.escape(name) + r"(?![\w-])"
                self.assertRegex(rows[0], whole_name)
                self.assertRegex(notices, whole_name)
                self.assertIn(piece["licence"], rows[0])

    def test_the_notices_travel_beside_the_engine_on_both_platforms(self):
        self.assertIn("\nCOPY support/figures/NOTICES-vega.txt /opt/vendor/vega/NOTICES-vega.txt\n", text_of("Dockerfile"))
        self.assertIn('Copy-Item (Join-Path $RepoRoot "support\\figures\\NOTICES-vega.txt") $vegaDir\n',
                      text_of("windows-app", "Vendor", "fetch-runtime.ps1"))
        notices = text_of("support", "figures", "NOTICES-vega.txt")
        for holder in ("Robert Penner", "Ariya Hidayat", "Copyright (c) 2013, Jason Davies"):
            self.assertIn(holder, notices)

    def test_no_class_website_is_given_the_engine(self):
        for engine in page_features.GATED_ASSETS:
            self.assertFalse(engine.lower().startswith("vega"), engine)


# Stand-ins for the two files, with the surface the loader uses.
STAND_IN_VEGA = """
(function (root) {
  root.vega = {
    version: "1.0.0",
    parse: function (spec) { return spec },
    View: function (spec, options) {
      this.toSVG = async function () {
        if (spec.outside) {
          try { await options.loader.load(spec.outside) } catch (error) { console.warn("Loading failed") }
        }
        if (spec.reach) {
          const found = []
          for (const name of ["fetch", "require", "process", "XMLHttpRequest"]) {
            if (typeof globalThis[name] !== "undefined") found.push(name)
          }
          if (found.length) throw new Error("the engine can reach " + found.join(", "))
        }
        return DRAWING
      }
    }
  }
})(globalThis)
"""
STAND_IN_VEGA_LITE = """
globalThis.vegaLite = { version: "2.0.0", compile: function (spec) {
  return { spec: { outside: spec.data.url || null, reach: true } }
} }
"""
GOOD_DRAWING = ("'<svg xmlns=\"http://www.w3.org/2000/svg\"><g class=\"mark-rect role-mark marks\">"
                "<path d=\"M0,0\"/><path d=\"M1,0\"/></g></svg>'")


def node_of_22_or_later():
    node = shutil.which("node")
    if node is None:
        return None
    try:
        said = subprocess.run([node, "--version"], capture_output=True, text=True, timeout=60).stdout
    except (OSError, subprocess.SubprocessError):
        return None
    version = re.match(r"v(\d+)\.", said)
    return node if version and int(version.group(1)) >= 22 else None


class LoaderTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.node = node_of_22_or_later()

    def setUp(self):
        if self.node is None:
            self.skipTest("no node 22 or later on PATH; verify.sh runs the real engine inside the image")
        self.folder = Path(tempfile.mkdtemp(prefix="plantoir-plot-engine-"))
        self.addCleanup(shutil.rmtree, self.folder, ignore_errors=True)

    def carry(self, vega: str, vega_lite: str = STAND_IN_VEGA_LITE) -> None:
        """An engine folder and a contract whose pins are its own bytes."""
        written = []
        for (name, _, file_name, _, _), text in zip(ENGINES, (vega, vega_lite)):
            data = text.encode("utf-8")
            (self.folder / file_name).write_bytes(data)
            written.append({"pin": name, "value": "1.0.0" if name == "vega" else "2.0.0",
                            "fileSha256": hashlib.sha256(data).hexdigest()})
        (self.folder / "toolchain.json").write_text(json.dumps({"pins": written}), encoding="utf-8")

    def smoke(self, engine=None, contract=None):
        return subprocess.run(
            [self.node, str(SMOKE), "--engine", str(engine or self.folder),
             "--toolchain", str(contract or self.folder / "toolchain.json")],
            capture_output=True, text=True, encoding="utf-8", timeout=120)

    def test_the_pinned_bytes_draw(self):
        self.carry(STAND_IN_VEGA.replace("DRAWING", GOOD_DRAWING))
        ran = self.smoke()
        self.assertEqual(ran.returncode, 0, ran.stdout + ran.stderr)
        self.assertTrue(ran.stdout.startswith("OK: "), ran.stdout)
        for _, _, file_name, _, _ in ENGINES:
            self.assertIn(hashlib.sha256((self.folder / file_name).read_bytes()).hexdigest(), ran.stdout)

    def test_a_changed_byte_is_refused_before_it_runs(self):
        for _, _, file_name, _, _ in ENGINES:
            with self.subTest(file_name):
                self.carry(STAND_IN_VEGA.replace("DRAWING", GOOD_DRAWING))
                (self.folder / file_name).write_text("throw new Error('it ran')", encoding="utf-8")
                ran = self.smoke()
                self.assertEqual(ran.returncode, 1, ran.stdout)
                self.assertIn(file_name + " is not the pinned file", ran.stdout)
                self.assertNotIn("it ran", ran.stdout + ran.stderr)

    def test_a_missing_file_is_said(self):
        self.carry(STAND_IN_VEGA.replace("DRAWING", GOOD_DRAWING))
        (self.folder / "vega-lite.min.js").unlink()
        ran = self.smoke()
        self.assertEqual(ran.returncode, 1, ran.stdout)
        self.assertIn("vega-lite.min.js", ran.stdout)

    def test_a_drawing_without_the_bars_fails(self):
        for drawing in ("''", "'<svg></svg>'", GOOD_DRAWING.replace('<path d="M1,0"/>', "")):
            with self.subTest(drawing):
                self.carry(STAND_IN_VEGA.replace("DRAWING", drawing))
                ran = self.smoke()
                self.assertEqual(ran.returncode, 1, ran.stdout)
                self.assertTrue(ran.stdout.startswith("FAIL: "), ran.stdout)

    def test_an_engine_that_ignores_the_refusal_fails(self):
        """An outside address: the loader refuses it, and the drawing is thrown
        away even though the engine carried on, as Vega does."""
        self.carry(STAND_IN_VEGA.replace("DRAWING", GOOD_DRAWING))
        program = (
            'import { loadPlotEngine, drawSvg } from ' + json.dumps((FIGURES / "plot-engine.mjs").as_uri()) + "\n"
            "const engine = loadPlotEngine(" + json.dumps(str(self.folder)) + ", null)\n"
            'try { await drawSvg(engine, { data: { url: "https://example.org/a.csv" } }); console.log("drew") }\n'
            "catch (error) { console.log(error.message) }\n")
        script = self.folder / "outside.mjs"
        script.write_text(program, encoding="utf-8")
        ran = subprocess.run([self.node, str(script)], capture_output=True, text=True, encoding="utf-8", timeout=120)
        self.assertEqual(ran.stdout.strip(), "the plot asked for https://example.org/a.csv", ran.stderr)

    def test_the_real_engine_draws(self):
        carried = toolchain_paths.VENDOR_DIR / "vega"
        if not (carried / "vega.min.js").is_file():
            self.skipTest(f"no Vega in {carried}; verify.sh runs it inside the image")
        ran = self.smoke(carried, CONTRACT)
        self.assertEqual(ran.returncode, 0, ran.stdout + ran.stderr)
        for name, _, _, _, _ in ENGINES:
            self.assertIn(pins()[name]["fileSha256"], ran.stdout)


if __name__ == "__main__":
    unittest.main()
