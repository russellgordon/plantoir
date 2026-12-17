#!/usr/bin/env python3
"""
The same page builds to the same bytes: the side lists' labels (#1085 F1).

Quartz v4.5.0's OverflowList gave each overflow list (the Explorer, a page's
Table of Contents, Backlinks) a fresh random id on every build, so every page
changed even when nothing was edited, and every publish sent every page. The
old fix wrote one fixed id, "j8p48f", into the scaffold, which made three
lists on one page share a label (`getElementById` finds only the first, so
the Table of Contents' and Backlinks' fade stopped working) and reached only a
running container, never the image.

`build_site.patch_overflow_list_ids` is now the one place that makes the
change. It gives each list a label from a counter that runs when the site's
components are made (`overflow-1`, `overflow-2`, ...), never from chance and
never while a page is drawn, so the labels cannot depend on which pages are
built or in what order. It runs on every build over the section's own copy
(so a scaffold copied before this change heals itself), in the Dockerfile
over /opt/quartz, and in fetch-runtime.ps1 over the Windows runtime.

Stdlib only, so Windows' PythonToolchainTests discovers and runs it too.

Run with:

    python3 scripts/test_overflow_list_ids.py
"""
import contextlib
import io
import re
import shutil
import tempfile
import unittest
from pathlib import Path

import build_site

REPOSITORY = Path(__file__).resolve().parent.parent

# Quartz v4.5.0's quartz/components/OverflowList.tsx, as cloned by the
# Dockerfile and fetch-runtime.ps1 (read from the image, 2026-12-17).
STOCK_OVERFLOW_LIST = '''import { JSX } from "preact"
import { randomIdNonSecure } from "../util/random"

const OverflowList = ({
  children,
  ...props
}: JSX.HTMLAttributes<HTMLUListElement> & { id: string }) => {
  return (
    <ul {...props} class={[props.class, "overflow"].filter(Boolean).join(" ")} id={props.id}>
      {children}
      <li class="overflow-end" />
    </ul>
  )
}

export default () => {
  const id = randomIdNonSecure()

  return {
    OverflowList: (props: JSX.HTMLAttributes<HTMLUListElement>) => (
      <OverflowList {...props} id={id} />
    ),
    overflowListAfterDOMLoaded: `
document.addEventListener("nav", (e) => {
  const ul = document.getElementById("${id}")
  if (!ul) return
})
`,
  }
}
'''

# What setup_course.ensure_quartz_overflowlist_static_id left in a scaffold
# made by a released version: one fixed id for every list.
OLD_FIXED_ID_OVERFLOW_LIST = STOCK_OVERFLOW_LIST.replace(
    "const id = randomIdNonSecure()", 'const id = "j8p48f"')


def read_text(path):
    with open(path, encoding="utf-8") as handle:
        return handle.read()


def write_text(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


def the_factory_body(text):
    """The default export's body, up to the object it returns."""
    start = text.index("export default () => {")
    end = text.index("return {", start)
    return text[start:end]


class OverflowListIdTests(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp(prefix="overflow-ids-"))
        self.tsx = self.folder / "OverflowList.tsx"

    def tearDown(self):
        shutil.rmtree(self.folder, ignore_errors=True)

    def patch(self):
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            result = build_site.patch_overflow_list_ids(self.tsx)
        return result, printed.getvalue()

    def test_a_stock_list_gets_its_label_from_a_counter_not_from_chance(self):
        write_text(self.tsx, STOCK_OVERFLOW_LIST)
        result, _ = self.patch()
        text = read_text(self.tsx)
        self.assertTrue(result)
        self.assertNotIn("randomIdNonSecure()", text)
        self.assertIn(build_site.OVERFLOW_LIST_IDS_MARKER, text)
        # The counter lives at the module's top level, once.
        self.assertEqual(len(re.findall(r"^let overflowListCount = 0$", text, re.MULTILINE)), 1)
        # It moves when a list is MADE (the factory, called as the site's
        # components are made), never while a page is drawn.
        factory = the_factory_body(text)
        self.assertIn("overflowListCount += 1", factory)
        self.assertIn("const id = `overflow-${overflowListCount}`", factory)
        drawn = text[text.index("return {"):]
        self.assertNotIn("overflowListCount", drawn)

    def test_each_list_on_a_page_has_its_own_label(self):
        write_text(self.tsx, STOCK_OVERFLOW_LIST)
        self.patch()
        text = read_text(self.tsx)
        self.assertNotIn('"j8p48f"', text)
        self.assertNotRegex(text, r'const id = "[^"]*"')

    def test_a_scaffold_with_the_old_fixed_label_is_brought_up_to_date(self):
        write_text(self.tsx, OLD_FIXED_ID_OVERFLOW_LIST)
        result, _ = self.patch()
        text = read_text(self.tsx)
        self.assertTrue(result)
        self.assertNotIn("j8p48f", text)
        self.assertIn("const id = `overflow-${overflowListCount}`", the_factory_body(text))

    def test_a_second_pass_changes_nothing(self):
        write_text(self.tsx, STOCK_OVERFLOW_LIST)
        self.patch()
        once = self.tsx.read_bytes()
        result, _ = self.patch()
        self.assertTrue(result)
        self.assertEqual(self.tsx.read_bytes(), once)

    def test_a_file_of_another_shape_is_left_alone_and_said(self):
        other = "export default () => ({ OverflowList: () => null })\n"
        write_text(self.tsx, other)
        result, printed = self.patch()
        self.assertFalse(result)
        self.assertEqual(read_text(self.tsx), other)
        self.assertIn("OverflowList.tsx", printed)

    def test_a_missing_file_is_said(self):
        result, printed = self.patch()
        self.assertFalse(result)
        self.assertIn("OverflowList.tsx", printed)


class OnePlaceMakesTheChangeTests(unittest.TestCase):

    def test_every_build_patches_the_sections_own_copy(self):
        # After the full-rebuild branch, so a reused /tmp/quartz-builds copy
        # (or a Windows build folder) made before this change heals itself.
        source = read_text(REPOSITORY / "scripts" / "build_site.py")
        reused = source.index('print(f"♻️ Reusing existing (hidden) output directory: {output_dir}")')
        call = source.index(
            'patch_overflow_list_ids(output_dir / "quartz" / "components" / "OverflowList.tsx")')
        self.assertGreater(call, reused)

    def test_the_mac_image_bakes_it_with_the_same_function(self):
        dockerfile = read_text(REPOSITORY / "Dockerfile")
        self.assertIn("build_site.patch_overflow_list_ids(", dockerfile)
        self.assertIn(build_site.OVERFLOW_LIST_IDS_MARKER, dockerfile)

    def test_the_windows_runtime_bakes_it_with_the_same_function(self):
        script = read_text(REPOSITORY / "windows-app" / "Vendor" / "fetch-runtime.ps1")
        self.assertIn("build_site.patch_overflow_list_ids(", script)
        self.assertIn(build_site.OVERFLOW_LIST_IDS_MARKER, script)
        self.assertNotIn("ensure_quartz_overflowlist_static_id", script)

    def test_setup_no_longer_writes_a_fixed_label(self):
        source = read_text(REPOSITORY / "scripts" / "setup_course.py")
        self.assertNotIn("ensure_quartz_overflowlist_static_id", source)
        self.assertNotIn("j8p48f", source)


if __name__ == "__main__":
    unittest.main()
