#!/usr/bin/env python3
"""
The recipe that makes a site's copy of three.js (scripts/models_engine.py,
#691) over a small stand-in package, and its literals against
contracts/toolchain.json -> pins -> three and the Dockerfile. No network: the
real package is adapted by the image build, and verify.sh holds the image's
files to the pin's hashes.
"""

import contextlib
import hashlib
import io
import json
import re
import stat
import sys
import tarfile
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import models_engine as engine  # noqa: E402

REPOSITORY = HERE.parent


def pin() -> dict:
    toolchain = json.loads((REPOSITORY / "contracts" / "toolchain.json").read_text(encoding="utf-8"))
    for one in toolchain["pins"]:
        if one["pin"] == "three":
            return one
    raise AssertionError("toolchain.json has no pin called three")


def stand_in(leave_out=None, twice=None) -> bytes:
    """A package holding each kept file, with each address it must change."""
    data = io.BytesIO()
    with tarfile.open(fileobj=data, mode="w:gz") as package:
        for inside, name in engine.KEPT + (("package/examples/jsm/loaders/DRACOLoader.js", "DRACOLoader.js"),):
            if name == leave_out:
                continue
            lines = [f"// {name}"]
            for file, old, _ in engine.REPLACEMENTS:
                if file == name:
                    lines.append(old)
                    if name == twice:
                        lines.append(old)
            content = ("\n".join(lines) + "\n").encode("utf-8")
            member = tarfile.TarInfo(inside)
            member.size = len(content)
            package.addfile(member, io.BytesIO(content))
    return data.getvalue()


class RecipeTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.out = self.root / "vendor" / "three"

    def adapt(self, data, sha256=None):
        package = self.root / "three.tgz"
        package.write_bytes(data)
        return engine.adapt(package, self.out, sha256 or hashlib.sha256(data).hexdigest())

    def test_it_keeps_the_files_side_by_side_with_their_licence(self):
        outcome = self.adapt(stand_in())
        names = sorted(path.name for path in self.out.iterdir())
        self.assertEqual(names, sorted([name for _, name in engine.KEPT] + ["README.txt"]))
        self.assertEqual(outcome["files"], len(names))
        self.assertEqual(outcome["bytes"], sum(path.stat().st_size for path in self.out.iterdir()))
        for path in self.out.glob("*.js"):
            text = path.read_text(encoding="utf-8")
            self.assertNotIn("from 'three'", text, path.name)
            self.assertNotIn("../", text, path.name)
            self.assertNotIn("https://", text, path.name)
        self.assertIn(engine.VERSION, (self.out / "README.txt").read_text(encoding="utf-8"))

    @unittest.skipIf(sys.platform == "win32", "file modes are not Windows'")
    def test_another_user_can_read_the_folder(self):
        self.adapt(stand_in())
        self.assertEqual(stat.S_IMODE(self.out.stat().st_mode), 0o755)

    def test_a_refusal_writes_nothing_and_leaves_what_was_there(self):
        self.out.mkdir(parents=True)
        (self.out / "before.txt").write_text("before")
        for name, data, sha256 in (("another file", stand_in(), "0" * 64),
                                   ("a file is gone", stand_in(leave_out="OrbitControls.js"), None),
                                   ("an address twice", stand_in(twice="STLLoader.js"), None)):
            with self.subTest(name):
                with self.assertRaises(engine.Refusal):
                    self.adapt(data, sha256)
                self.assertEqual([path.name for path in self.out.iterdir()], ["before.txt"])
                self.assertEqual([path.name for path in self.out.parent.iterdir()], ["three"])

    def test_a_new_copy_takes_the_old_ones_place_whole(self):
        self.out.mkdir(parents=True)
        (self.out / "before.txt").write_text("before")
        self.adapt(stand_in())
        self.assertFalse((self.out / "before.txt").exists())
        self.assertEqual([path.name for path in self.out.parent.iterdir()], ["three"])

    def test_the_command_says_it_refused(self):
        package = self.root / "three.tgz"
        package.write_bytes(stand_in())
        with contextlib.redirect_stderr(io.StringIO()) as said:
            code = engine.main(["models_engine.py", "adapt", str(package), str(self.out)])
        self.assertEqual(code, 1)
        self.assertIn("not the pinned", said.getvalue())
        self.assertFalse(self.out.exists())


class PinTests(unittest.TestCase):
    def test_the_recipe_and_the_pin_agree(self):
        three = pin()
        self.assertEqual((engine.VERSION, engine.TGZ_SHA256), (three["value"], three["sha256"]))
        self.assertTrue(engine.SOURCE.endswith(three["dockerfileContains"]))
        modules = sorted(name for _, name in engine.KEPT if name.endswith(".js"))
        self.assertEqual(sorted(three["files"]), modules)
        self.assertEqual(three["fileCount"], len(engine.KEPT) + 1)

    def test_the_dockerfile_checks_the_same_package_and_version(self):
        dockerfile = (REPOSITORY / "Dockerfile").read_text(encoding="utf-8")
        self.assertIn(f'{engine.TGZ_SHA256}  /tmp/three.tgz" | sha256sum -c -', dockerfile)
        self.assertIn(f'models_engine.py version)" = "{engine.VERSION}"', dockerfile)

    def test_windows_fetches_the_same_package(self):
        recipe = (REPOSITORY / "windows-app" / "Vendor" / "fetch-runtime.ps1").read_text(encoding="utf-8-sig")
        self.assertRegex(recipe, re.escape('$ThreeTgzSha256') + r'\s*=\s*"' + engine.TGZ_SHA256 + '"')
        self.assertIn("scripts\\models_engine.py", recipe)

    def test_the_files_a_site_carries_are_the_contracts(self):
        rules = json.loads((REPOSITORY / "contracts" / "shared-rules.json").read_text(encoding="utf-8"))
        ours = [path.name for path in (REPOSITORY / "support" / "gated" / "three").iterdir()]
        carried = [name for _, name in engine.KEPT] + ["README.txt"] + ours
        self.assertEqual(sorted(carried), sorted(rules["modelFences"]["viewer"]["files"]))


if __name__ == "__main__":
    unittest.main()
