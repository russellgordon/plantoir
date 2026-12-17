#!/usr/bin/env python3
"""
The lists of pages in a steady order, the Curriculum list by name (#1085 F2, #1086).

The dates themselves are test_steady_dates.py's, which runs in the image.

A page with no date of its own was dated by Quartz from the birth of the
build's copy, the time of the build, so it changed on every build and every
publish sent it again, with every list and tag page that sorts by date. Now:

- A page reached from a class only through another page, with no date of its
  own, takes the first day of class, as its neighbours do; one with its own
  date keeps it; one a class links to directly keeps the class's (#275, #276).
- A page still without a date at the end takes the day the teacher last
  changed it, read from the teacher's own file (from the build's copy only when
  no source is recorded). Only the build's copy is written, never the
  teacher's page.
- The list on a curriculum folder's page, and on a folder inside one, is in
  order of name, numbers as numbers (A1, A1.1, ..., A1.9, A1.10, A2), whatever
  the dates (Round 32: "Only Curriculum"). Every other list stays newest
  first, and two pages with the same date go by name, so the bytes are steady.

`build_site.patch_page_list_order` is the one place that makes the order
change, run on every build, by the Dockerfile and by fetch-runtime.ps1.

Stdlib only (plus build_site's own imports), so Windows'
PythonToolchainTests discovers and runs it too.

Run with:

    python3 scripts/test_steady_dates_and_page_order.py
"""
import contextlib
import io
import json
import os
import shutil
import subprocess
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path

import build_site

REPOSITORY = Path(__file__).resolve().parent.parent

# Quartz v4.5.0's quartz/components/PageList.tsx, the part this changes, as
# cloned by the Dockerfile and fetch-runtime.ps1 (read from the image,
# 2026-12-17).
STOCK_PAGE_LIST = '''import { FullSlug, isFolderPath, resolveRelative } from "../util/path"
import { QuartzPluginData } from "../plugins/vfile"
import { Date, getDate } from "./Date"
import { QuartzComponent, QuartzComponentProps } from "./types"
import { GlobalConfiguration } from "../cfg"

export type SortFn = (f1: QuartzPluginData, f2: QuartzPluginData) => number

export function byDateAndAlphabetical(cfg: GlobalConfiguration): SortFn {
  return (f1, f2) => {
    // Sort folders first
    const f1IsFolder = isFolderPath(f1.slug ?? "")
    const f2IsFolder = isFolderPath(f2.slug ?? "")
    if (f1IsFolder && !f2IsFolder) return -1
    if (!f1IsFolder && f2IsFolder) return 1

    // If both are folders or both are files, sort by date/alphabetical
    if (f1.dates && f2.dates) {
      // sort descending
      return getDate(cfg, f2)!.getTime() - getDate(cfg, f1)!.getTime()
    } else if (f1.dates && !f2.dates) {
      // prioritize files with dates
      return -1
    } else if (!f1.dates && f2.dates) {
      return 1
    }

    // otherwise, sort lexographically by title
    const f1Title = f1.frontmatter?.title.toLowerCase() ?? ""
    const f2Title = f2.frontmatter?.title.toLowerCase() ?? ""
    return f1Title.localeCompare(f2Title)
  }
}

type Props = {
  limit?: number
  sort?: SortFn
} & QuartzComponentProps

export const PageList: QuartzComponent = ({ cfg, fileData, allFiles, limit, sort }: Props) => {
  const sorter = sort ?? byDateAndAlphabetical(cfg)
  let list = allFiles.sort(sorter)
  return list
}
'''


def read_text(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def write_page(path: Path, front: str, body: str = "Text.\n") -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(f"---\n{front}---\n{body}", encoding="utf-8")


def created_of(path: Path):
    for line in read_text(path).splitlines():
        if line.startswith("created:"):
            return line.split(":", 1)[1].strip().strip("'\"")
    return None


class PageListOrderTests(unittest.TestCase):

    def setUp(self):
        self.folder = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.folder, True)
        self.page_list = self.folder / "PageList.tsx"
        self.page_list.write_text(STOCK_PAGE_LIST, encoding="utf-8")

    def patched(self) -> str:
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertTrue(build_site.patch_page_list_order(self.page_list))
        return read_text(self.page_list)

    def test_a_curriculum_folders_list_goes_by_name(self):
        src = self.patched()
        self.assertIn(build_site.PAGE_LIST_ORDER_MARKER, src)
        self.assertIn('import { curriculumListFolders } from "./curriculumListFolders"', src)
        self.assertIn("isInsideACurriculumFolder(fileData.slug)", src)
        self.assertIn("? byNameNumbersAsNumbers", src)
        self.assertNotIn("const sorter = sort ?? byDateAndAlphabetical(cfg)\n", src)

    def test_two_pages_with_the_same_date_go_by_name(self):
        src = self.patched()
        self.assertNotIn("return getDate(cfg, f2)!.getTime() - getDate(cfg, f1)!.getTime()", src)
        self.assertIn("if (byDate !== 0) {\n        return byDate\n      }", src)
        self.assertIn("return bySlug(f1, f2)\n  }\n}", src)

    def test_a_second_pass_changes_nothing(self):
        first = self.patched()
        second = self.patched()
        self.assertEqual(first, second)

    def test_a_file_of_another_shape_is_left_alone_and_said(self):
        self.page_list.write_text("export const PageList = 1\n", encoding="utf-8")
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            self.assertFalse(build_site.patch_page_list_order(self.page_list))
        self.assertEqual(read_text(self.page_list), "export const PageList = 1\n")
        self.assertIn("not the shape this build knows", said.getvalue())

    def test_names_go_in_order_numbers_as_numbers(self):
        """Runs the patched comparison itself in Node, which strips the types."""
        node = shutil.which("node")
        if node is None:
            self.skipTest("Node is not on this computer")
        src = self.patched()
        start = src.index("// " + build_site.PAGE_LIST_ORDER_MARKER)
        end = src.index("export function byDateAndAlphabetical")
        program = (
            "type SortFn = any\ntype QuartzPluginData = any\n"
            "const curriculumListFolders: string[] = [\"Curriculum\"]\n"
            "function isFolderPath(slug: string): boolean { return slug.endsWith(\"/index\") || slug.endsWith(\"/\") }\n"
            + src[start:end]
            + "const names = [\"A1.10\", \"A2\", \"B1.2\", \"A1.2\", \"A1\", \"A1.9\", \"A1.1\", \"a2.1\","
            " \"A1.-STEM-Investigation-Skills\", \"About-These-Expectations\"]\n"
            "const pages = []\nfor (const name of names) { pages.push({ slug: \"Curriculum/\" + name }) }\n"
            "pages.push({ slug: \"Curriculum/Strand-B/index\" })\n"
            "pages.sort(byNameNumbersAsNumbers)\n"
            "const order = []\nfor (const page of pages) { order.push(page.slug) }\n"
            "console.log(JSON.stringify([order, isInsideACurriculumFolder(\"Curriculum/Strand-B/index\"),"
            " isInsideACurriculumFolder(\"tags/strand-a\"), isInsideACurriculumFolder(\"Notes/index\")]))\n"
        )
        script = self.folder / "order.ts"
        script.write_text(program, encoding="utf-8")
        run = subprocess.run([node, "--experimental-strip-types", "--no-warnings", str(script)],
                             capture_output=True, text=True)
        if run.returncode != 0 and "strip-types" in run.stderr:
            self.skipTest("this Node cannot strip types")
        self.assertEqual(run.returncode, 0, run.stderr)
        order, inside, tags, notes = json.loads(run.stdout)
        self.assertEqual(order, [
            "Curriculum/Strand-B/index",
            "Curriculum/A1", "Curriculum/A1.-STEM-Investigation-Skills",
            "Curriculum/A1.1", "Curriculum/A1.2", "Curriculum/A1.9",
            "Curriculum/A1.10", "Curriculum/A2", "Curriculum/a2.1",
            "Curriculum/About-These-Expectations", "Curriculum/B1.2",
        ])
        self.assertTrue(inside)
        self.assertFalse(tags)
        self.assertFalse(notes)

    def test_the_curriculum_folders_are_written_as_quartz_addresses(self):
        self.assertTrue(build_site.write_curriculum_list_folders(
            self.folder, ["Curriculum", "Ontario Curriculum & More"]))
        text = read_text(self.folder / build_site.CURRICULUM_LIST_FOLDERS_MODULE)
        self.assertIn('  "Curriculum",\n', text)
        self.assertIn('  "Ontario-Curriculum--and--More",\n', text)
        self.assertIn(build_site.PAGE_LIST_ORDER_MARKER, text)

    def test_an_unchanged_list_of_folders_is_not_written_again(self):
        target = self.folder / build_site.CURRICULUM_LIST_FOLDERS_MODULE
        build_site.write_curriculum_list_folders(self.folder, ["Curriculum"])
        os.utime(target, (1_000_000, 1_000_000))
        build_site.write_curriculum_list_folders(self.folder, ["Curriculum"])
        self.assertEqual(target.stat().st_mtime, 1_000_000)

    def test_the_bake_lists_no_curriculum_folder(self):
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertTrue(build_site.bake_page_list_order(self.folder))
        text = read_text(self.folder / build_site.CURRICULUM_LIST_FOLDERS_MODULE)
        self.assertIn("export const curriculumListFolders: string[] = [\n]", text)

    def test_every_build_orders_the_sections_own_copy_by_the_declared_folders(self):
        source = read_text(REPOSITORY / "scripts" / "build_site.py")
        self.assertIn('    bake_page_list_order(output_dir / "quartz" / "components")\n', source)
        self.assertIn("[folder.name for folder in _find_curriculum_folders(content_root, curriculum_folders_here)]",
                      source)

    def test_the_mac_image_bakes_it_with_the_same_function(self):
        dockerfile = read_text(REPOSITORY / "Dockerfile")
        self.assertIn("build_site.bake_page_list_order(build_site.toolchain_paths.QUARTZ_DIR", dockerfile)
        self.assertIn("grep -q 'CQ4T-PAGE-LIST-ORDER: v1' /opt/quartz/quartz/components/PageList.tsx", dockerfile)

    def test_the_windows_runtime_bakes_it_with_the_same_function(self):
        script = read_text(REPOSITORY / "windows-app" / "Vendor" / "fetch-runtime.ps1")
        self.assertIn("build_site.bake_page_list_order(build_site.toolchain_paths.QUARTZ_DIR", script)
        self.assertIn("-Pattern 'CQ4T-PAGE-LIST-ORDER: v1'", script)


if __name__ == "__main__":
    unittest.main(verbosity=2)
