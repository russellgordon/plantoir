#!/usr/bin/env python3
"""
Mermaid served by the site itself (#566): which sites carry the engine, the
copy into a section's quartz/static/mermaid, and the patch that makes a page
load it instead of asking cdnjs.cloudflare.com.

The cases are `contracts/shared-rules.json` -> `mermaidDiagrams`, not retyped
here. `patch_mermaid_local` runs against Quartz v4.5.0's own lines (the parts
of mermaid.inline.ts the patches touch, as every section's scaffold starts
from), beside the three patches that also edit the file. What the real image
carries and a real browser draws is checked by verify.sh.

Stdlib only, so Windows' PythonToolchainTests discovers and runs it too.

Run with:

    python3 scripts/test_mermaid_assets.py
"""
import contextlib
import io
import re
import shutil
import tempfile
import unittest
from pathlib import Path

import build_site
import contracts
import netlify_badge
import page_features
import toolchain_paths

REPOSITORY = Path(__file__).resolve().parent.parent

# The lines of Quartz v4.5.0's quartz/components/scripts/mermaid.inline.ts the
# patches read, byte for byte (read from the v4.5.0 tag, 2026-12-25).
MERMAID_TS_V450 = '''import { registerEscapeHandler, removeAllChildren } from "./util"

interface Position {
  x: number
  y: number
}

const cssVars = [
  "--secondary",
  "--codeFont",
] as const

let mermaidImport = undefined
document.addEventListener("nav", async () => {
  const center = document.querySelector(".center") as HTMLElement
  const nodes = center.querySelectorAll("code.mermaid") as NodeListOf<HTMLElement>
  if (nodes.length === 0) return

  mermaidImport ||= await import(
    // @ts-ignore
    "https://cdnjs.cloudflare.com/ajax/libs/mermaid/11.4.0/mermaid.esm.min.mjs"
  )
  const mermaid = mermaidImport.default

  async function renderMermaid() {
    const darkMode = document.documentElement.getAttribute("saved-theme") === "dark"
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: "loose",
      theme: darkMode ? "dark" : "base",
      themeVariables: {
        fontFamily: computedStyleMap["--codeFont"],
        edgeLabelBackground: computedStyleMap["--highlight"],
      },
    })

    await mermaid.run({ nodes })
  }

  await renderMermaid()
})
'''


def use_the_repository_contract():
    toolchain_paths.CONTRACTS_DIR = REPOSITORY / "contracts"
    contracts.reset_cache()


class Workspace(unittest.TestCase):
    def setUp(self):
        use_the_repository_contract()
        self.folder = Path(tempfile.mkdtemp(prefix="plantoir-mermaid-"))
        self.vendor = self.folder / "vendor"
        (self.vendor / "mermaid").mkdir(parents=True)
        (self.vendor / "mermaid" / "mermaid.min.js").write_text("/* mermaid */\n", encoding="utf-8")
        (self.vendor / "mermaid" / "LICENSE").write_text("MIT\n", encoding="utf-8")
        self.output = self.folder / "section1"
        (self.output / "quartz" / "static").mkdir(parents=True)
        self.carried = self.output / "quartz" / "static" / "mermaid"
        self.said = []

    def tearDown(self):
        shutil.rmtree(self.folder, ignore_errors=True)

    def install(self, pages, vendor=None):
        return page_features.install_gated_assets(
            self.output, {"mermaid": pages}, vendor_dir=vendor or self.vendor,
            support_dir=self.folder / "support", printer=self.said.append)


class WhichSitesCarryItTests(Workspace):
    def test_every_case_of_the_contract(self):
        cases = contracts.section("shared-rules", "mermaidDiagrams", "siteCarriesEngine", "cases")
        self.assertGreaterEqual(len(cases), 12)
        for index, case in enumerate(cases):
            with self.subTest(case=case["name"]):
                content = self.folder / f"content{index}"
                content.mkdir()
                for number, page in enumerate(case["pages"]):
                    heading = "---\ntitle: A page\npublish: " + ("true" if page["visible"] else "false") + "\n---\n\n"
                    if "\r\n" in page["text"]:
                        heading = heading.replace("\n", "\r\n")
                    (content / f"Page {number}.md").write_bytes((heading + page["text"]).encode("utf-8"))
                counts = build_site._count_mermaid_pages(content)
                self.assertEqual(counts["mermaid"] > 0, case["carries"])
                self.install(counts["mermaid"])
                self.assertEqual(self.carried.is_dir(), case["carries"])

    def test_a_page_with_a_diagram_brings_the_engine_and_its_licence(self):
        self.install(1)
        self.assertEqual(sorted(path.name for path in self.carried.iterdir()), ["LICENSE", "mermaid.min.js"])

    def test_the_engine_leaves_with_the_last_diagram(self):
        self.install(1)
        self.install(0)
        self.assertFalse(self.carried.exists())

    def test_a_site_that_carries_it_says_nothing(self):
        self.install(3)
        self.assertEqual(self.said, [])

    def test_a_missing_engine_is_said_in_words_about_diagrams(self):
        self.install(2, vendor=self.folder / "none")
        self.assertEqual(len(self.said), 1)
        self.assertIn("2 page(s) have a diagram", self.said[0])
        self.assertNotIn("Mermaid", self.said[0])

    def test_pages_that_cannot_be_looked_through_carry_the_engine(self):
        kept = build_site.figures.pages_students_see

        def cannot(*args, **kwargs):
            raise RuntimeError("no")

        build_site.figures.pages_students_see = cannot
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                counts = build_site._count_mermaid_pages(self.folder)
        finally:
            build_site.figures.pages_students_see = kept
        self.assertEqual(counts, {"mermaid": 1})


class PatchTests(Workspace):
    def setUp(self):
        super().setUp()
        self.path = self.folder / "mermaid.inline.ts"
        self.path.write_text(MERMAID_TS_V450, encoding="utf-8")

    def patch(self):
        return build_site.patch_mermaid_local(self.path, printer=self.said.append)

    def text(self):
        return self.path.read_text(encoding="utf-8")

    def test_the_patched_file_asks_no_other_website(self):
        self.assertTrue(self.patch())
        self.assertNotIn("https://", self.text())
        self.assertNotIn("mermaidImport", self.text())
        self.assertIn('joinSegments(pathToRoot(getFullSlug(window)), "static/mermaid/mermaid.min.js")', self.text())
        self.assertIn("const mermaid = await loadMermaid()", self.text())

    def test_the_file_it_loads_is_the_file_the_gate_installs(self):
        self.patch()
        self.install(1)
        named = re.search(r'"static/mermaid/([^"]+)"', self.text()).group(1)
        self.assertTrue((self.carried / named).is_file())

    def test_patching_twice_changes_nothing(self):
        self.patch()
        once = self.text()
        self.assertFalse(self.patch())
        self.assertEqual(self.text(), once)

    def test_the_other_patches_give_the_same_file_in_either_order(self):
        def others():
            with contextlib.redirect_stdout(io.StringIO()):
                build_site.patch_mermaid_font_wait(self.path)
                build_site.patch_mermaid_pie_title_fit(self.path)
                build_site.patch_mermaid_pie_colours(self.path)

        self.patch()
        others()
        before = self.text()
        self.path.write_text(MERMAID_TS_V450, encoding="utf-8")
        others()
        self.assertNotEqual(self.text(), MERMAID_TS_V450)
        self.assertTrue(self.patch())
        self.assertEqual(self.text(), before)

    def test_a_file_that_changed_shape_is_left_alone_and_said(self):
        changed = MERMAID_TS_V450.replace("11.4.0", "11.9.0")
        self.path.write_text(changed, encoding="utf-8")
        self.assertFalse(self.patch())
        self.assertEqual(self.text(), changed)
        self.assertEqual(len(self.said), 1)

    def test_a_missing_file_is_said_and_never_raises(self):
        self.path.unlink()
        self.assertFalse(self.patch())
        self.assertEqual(len(self.said), 1)

    def test_no_page_opens_a_connection_to_the_old_website(self):
        # Stock Quartz told the browser to connect to cdnjs from every page,
        # with or without a diagram. The build copies this file into a section
        # each time.
        head = (REPOSITORY / "patches" / "Head.tsx").read_text(encoding="utf-8")
        self.assertNotIn("cdnjs", head)

    def test_the_build_applies_the_patch_and_the_count(self):
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        self.assertIn("\n    patch_mermaid_local(mermaid_ts)\n", source)
        self.assertIn("\n    gated_counts.update(_count_mermaid_pages(content_root))\n", source)


class PublishedPolicyTests(Workspace):
    def test_a_site_with_a_diagram_allows_no_other_website(self):
        # The policy a Netlify publish sends (#594) names a host only when the
        # site's own scripts load code from it.
        public = self.folder / "public"
        (public / "static" / "mermaid").mkdir(parents=True)
        shutil.copyfile(self.vendor / "mermaid" / "mermaid.min.js", public / "static" / "mermaid" / "mermaid.min.js")
        self.path = self.folder / "mermaid.inline.ts"
        self.path.write_text(MERMAID_TS_V450, encoding="utf-8")

        def hosts_the_page_loads_from():
            # Quartz strips comments when it bundles a page's scripts, and the
            # policy's reader does not see an import whose address follows
            # one, so the comment inside the import goes here too.
            script = self.path.read_text(encoding="utf-8").replace("    // @ts-ignore\n", "")
            (public / "index.html").write_text(
                '<script type="module">' + script + "</script>", encoding="utf-8")
            return netlify_badge._collect_inline_script_policy(public)[1]

        # Stock Quartz does name a host, so an empty answer below means something.
        self.assertEqual(hosts_the_page_loads_from(), ["https://cdnjs.cloudflare.com"])
        build_site.patch_mermaid_local(self.path, printer=self.said.append)
        self.assertEqual(hosts_the_page_loads_from(), [])


class PinTests(unittest.TestCase):
    """The one version, wherever it is written."""

    def test_every_recipe_fetches_the_pinned_engine(self):
        use_the_repository_contract()
        pin = None
        for one in contracts.section("toolchain", "pins"):
            if one["pin"] == "mermaid":
                pin = one
        self.assertIsNotNone(pin)
        dockerfile = (REPOSITORY / "Dockerfile").read_text(encoding="utf-8")
        windows = (REPOSITORY / "windows-app" / "Vendor" / "fetch-runtime.ps1").read_text(encoding="utf-8")
        for recipe, address in ((dockerfile, pin["dockerfileContains"]), (windows, pin["windowsRuntimeContains"])):
            self.assertIn(address, recipe)
            self.assertIn(pin["sha256"], recipe)
            self.assertIn("mermaid/-/mermaid-" + pin["value"] + ".tgz", address)
        self.assertIn(pin["fileSha256"], windows)
        project = (REPOSITORY / "windows-app" / "Plantoir" / "Plantoir.csproj").read_text(encoding="utf-8")
        self.assertIn("_PlantoirRuntimeManifest.Contains('&quot;mermaid&quot;')", project)
        self.assertRegex(windows, r"(?m)^    mermaid +=? ?= \$MermaidVersion$|^    mermaid\s+= \$MermaidVersion$")


if __name__ == "__main__":
    unittest.main()
