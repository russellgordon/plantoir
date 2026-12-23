#!/usr/bin/env python3
"""
Small changes build_site.py makes to a section's own copy of Quartz
v4.5.0, on every build, so a section made by a released version gets them too:

- #1058 a bulleted list or checklist shown from another page keeps the indent
  it has on its own page (`patch_embedded_list_indent`, styles/base.scss).

What the site makes of them is checked where Quartz is: the list's place on
the page in browser-checks/task_boxes.mjs.

Stdlib only, so Windows' PythonToolchainTests discovers and runs it too.

Run with:

    python3 scripts/test_embeds_and_watcher.py
"""
import contextlib
import io
import shutil
import tempfile
import unittest
from pathlib import Path

import build_site

REPOSITORY = Path(__file__).resolve().parent.parent

# Read from the image's own Quartz v4.5.0, 2026-12-22.
STOCK_BASE_SCSS = '''ul.overflow,
ol.overflow {
  max-height: 400px;
}

.transclude {
  ul {
    padding-left: 1rem;
  }
}

.katex-display {
  overflow-x: auto;
}
'''

class OneFilePatch(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp(prefix="embeds-and-watcher-"))
        self.file = self.folder / "quartz-file"

    def tearDown(self):
        shutil.rmtree(self.folder, ignore_errors=True)

    def patched(self, patch, text):
        """What `patch` leaves of `text`, its answer, and what it printed."""
        self.file.write_bytes(text.encode("utf-8"))
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            answer = patch(self.file)
        return self.file.read_bytes().decode("utf-8"), answer, printed.getvalue()

    def assert_made_once_and_only_where_it_fits(self, patch, stock):
        once, answer, _ = self.patched(patch, stock)
        self.assertTrue(answer)
        self.assertNotEqual(once, stock)
        twice, answer, _ = self.patched(patch, once)
        self.assertTrue(answer)
        self.assertEqual(twice, once)
        other, answer, said = self.patched(patch, "/* another shape */\n")
        self.assertFalse(answer)
        self.assertEqual(other, "/* another shape */\n")
        self.assertIn("⚠️", said)
        self.file.unlink()
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertFalse(patch(self.file))


class EmbeddedListIndentTests(OneFilePatch):

    def test_a_list_in_an_embed_no_longer_has_quartzs_smaller_indent(self):
        text, _, _ = self.patched(build_site.patch_embedded_list_indent, STOCK_BASE_SCSS)
        rule = text[text.index(".transclude {"):text.index(".katex-display")]
        self.assertNotIn("padding-left: 1rem", rule)
        self.assertIn("padding-left: revert;", rule)
        # Nothing else in the file is touched.
        self.assertTrue(text.startswith(STOCK_BASE_SCSS[:STOCK_BASE_SCSS.index(".transclude {")]))
        self.assertTrue(text.endswith(STOCK_BASE_SCSS[STOCK_BASE_SCSS.index("\n.katex-display"):]))

    def test_made_once_and_only_where_it_fits(self):
        self.assert_made_once_and_only_where_it_fits(build_site.patch_embedded_list_indent, STOCK_BASE_SCSS)


class WiringTests(unittest.TestCase):

    def test_every_build_makes_the_changes(self):
        # In the part of build_section that runs on EVERY build: after the
        # block that only a new or fully rebuilt section goes through.
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        always = source.index("    install_quartz_additions(output_dir)\n")
        for call in ('patch_embedded_list_indent(output_dir / "quartz" / "styles" / "base.scss")',):
            self.assertEqual(source.count("\n    " + call), 1, call)
            self.assertGreater(source.index("\n    " + call), always, call)


if __name__ == "__main__":
    unittest.main()
