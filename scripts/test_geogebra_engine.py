#!/usr/bin/env python3
"""
GeoGebra's engine (#578, stage 1): scripts/geogebra_engine.py `adapt`, the
pin it is held to (contracts/toolchain.json -> pins -> geogebra), and the
Dockerfile layer that runs it.

The bundle is 33 MB, so these tests build a SMALL zip shaped like it - the
same folders, the same file names, GeoGebra's exact text in the two files the
replacements touch - and pass its own SHA-256. The real bundle is checked in
the image by verify.sh (the pinned file count, bytes and hashes). Set
PLANTOIR_GEOGEBRA_ZIP to a downloaded copy of the pinned zip to run the
real-bundle case here too.

Stdlib only, so Windows' PythonToolchainTests runs it as well. Run with:

    python3 scripts/test_geogebra_engine.py
"""
import hashlib
import json
import os
import re
import shutil
import subprocess
import tempfile
import unittest
import zipfile
from pathlib import Path

import geogebra_engine

REPO = Path(__file__).resolve().parent.parent
NOCACHE = "GeoGebra/" + geogebra_engine.NOCACHE
CACHE_JS = "GeoGebra/" + geogebra_engine.CACHE_JS


def the_pin() -> dict:
    data = json.loads((REPO / "contracts" / "toolchain.json").read_text(encoding="utf-8"))
    for pin in data["pins"]:
        if pin["pin"] == "geogebra":
            return pin
    raise AssertionError("contracts/toolchain.json has no geogebra pin")


def original_text(file: str) -> str:
    """A stand-in for GeoGebra's file: each original text once, between other code."""
    parts = ["function web3d(){var n=window;"]
    for name, _purpose, old, _new in geogebra_engine.REPLACEMENTS:
        if name == file:
            parts.append(old)
            parts.append(";var spacer=1;")
    parts.append("}")
    return "".join(parts)


def bundle_members(nocache: str = None, cache_js: str = None) -> dict:
    """Every kind of file the real bundle has, by its path in the zip."""
    members = {
        "README.txt": "GeoGebra Math Apps\n",
        "GeoGebra/deployggb.js": "/* deployggb */\n",
        "GeoGebra/HTML5/5.0/GeoGebra.html": "<html></html>\n",
        "GeoGebra/HTML5/5.0/css/bundles/bundle.css": "body{}\n",
        "GeoGebra/HTML5/5.0/css/fonts.css": "@font-face{}\n",
        "GeoGebra/HTML5/5.0/web/web.nocache.js": "/* web */\n",
        "GeoGebra/HTML5/5.0/webSimple/webSimple.nocache.js": "/* webSimple */\n",
        NOCACHE: nocache if nocache is not None else original_text(geogebra_engine.NOCACHE),
        CACHE_JS: cache_js if cache_js is not None else original_text(geogebra_engine.CACHE_JS),
        "GeoGebra/HTML5/5.0/web3d/web3d.nocache.mjs": "/* module */\n",
        "GeoGebra/HTML5/5.0/web3d/sworker-locked.js": "/* worker */\n",
        "GeoGebra/HTML5/5.0/web3d/clear.cache.gif": "GIF89a",
        "GeoGebra/HTML5/5.0/web3d/html/ggtcallback.html": "<html></html>\n",
        "GeoGebra/HTML5/5.0/web3d/js/Roboto.js": "/* font */\n",
        "GeoGebra/HTML5/5.0/web3d/js/properties_keys_fr.js": "/* fr */\n",
        "GeoGebra/HTML5/5.0/web3d/js/properties_keys_de.js": "/* de */\n",
        "GeoGebra/HTML5/5.0/web3d/deferredjs/29EB0586CD5B749E221F6BB019F1B206/1.cache.js": "/* cas */\n",
        "GeoGebra/HTML5/5.0/web3d/fonts/latin/jlm_cmr10.js": "/* cmr10 */\n",
    }
    return members


KEPT = [
    "HTML5/5.0/css/bundles/bundle.css",
    "HTML5/5.0/css/fonts.css",
    "HTML5/5.0/web3d/29EB0586CD5B749E221F6BB019F1B206.cache.js",
    "HTML5/5.0/web3d/clear.cache.gif",
    "HTML5/5.0/web3d/deferredjs/29EB0586CD5B749E221F6BB019F1B206/1.cache.js",
    "HTML5/5.0/web3d/fonts/latin/jlm_cmr10.js",
    "HTML5/5.0/web3d/js/Roboto.js",
    "HTML5/5.0/web3d/web3d.nocache.js",
    "README.txt",
    "deployggb.js",
]


class EngineTestCase(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp(prefix="plantoir-geogebra-engine-"))
        self.out = self.folder / "vendor" / "geogebra"

    def tearDown(self):
        shutil.rmtree(self.folder, ignore_errors=True)

    def make_zip(self, members: dict, name: str = "bundle.zip") -> Path:
        path = self.folder / name
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as bundle:
            for member, text in members.items():
                bundle.writestr(member, text)
        return path

    def adapt(self, zip_path: Path):
        digest = hashlib.sha256(zip_path.read_bytes()).hexdigest()
        return geogebra_engine.adapt(zip_path, self.out, expected_sha256=digest)

    def files_written(self) -> list:
        # Sorted as STRINGS, the way the expected lists are: sorting the Path
        # objects is case-insensitive on Windows (WindowsPath compares
        # case-folded), which put 'deployggb.js' before 'HTML5/...' and
        # failed two tests there with every byte right (#687).
        found = []
        if self.out.exists():
            for path in self.out.rglob("*"):
                if path.is_file():
                    found.append(path.relative_to(self.out).as_posix())
        return sorted(found)

    def assert_nothing_written(self):
        self.assertFalse(self.out.exists(), "a refusal wrote the engine folder")
        leftovers = []
        if (self.folder / "vendor").exists():
            for path in (self.folder / "vendor").iterdir():
                leftovers.append(path.name)
        self.assertEqual(leftovers, [], "a refusal left a staging folder behind")


class AdaptTests(EngineTestCase):

    def test_keeps_exactly_the_web3d_codebase_its_styles_and_the_loader(self):
        outcome = self.adapt(self.make_zip(bundle_members()))
        self.assertEqual(self.files_written(), sorted(KEPT))
        self.assertEqual(outcome["files"], len(KEPT))
        self.assertEqual(outcome["removedLanguages"], 2)
        total = 0
        for relative in KEPT:
            total += (self.out / relative).stat().st_size
        self.assertEqual(outcome["bytes"], total)

    def test_every_replacement_is_made_and_geogebras_own_text_is_gone(self):
        self.adapt(self.make_zip(bundle_members()))
        for file, purpose, old, new in geogebra_engine.REPLACEMENTS:
            with self.subTest(purpose=purpose):
                text = (self.out / file).read_text(encoding="utf-8")
                self.assertEqual(text.count(old), 0)
                self.assertEqual(text.count(new), 1)

    def test_there_are_six_replacements_in_the_two_files_the_pin_hashes(self):
        self.assertEqual(len(geogebra_engine.REPLACEMENTS), 6)
        files = set()
        for file, _purpose, old, new in geogebra_engine.REPLACEMENTS:
            files.add(file)
            self.assertNotEqual(old, new)
            self.assertNotIn(old, new, "a replacement that still contains the original would match again")
        self.assertEqual(files, {geogebra_engine.NOCACHE, geogebra_engine.CACHE_JS})
        self.assertTrue(files <= set(the_pin()["files"]))

    def test_the_loaders_frame_goes_under_html_not_body(self):
        self.adapt(self.make_zip(bundle_members()))
        text = (self.out / geogebra_engine.NOCACHE).read_text(encoding="utf-8")
        self.assertIn("o.documentElement.appendChild(a)", text)
        self.assertNotIn("o.body.appendChild(a)", text)

    def test_a_replacement_whose_text_is_missing_refuses_and_writes_nothing(self):
        for file, purpose, old, _new in geogebra_engine.REPLACEMENTS:
            with self.subTest(purpose=purpose):
                members = bundle_members()
                key = "GeoGebra/" + file
                members[key] = members[key].replace(old, "/* changed upstream */")
                with self.assertRaises(geogebra_engine.Refusal) as caught:
                    self.adapt(self.make_zip(members))
                self.assertIn("found it 0 time(s)", str(caught.exception))
                self.assert_nothing_written()

    def test_a_replacement_whose_text_appears_twice_refuses_and_writes_nothing(self):
        for file, purpose, old, _new in geogebra_engine.REPLACEMENTS:
            with self.subTest(purpose=purpose):
                members = bundle_members()
                key = "GeoGebra/" + file
                members[key] = members[key] + ";" + old
                with self.assertRaises(geogebra_engine.Refusal) as caught:
                    self.adapt(self.make_zip(members))
                self.assertIn("found it 2 time(s)", str(caught.exception))
                self.assert_nothing_written()

    def test_a_zip_that_is_not_the_pinned_one_refuses_and_writes_nothing(self):
        bundle = self.make_zip(bundle_members())
        with self.assertRaises(geogebra_engine.Refusal) as caught:
            geogebra_engine.adapt(bundle, self.out)
        self.assertIn(geogebra_engine.ZIP_SHA256, str(caught.exception))
        self.assert_nothing_written()

    def test_a_bundle_without_one_of_the_two_files_refuses(self):
        members = bundle_members()
        del members[CACHE_JS]
        with self.assertRaises(geogebra_engine.Refusal):
            self.adapt(self.make_zip(members))
        self.assert_nothing_written()

    def test_a_member_that_climbs_out_of_the_folder_refuses(self):
        members = bundle_members()
        members["GeoGebra/HTML5/5.0/css/../../../../escape.js"] = "/* out */\n"
        with self.assertRaises(geogebra_engine.Refusal):
            self.adapt(self.make_zip(members))
        self.assert_nothing_written()
        self.assertFalse((self.folder / "escape.js").exists())

    def test_running_again_replaces_the_folder_whole(self):
        self.adapt(self.make_zip(bundle_members()))
        (self.out / "stale.js").write_text("left from an older version\n", encoding="utf-8")
        self.adapt(self.make_zip(bundle_members(), name="again.zip"))
        self.assertEqual(self.files_written(), sorted(KEPT))
        self.assertEqual(sorted(path.name for path in (self.folder / "vendor").iterdir()), ["geogebra"])

    def test_a_refusal_leaves_an_earlier_good_copy_alone(self):
        self.adapt(self.make_zip(bundle_members()))
        before = self.files_written()
        members = bundle_members()
        members[NOCACHE] = "/* nothing to replace */"
        with self.assertRaises(geogebra_engine.Refusal):
            self.adapt(self.make_zip(members, name="bad.zip"))
        self.assertEqual(self.files_written(), before)

    def test_the_readme_names_the_version_the_attribution_and_what_changed(self):
        self.adapt(self.make_zip(bundle_members()))
        readme = (self.out / "README.txt").read_text(encoding="utf-8")
        self.assertIn(geogebra_engine.VERSION, readme)
        self.assertIn("Made with GeoGebra", readme)
        self.assertIn("https://www.geogebra.org", readme)
        self.assertIn("NON-COMMERCIAL", readme)
        self.assertIn("2 language files", readme)
        self.assertIn(geogebra_engine.ZIP_SHA256, readme)
        for number in range(1, 7):
            self.assertIn(f"  {number}. ", readme)
        # The changes rest on the EUPL (the source code's licence), with a
        # pointer to GeoGebra's source - not on the Materials clause's
        # "modify" (stage-1 review, 2026-10-24).
        self.assertIn("EUPL 1.2", readme)
        self.assertIn("modifications made, and redistributed, under the", readme)
        self.assertIn("https://github.com/geogebra/geogebra", readme)

    @unittest.skipUnless(os.name == "posix", "a Windows directory reports 0o777 to CPython, so the mode means nothing there")
    def test_the_folder_is_readable_by_everyone_not_only_its_maker(self):
        # mkdtemp makes 0700, and a rename keeps it; the site build may run as
        # another user (stage-1 review, 2026-10-24).
        self.adapt(self.make_zip(bundle_members()))
        self.assertEqual(self.out.stat().st_mode & 0o777, 0o755)

    def test_the_command_line_refuses_in_one_plain_line(self):
        bundle = self.make_zip(bundle_members())
        self.assertEqual(geogebra_engine.main(["geogebra_engine.py", "adapt", str(bundle), str(self.out)]), 1)
        self.assertEqual(geogebra_engine.main(["geogebra_engine.py"]), 2)
        self.assertEqual(geogebra_engine.main(["geogebra_engine.py", "version"]), 0)
        self.assert_nothing_written()


class RealBundleTests(EngineTestCase):
    """The pinned zip itself, when a downloaded copy is named. verify.sh checks the image either way."""

    def test_the_pinned_zip_gives_exactly_the_pinned_files(self):
        named = os.environ.get("PLANTOIR_GEOGEBRA_ZIP", "").strip()
        if not named:
            self.skipTest("PLANTOIR_GEOGEBRA_ZIP is not set")
        pin = the_pin()
        outcome = geogebra_engine.adapt(Path(named), self.out)
        self.assertEqual(outcome["files"], pin["fileCount"])
        self.assertEqual(outcome["bytes"], pin["bytes"])
        self.assertEqual(outcome["removedLanguages"], 83)
        for relative, digest in pin["files"].items():
            self.assertEqual(geogebra_engine.sha256_of(self.out / relative), digest, relative)


def the_layer(dockerfile: str) -> str:
    """The Dockerfile's GeoGebra layer, from its first ARG to the blank line after it."""
    layer = dockerfile[dockerfile.index("ARG GEOGEBRA_VERSION="):]
    return layer[:layer.index("\n\n")]


@unittest.skipUnless(os.name == "posix", "the layer is a shell command, run in the website builder's Linux")
class SourcesTests(unittest.TestCase):
    """
    The Dockerfile's own command, run here with stand-ins for curl, sha256sum
    and python3 and no network: which addresses are asked, in what order, and
    what is accepted.
    """

    RIGHT = "the pinned zip"

    def run_the_layer(self, answers: dict):
        """
        `answers` is what each address gives (by its place, 0 to 2): text, or
        nothing at all. Answers (exit code, addresses asked, text adapted or None).
        """
        pin = the_pin()
        folder = Path(tempfile.mkdtemp(prefix="plantoir-geogebra-sources-"))
        self.addCleanup(shutil.rmtree, folder, ignore_errors=True)
        bin_folder = folder / "bin"
        bin_folder.mkdir()
        served = folder / "served"
        served.mkdir()
        for place, text in answers.items():
            (served / str(place)).write_text(text, encoding="utf-8")
        cases = []
        for place, url in enumerate(pin["urls"]):
            cases.append(f"  '{url}') place={place} ;;")
        self.stand_in(bin_folder / "curl", [
            'for word in "$@"; do last="$word"; done',
            'case "$last" in', *cases, "  *) exit 3 ;;", "esac",
            f'echo "$place" >> "{folder}/asked"',
            f'[ -f "{served}/$place" ] || exit 28',
            f'cp "{served}/$place" "{folder}/ggb.zip"',
        ])
        self.stand_in(bin_folder / "sha256sum", [
            "read -r digest file",
            f'[ "$digest" = "{pin["sha256"]}" ] && [ "$(cat "$file")" = "{self.RIGHT}" ]',
        ])
        self.stand_in(bin_folder / "python3", [
            f'if [ "$2" = version ]; then echo "{pin["value"]}"; exit 0; fi',
            f'cp "$3" "{folder}/adapted"',
        ])
        layer = the_layer((REPO / "Dockerfile").read_text(encoding="utf-8"))
        lines = []
        for line in layer.split("\n"):
            if line.startswith("ARG "):
                lines.append(line[len("ARG "):])
        command = layer[layer.index("\nRUN ") + len("\nRUN "):]
        script = "\n".join(lines) + "\n" + command.replace("/tmp/", f"{folder}/") + "\n"
        environment = {"PATH": f"{bin_folder}:/usr/bin:/bin"}
        ran = subprocess.run(["/bin/sh", "-c", script], env=environment, capture_output=True, text=True)
        asked = []
        if (folder / "asked").exists():
            for line in (folder / "asked").read_text(encoding="utf-8").split():
                asked.append(int(line))
        adapted = None
        if (folder / "adapted").exists():
            adapted = (folder / "adapted").read_text(encoding="utf-8")
        return ran.returncode, asked, adapted

    def stand_in(self, path: Path, lines: list):
        path.write_text("#!/bin/sh\n" + "\n".join(lines) + "\n", encoding="utf-8")
        path.chmod(0o755)

    def test_the_first_address_that_answers_is_the_only_one_used(self):
        self.assertEqual(self.run_the_layer({0: self.RIGHT, 1: self.RIGHT, 2: self.RIGHT}), (0, [0], self.RIGHT))

    def test_github_is_asked_when_geogebra_does_not_answer(self):
        self.assertEqual(self.run_the_layer({1: self.RIGHT, 2: self.RIGHT}), (0, [0, 1], self.RIGHT))

    def test_plantoir_app_is_asked_when_neither_of_the_others_answers(self):
        self.assertEqual(self.run_the_layer({2: self.RIGHT}), (0, [0, 1, 2], self.RIGHT))

    def test_an_address_that_gives_another_file_is_passed_over(self):
        # A school's sign-in page, answered 200 in the zip's place.
        self.assertEqual(self.run_the_layer({0: "sign in", 1: "sign in", 2: self.RIGHT}),
                         (0, [0, 1, 2], self.RIGHT))

    def test_another_file_from_every_address_stops_the_layer(self):
        code, asked, adapted = self.run_the_layer({0: "sign in", 1: "sign in", 2: "sign in"})
        self.assertNotEqual(code, 0)
        self.assertEqual(asked, [0, 1, 2])
        self.assertIsNone(adapted)

    def test_no_answer_from_any_address_stops_the_layer(self):
        code, asked, adapted = self.run_the_layer({})
        self.assertNotEqual(code, 0)
        self.assertEqual(asked, [0, 1, 2])
        self.assertIsNone(adapted)


class PinTests(unittest.TestCase):
    """The script, the contract and the Dockerfile name one bundle."""

    def setUp(self):
        self.pin = the_pin()
        self.dockerfile = (REPO / "Dockerfile").read_text(encoding="utf-8")

    def test_the_script_carries_the_pins_version_and_hash(self):
        self.assertEqual(geogebra_engine.VERSION, self.pin["value"])
        self.assertEqual(geogebra_engine.ZIP_SHA256, self.pin["sha256"])
        self.assertEqual(geogebra_engine.ZIP_NAME,
                         "geogebra-math-apps-bundle-" + self.pin["value"].replace(".", "-") + ".zip")

    def test_the_three_addresses_name_the_same_zip_in_the_order_they_are_tried(self):
        urls = self.pin["urls"]
        self.assertEqual(len(urls), 3)
        self.assertTrue(urls[0].startswith("https://download.geogebra.org/"))
        # plantoir.app last, for its bandwidth (#1273, ruling 382).
        self.assertTrue(urls[2].startswith("https://plantoir.app/mirror/"))
        self.assertEqual(urls[1], "https://github.com/russellgordon/plantoir/releases/download/mirror-geogebra-"
                         + self.pin["value"] + "/" + geogebra_engine.ZIP_NAME)
        for url in urls:
            self.assertTrue(url.endswith("/" + geogebra_engine.ZIP_NAME), url)

    def test_the_github_copy_can_never_be_taken_for_a_version_of_plantoir(self):
        # Every version's tag is `v<number>`, and plantoir.app's download cards
        # follow releases/latest (#1231): the address names its own release, by
        # a tag of another shape, and never asks for the latest.
        address = self.pin["urls"][1]
        tag = address.split("/releases/download/")[1].split("/")[0]
        self.assertFalse(tag.startswith("v"), tag)
        self.assertNotIn("/latest/", address)
        # The next cut finds the last version by its tag, and must pass over this one.
        cut = (REPO / ".claude" / "skills" / "cut-release" / "SKILL.md").read_text(encoding="utf-8")
        self.assertIn("git describe --tags --abbrev=0 --match 'v[0-9]*'", cut)

    def test_the_dockerfile_names_the_three_addresses_in_order_and_one_hash(self):
        self.assertIn(self.pin["dockerfileContains"], self.dockerfile)
        for name, url in zip(("GEOGEBRA_URL", "GEOGEBRA_GITHUB", "GEOGEBRA_MIRROR"), self.pin["urls"]):
            self.assertIn(f"ARG {name}={url}\n", self.dockerfile)
        self.assertEqual(self.dockerfile.count(self.pin["sha256"] + "  /tmp/ggb.zip\" | sha256sum -c -"), 1)
        layer = the_layer(self.dockerfile)
        self.assertIn('for address in "$GEOGEBRA_URL" "$GEOGEBRA_GITHUB" "$GEOGEBRA_MIRROR"; do', layer)
        self.assertLess(layer.index("sha256sum -c -"),
                        layer.index("geogebra_engine.py adapt /tmp/ggb.zip /opt/vendor/geogebra"))
        self.assertEqual(len(re.findall(r"--retry \d+ --retry-all-errors", layer)), 1)

    @unittest.skipUnless((REPO / "windows-app" / "Vendor" / "fetch-runtime.ps1").is_file(), "no Windows app here")
    def test_windows_asks_the_three_addresses_in_the_same_order(self):
        """Read, not run: ToolchainContractTests reads it on Windows too."""
        text = (REPO / "windows-app" / "Vendor" / "fetch-runtime.ps1").read_text(encoding="utf-8-sig")
        names = ("$GeogebraUrl", "$GeogebraGitHubUrl", "$GeogebraMirrorUrl")
        for name, url in zip(names, self.pin["urls"]):
            self.assertRegex(text, "(?m)^" + re.escape(name) + r'\s*=\s*"' + re.escape(url) + '"')
        self.assertIn("foreach ($ggbAddress in @(" + ", ".join(names) + "))", text)

    def test_the_layer_comes_after_the_certificate_store_and_before_the_scripts(self):
        layer = self.dockerfile.index("ARG GEOGEBRA_VERSION=")
        self.assertLess(self.dockerfile.index("ge 20250419+deb13u1"), layer)
        self.assertLess(layer, self.dockerfile.index("COPY scripts/toolchain_paths.py"))

    def test_the_pinned_files_are_the_two_changed_files_and_the_loader(self):
        self.assertEqual(sorted(self.pin["files"]), sorted([
            "deployggb.js", geogebra_engine.NOCACHE, geogebra_engine.CACHE_JS]))
        for digest in self.pin["files"].values():
            self.assertRegex(digest, r"^[0-9a-f]{64}$")


if __name__ == "__main__":
    unittest.main()
