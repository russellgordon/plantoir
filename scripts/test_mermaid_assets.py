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
import errno
import io
import json
import os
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
    const computedStyleMap = cssVars.reduce(
      (acc, key) => {
        acc[key] = window.getComputedStyle(document.documentElement).getPropertyValue(key)
        return acc
      },
      {} as Record<(typeof cssVars)[number], string>,
    )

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
  document.addEventListener("themechange", renderMermaid)
  window.addCleanup(() => document.removeEventListener("themechange", renderMermaid))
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
        self.reported = []

    def tearDown(self):
        shutil.rmtree(self.folder, ignore_errors=True)

    def install(self, pages, vendor=None):
        return page_features.install_gated_assets(
            self.output, {"mermaid": pages}, vendor_dir=vendor or self.vendor,
            support_dir=self.folder / "support", printer=self.said.append,
            report=lambda engine, reason: self.reported.append((engine, reason)))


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
                count = build_site._count_mermaid_pages(content)
                self.assertEqual(count > 0, case["carries"])
                self.install(count)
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


def message(name, pages):
    """A build message (mermaidDiagrams.buildMessages) as the build prints it."""
    lines = contracts.section("shared-rules", "mermaidDiagrams", "buildMessages", name, "lines")
    return "\n   ".join(lines).format(pages=pages, noun="page" if pages == 1 else "pages")


def full_disk(*args, **kwargs):
    raise OSError(errno.ENOSPC, os.strerror(errno.ENOSPC), "/a/place/on/this/computer")


@contextlib.contextmanager
def replaced(owner, name, stand_in):
    kept = getattr(owner, name)
    setattr(owner, name, stand_in)
    try:
        yield kept
    finally:
        setattr(owner, name, kept)


class MessagesTests(Workspace):
    """Ruling 232.1: three messages, in the build's own output."""

    def test_a_missing_engine_is_said_in_the_ruled_words(self):
        self.install(3, vendor=self.folder / "none")
        self.assertEqual(self.said, [message("missing", 3)])
        self.assertEqual(self.reported, [])

    def test_one_page_is_not_pages(self):
        self.install(1, vendor=self.folder / "none")
        self.assertTrue(self.said[0].startswith("⚠️ Students will see text in place of the diagrams on 1 page.\n   This copy"))

    def test_a_copy_that_fails_twice_is_said_once_and_its_reason_is_reported(self):
        with replaced(page_features.shutil, "copyfile", full_disk):
            self.install(3)
        self.assertEqual(self.said, [message("notCopied", 3)])
        self.assertEqual(self.reported, [("mermaid", os.strerror(errno.ENOSPC))])

    def test_a_copy_that_works_the_second_time_says_nothing(self):
        tries = []

        def fails_once(source, destination):
            tries.append(destination)
            if len(tries) == 1:
                full_disk()
            return kept(source, destination)

        with replaced(page_features.shutil, "copyfile", fails_once) as kept:
            self.install(3)
        self.assertEqual(sorted(path.name for path in self.carried.iterdir()), ["LICENSE", "mermaid.min.js"])
        self.assertEqual((self.said, self.reported), ([], []))

    def test_something_in_the_engines_place_is_cleared_away_by_the_second_try(self):
        self.carried.write_text("not a folder", encoding="utf-8")
        self.install(3)
        self.assertTrue((self.carried / "mermaid.min.js").is_file())
        self.assertEqual((self.said, self.reported), ([], []))

    def test_pages_that_were_not_counted_carry_the_engine_and_nothing_is_said(self):
        self.install(None)
        self.assertTrue(self.carried.is_dir())
        self.install(None, vendor=self.folder / "none")
        self.assertEqual(self.said, [])

    def test_no_message_names_a_file_or_the_computers_reason(self):
        for name in ("missing", "notCopied", "fromAnotherWebsite"):
            words = message(name, 2)
            for unwanted in ("ermaid", ".ts", "Errno", "{"):
                self.assertNotIn(unwanted, words)


class ForTheGateTests(Workspace):
    """What the build hands the gate, and what it says when a page is not served the site's own copy."""

    def gate(self, pages, not_served=None):
        content = self.folder / "content"
        content.mkdir(exist_ok=True)
        for number in range(pages):
            (content / f"Page {number}.md").write_text(
                "---\npublish: true\n---\n\n```mermaid\ngraph LR\n```\n", encoding="utf-8")
        return build_site._mermaid_for_the_gate(
            content, not_served, printer=self.said.append,
            report=lambda what, reason: self.reported.append((what, reason)))

    def cannot_look(self, not_served=None):
        def cannot(*args, **kwargs):
            raise RuntimeError("words from a page")

        with replaced(build_site.figures, "pages_students_see", cannot):
            return self.gate(1, not_served)

    def test_pages_are_counted_and_nothing_is_said(self):
        self.assertEqual(self.gate(2), {"mermaid": 2})
        self.assertEqual((self.said, self.reported), ([], []))

    def test_pages_that_cannot_be_looked_through_are_only_reported(self):
        self.assertEqual(self.cannot_look(), {"mermaid": None})
        self.assertEqual(self.said, [])
        self.assertEqual(self.reported, [("notChecked", "RuntimeError")])

    def test_diagrams_from_another_website_are_said_and_no_unused_engine_is_carried(self):
        self.assertEqual(self.gate(3, "changed shape"), {"mermaid": 0})
        self.assertEqual(self.said, [message("fromAnotherWebsite", 3)])
        self.assertEqual(self.reported, [("notServed", "changed shape")])

    def test_a_site_without_a_diagram_hears_nothing_of_it(self):
        self.assertEqual(self.gate(0, "changed shape"), {"mermaid": 0})
        self.assertEqual((self.said, self.reported), ([], []))

    def test_neither_counted_nor_served_is_only_reported(self):
        self.assertEqual(self.cannot_look("changed shape"), {"mermaid": 0})
        self.assertEqual(self.said, [])
        self.assertEqual(self.reported, [("notChecked", "RuntimeError"), ("notServed", "changed shape")])

    def test_the_reason_is_an_event_both_apps_must_record(self):
        """The marker's way into a problem report: `marker.trail` names an
        event of `activityTrail.mustRecord`, on both platforms, once."""
        marker = contracts.section("shared-rules", "mermaidDiagrams", "marker")
        rows = []
        for row in contracts.section("shared-rules", "activityTrail", "mustRecord"):
            if row["event"] == marker["trail"]["event"]:
                rows.append(row)
        self.assertEqual(len(rows), 1)
        self.assertNotIn("appliesOn", rows[0])
        self.assertEqual(rows[0]["line"], "mermaidDiagrams.marker.trail.line")
        self.assertEqual(set(marker["trail"]["whatWords"]), set(marker["what"]))

    def test_the_marker_is_the_contracts(self):
        marker = contracts.section("shared-rules", "mermaidDiagrams", "marker")
        for example in marker["examples"]:
            told = json.loads(example[len(marker["prefix"]):])
            self.assertIn(told["what"], marker["what"])
            said = []
            build_site.announce_diagrams(told["course"], told["section"], told["what"], told["reason"],
                                         printer=said.append)
            self.assertEqual(said, [example])
        said = []
        build_site.announce_diagrams("ICS3U", 1, "notCopied", "r" * 5000, printer=said.append)
        self.assertEqual(len(json.loads(said[0][len(marker["prefix"]):])["reason"]), build_site.LONGEST_DIAGRAMS_REASON)


class PatchTests(Workspace):
    def setUp(self):
        super().setUp()
        self.path = self.folder / "mermaid.inline.ts"
        self.path.write_text(MERMAID_TS_V450, encoding="utf-8")
        self.builders_own = self.folder / "the builder's own mermaid.inline.ts"

    def patch(self):
        return build_site.patch_mermaid_local(self.path, self.builders_own)

    def text(self):
        return self.path.read_text(encoding="utf-8")

    def test_the_patched_file_asks_no_other_website(self):
        self.assertIsNone(self.patch())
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
        self.assertIsNone(self.patch())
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
        self.assertIsNone(self.patch())
        self.assertEqual(self.text(), before)

    def test_two_looks_come_after_the_others_once_and_all_or_none(self):
        """#1261, #1272."""
        def others():
            build_site.patch_mermaid_font_wait(self.path)
            build_site.patch_mermaid_pie_title_fit(self.path)
            build_site.patch_mermaid_pie_colours(self.path)

        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            self.patch()
            others()
            before = self.text()
            build_site.patch_mermaid_two_looks(self.path)
            once = self.text()
            # A section built before is built again: every patch, each time.
            self.patch()
            others()
            build_site.patch_mermaid_two_looks(self.path)
        self.assertNotIn("Could not", printed.getvalue())
        self.assertNotEqual(once, before)
        self.assertEqual(self.text(), once)
        self.assertEqual(once.count(build_site.MERMAID_TWO_LOOKS_MARKER), 1)
        self.assertIn('if (look === "dark") {', once)
        self.assertNotIn("getComputedStyle(document.documentElement)", once)
        # The site's own colours, never the last diagram's theme line.
        self.assertIn("mermaid.mermaidAPI.getSiteConfig().themeVariables", once)
        self.assertNotIn(".getConfig()", once)
        own = Path(os.environ.get("PLANTOIR_QUARTZ_DIR") or "/opt/quartz") / "quartz/components/scripts/mermaid.inline.ts"
        if own.is_file():
            # Quartz's own file, in the image.
            shutil.copyfile(own, self.path)
            with contextlib.redirect_stdout(io.StringIO()):
                self.patch()
                others()
                build_site.patch_mermaid_two_looks(self.path)
            self.assertEqual(self.text().count(build_site.MERMAID_TWO_LOOKS_MARKER), 1)
        moved = before.replace("await renderMermaid()", "await drawThem()")
        self.path.write_text(moved, encoding="utf-8")
        with contextlib.redirect_stdout(printed):
            build_site.patch_mermaid_two_looks(self.path)
        self.assertEqual(self.text(), moved)
        self.assertIn("Could not give diagrams their light and dark looks", printed.getvalue())

    def test_no_page_carries_a_print_mark_it_did_not_ask_for(self):
        """Quartz writes this code into every page with a diagram, and a page that
        did not ask to print carries nothing named data-plantoir (#454)."""
        scripts = REPOSITORY / "support" / "quartz" / "components" / "scripts"
        self.assertNotIn("data-plantoir", (scripts / "diagramLooks.ts").read_text(encoding="utf-8"))
        for _, new in build_site._MERMAID_TWO_LOOKS_EDITS:
            self.assertNotIn("data-plantoir", new)

    def test_a_file_that_changed_shape_is_left_alone_and_the_reason_given(self):
        changed = MERMAID_TS_V450.replace("11.4.0", "11.9.0")
        self.path.write_text(changed, encoding="utf-8")
        self.builders_own.write_text(changed, encoding="utf-8")
        self.assertEqual(self.patch(), "changed shape")
        self.assertEqual(self.text(), changed)

    def test_a_missing_file_gives_the_reason_and_never_raises(self):
        self.path.unlink()
        self.assertEqual(self.patch(), os.strerror(errno.ENOENT))

    def test_the_second_try_starts_from_the_builders_own_copy(self):
        self.patch()
        wanted = self.text()
        self.builders_own.write_text(MERMAID_TS_V450, encoding="utf-8")
        for broken in (b"", b"\xff\xfe not text", MERMAID_TS_V450.replace("11.4.0", "11.9.0").encode("utf-8")):
            with self.subTest(broken=broken[:20]):
                self.path.write_bytes(broken)
                self.assertIsNone(self.patch())
                self.assertEqual(self.text(), wanted)
        self.path.unlink()
        self.assertIsNone(self.patch())
        self.assertEqual(self.text(), wanted)

    def test_a_write_that_fails_leaves_the_file_whole(self):
        # The third message says the diagrams still come from the old website,
        # which is true only while the file is as Quartz wrote it.
        self.builders_own.write_text(MERMAID_TS_V450, encoding="utf-8")
        with replaced(build_site.os, "replace", full_disk):
            self.assertEqual(self.patch(), os.strerror(errno.ENOSPC))
        self.assertEqual(self.text(), MERMAID_TS_V450)
        self.assertEqual(sorted(path.name for path in self.folder.iterdir() if path.is_file()),
                         sorted([self.path.name, self.builders_own.name]))

    def test_the_patch_prints_nothing(self):
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed):
            self.patch()
            self.path.write_text("another shape", encoding="utf-8")
            self.patch()
        self.assertEqual(printed.getvalue(), "")

    def test_no_page_opens_a_connection_to_the_old_website(self):
        # Stock Quartz told the browser to connect to cdnjs from every page,
        # with or without a diagram. The build copies this file into a section
        # each time.
        head = (REPOSITORY / "patches" / "Head.tsx").read_text(encoding="utf-8")
        self.assertNotIn("cdnjs", head)

    def test_the_build_applies_the_patch_and_the_count(self):
        source = (REPOSITORY / "scripts" / "build_site.py").read_text(encoding="utf-8")
        self.assertIn("\n    mermaid_not_served = patch_mermaid_local(\n        mermaid_ts, toolchain_paths.QUARTZ_DIR /", source)
        self.assertIn("\n    patch_mermaid_pie_colours(mermaid_ts)\n    patch_mermaid_two_looks(mermaid_ts)\n", source)
        self.assertIn("\n    gated_counts.update(_mermaid_for_the_gate(content_root, mermaid_not_served, report=say_diagrams))\n", source)
        self.assertIn('report=lambda engine, reason: say_diagrams("notCopied", reason)', source)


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
        self.assertIsNone(build_site.patch_mermaid_local(self.path, self.folder / "none"))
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
