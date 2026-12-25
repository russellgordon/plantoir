#!/usr/bin/env python3
"""
The video rules in the contract, run through the SITE's own pipeline (#692).

NOT named `test_*.py` on purpose, like check_geogebra_rules_against_the_site.py:
it needs the image's Node and Quartz's own node_modules, so it can only run
inside the container (Windows' PythonToolchainTests discovers every
`scripts/test_*.py`). verify.sh runs it in the image.

Every `videoEmbeds.cases` page is read as Quartz reads a page: remark-parse,
then OFM's own Markdown plugins and remark-gfm, then remark-rehype with
allowDangerousHtml, then the html plugins of PlantoirVideo
(support/quartz/plugins/transformers/plantoirVideo.ts) and of Quartz's own
ObsidianFlavoredMarkdown, in that order, the order the build wires them
(build_site._wire_video_transformer; scripts/test_quartz_additions_wiring.py
pins it). Each is bundled from its real source with the image's esbuild, so
OFM's YouTube step is the one that ships, and a player the videos'
transformer did not make, or made wrongly, shows here as OFM's.

OFM is read as a build leaves it: with build_site.patch_video_embed_size,
patch_pdf_and_sound_as_pictures, patch_picture_embed_size and patch_youtube_addresses made over a copy beside
the original, so its other imports still resolve. The `OWN_VIDEOS` cases below
are the teacher's own files, `![[clip.mp4|400]]` and `![words|400](clip.mp4)`,
and what the site's `<video>` must carry (#1081); the `OWN_PICTURES` cases are
the same for a picture's `<img>` (#1140). A sound file's `<audio>` and a PDF's
`<iframe>`, and what a screen reader hears for each, are contract cases (#1168),
in the double bracket form and in the picture form (#1174). A PDF's address is
also put through Quartz's own transformLink, from path.ts as
build_site.patch_pdf_page_in_capitals leaves it, and must keep its page.

Every page with a picture is also read by the same file WITHOUT
patch_pdf_and_sound_as_pictures, and must give the same HTML to the byte.

Also held to the contract: the fallback titles, every player attribute, and
the notAVideo sentences, as videoRules.js carries them.
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import build_site  # noqa: E402
import contracts  # noqa: E402
import toolchain_paths  # noqa: E402

TRANSFORMERS = toolchain_paths.SUPPORT_DIR / "quartz" / "plugins" / "transformers"
OFM_TS = toolchain_paths.QUARTZ_DIR / "quartz" / "plugins" / "transformers" / "ofm.ts"
PATH_TS = toolchain_paths.QUARTZ_DIR / "quartz" / "util" / "path.ts"
MODULES = toolchain_paths.QUARTZ_DIR / "node_modules"

# A video file of the teacher's own, as typed, and its tag's size (#1081): the
# forms a picture's size has, when the size is all that follows a bar.
NO_SIZE = {"width": None, "height": None, "style": None}
OWN_VIDEOS = [
    {"page": "![[clip.mp4]]", "expect": NO_SIZE},
    {"page": "![[clip.mp4|400]]",
     "expect": {"width": "400", "height": None, "style": "width: 400px; max-width: 100%"}},
    {"page": "![[clip.mov|400x300]]",
     "expect": {"width": "400", "height": "300", "style": "width: 400px; max-width: 100%"}},
    {"page": "![[clip.webm|the finished game|400]]",
     "expect": {"width": "400", "height": None, "style": "width: 400px; max-width: 100%"}},
    {"page": "![[clip.m4v]]", "expect": NO_SIZE},
    {"page": "![[clip.m4v|400x300]]",
     "expect": {"width": "400", "height": "300", "style": "width: 400px; max-width: 100%"}},
    {"page": "![[clip.mp4|the finished game]]", "expect": NO_SIZE},
    # A number that ends the words is not a size.
    {"page": "![[clip.mp4|Lesson 3]]", "expect": NO_SIZE},
    {"page": "![[clip.mp4|Unit 1, Day 4]]", "expect": NO_SIZE},
    # The picture form (#1128), read the same way.
    {"page": "![](Media/clip.mp4)", "expect": NO_SIZE},
    {"page": "![the finished game](Media/clip.mp4)", "expect": NO_SIZE},
    {"page": "![the finished game|400](Media/clip.mp4)",
     "expect": {"width": "400", "height": None, "style": "width: 400px; max-width: 100%"}},
    {"page": "![the finished game|400x300](Media/clip.mov)",
     "expect": {"width": "400", "height": "300", "style": "width: 400px; max-width: 100%"}},
    {"page": "![400](Media/clip.mp4)",
     "expect": {"width": "400", "height": None, "style": "width: 400px; max-width: 100%"}},
    {"page": "![Lesson 3](Media/clip.mp4)", "expect": NO_SIZE},
]

# A picture of the teacher's own, and its tag's size and description (#1140):
# the picture form carries what Obsidian's own form does. "auto" is what
# Quartz writes for a side nobody typed; plantoirPictureSizes.ts then gives it
# the picture's own shape.
OWN_PICTURES = [
    {"page": "![[lines.png|400]]", "expect": {"width": "400", "height": "auto", "alt": ""}},
    {"page": "![400](Media/lines.png)", "expect": {"width": "400", "height": "auto", "alt": ""}},
    {"page": "![[lines.png|a plant cell|400]]", "expect": {"width": "400", "height": "auto", "alt": "a plant cell"}},
    {"page": "![a plant cell|400](Media/lines.png)", "expect": {"width": "400", "height": "auto", "alt": "a plant cell"}},
    {"page": "![[lines.png|a plant cell|400x300]]", "expect": {"width": "400", "height": "300", "alt": "a plant cell"}},
    {"page": "![a plant cell | 400x300 ](Media/lines.png)", "expect": {"width": "400", "height": "300", "alt": "a plant cell"}},
    # In a table the bar is escaped, or it would end the cell.
    {"page": "| Cell |\n|---|\n| ![a plant cell\\|400](Media/lines.png) |\n",
     "expect": {"width": "400", "height": "auto", "alt": "a plant cell"}},
    # No size typed: the picture is as Quartz writes it, its words whole.
    {"page": "![](Media/lines.png)", "expect": {"width": None, "height": None, "alt": ""}},
    {"page": "![a plant cell](Media/lines.png)", "expect": {"width": None, "height": None, "alt": "a plant cell"}},
    {"page": "![Lesson 3](Media/lines.png)", "expect": {"width": None, "height": None, "alt": "Lesson 3"}},
    {"page": "![a cell|Lesson 3](Media/lines.png)", "expect": {"width": None, "height": None, "alt": "a cell|Lesson 3"}},
]

ENTRY = """
import { unified } from "unified"
import remarkParse from "remark-parse"
import remarkGfm from "remark-gfm"
import remarkRehype from "remark-rehype"
import { toHtml } from "hast-util-to-html"
import { ObsidianFlavoredMarkdown } from __OFM__
import { PlantoirVideo } from __VIDEO__
export * as rules from __RULES__
export { transformLink } from __PATH__

const ofm = ObsidianFlavoredMarkdown({ enableInHtmlEmbed: false })
const video = PlantoirVideo()
const ctx = { allSlugs: [], cfg: { configuration: {} }, argv: {} }

export async function render(page) {
  const said = []
  const log = console.log
  console.log = (...parts) => said.push(parts.join(" "))
  try {
    const text = ofm.textTransform ? ofm.textTransform(ctx, page) : page
    const markdown = unified().use(remarkParse).use(ofm.markdownPlugins(ctx)).use(remarkGfm)
    const file = { value: text, data: { relativePath: "Units/Videos.md", slug: "Units/Videos" } }
    const tree = await markdown.run(markdown.parse(text), file)
    const html = unified()
      .use(remarkRehype, { allowDangerousHtml: true })
      .use([...video.htmlPlugins(ctx), ...ofm.htmlPlugins(ctx)])
    const hast = await html.run(tree, file)
    const elements = []
    const walk = (node) => {
      if (node.type === "element") elements.push(node)
      for (const child of node.children ?? []) walk(child)
    }
    walk(hast)
    return { html: toHtml(hast, { allowDangerousHtml: true }), elements, said }
  } finally {
    console.log = log
  }
}
"""

BUILD = """
import { pathToFileURL } from "url"
const esbuild = await import(pathToFileURL(process.argv[2] + "/esbuild/lib/main.js").href)
await esbuild.build({
  entryPoints: [process.argv[3]], bundle: true, format: "esm", platform: "node",
  outfile: process.argv[4], nodePaths: [process.argv[2]], logLevel: "warning",
  plugins: [{
    name: "plantoir-stub-browser-files",
    setup(build) {
      build.onResolve({ filter: /\\.inline(\\.ts)?$|\\.scss$/ }, (args) => ({ path: args.path, namespace: "stub" }))
      build.onLoad({ filter: /.*/, namespace: "stub" }, () => ({ contents: "export default ''", loader: "js" }))
    },
  }],
})
"""

RUNNER = r"""
import { readFileSync } from "fs"
import { pathToFileURL } from "url"
const site = await import(pathToFileURL(process.argv[2]).href)
const block = JSON.parse(readFileSync(process.argv[3], "utf-8"))
const failures = []
const classOf = (node) => {
  const value = node.properties.className
  return Array.isArray(value) ? value : String(value ?? "").split(" ")
}
for (const c of block.cases) {
  const { html, elements, said } = await site.render(c.page)
  const frames = elements.filter((node) => node.tagName === "iframe")
  const pictures = elements.filter((node) => node.tagName === "img")
  const links = elements.filter((node) => node.tagName === "a")
  const notes = said.filter((line) => line.startsWith("plantoir: note: "))
  const expect = c.expect
  if (expect.player) {
    if (frames.length !== 1) { failures.push(`${c.name}: ${frames.length} players, expected one (${html.slice(0, 160)})`); continue }
    const frame = frames[0].properties
    const classes = classOf(frames[0])
    const wanted = [...block.player.class, expect.player.host]
    if (JSON.stringify(classes) !== JSON.stringify(wanted)) failures.push(`${c.name}: class ${JSON.stringify(classes)}`)
    if (frame.src !== expect.player.src) failures.push(`${c.name}: src ${frame.src}, the contract's ${expect.player.src}`)
    if (frame.title !== expect.player.title) failures.push(`${c.name}: title ${JSON.stringify(frame.title)}, the contract's ${JSON.stringify(expect.player.title)}`)
    const attributes = block.player.attributes
    const read = { loading: frame.loading, allow: frame.allow, allowfullscreen: frame.allowFullScreen,
                   referrerpolicy: frame.referrerPolicy, frameborder: String(frame.frameBorder) }
    for (const name of Object.keys(attributes)) {
      if (read[name] !== attributes[name]) failures.push(`${c.name}: ${name} ${JSON.stringify(read[name])}, the contract's ${JSON.stringify(attributes[name])}`)
    }
    if (notes.length !== 0) failures.push(`${c.name}: printed ${JSON.stringify(notes)}`)
  } else if (expect.picture) {
    if (frames.length !== 0 || pictures.length !== 1) failures.push(`${c.name}: ${frames.length} players and ${pictures.length} pictures, expected the picture alone`)
    if (notes.length !== (expect.note ? 1 : 0)) failures.push(`${c.name}: printed ${JSON.stringify(notes)}`)
    for (const name of ["width", "alt"]) {
      if (expect[name] !== undefined && String(pictures[0]?.properties[name]) !== expect[name]) failures.push(`${c.name}: ${name} ${JSON.stringify(pictures[0]?.properties[name])}, the contract's ${JSON.stringify(expect[name])}`)
    }
    if (expect.note && notes.length === 1) {
      const address = pictures[0]?.properties.src ?? ""
      const wanted = "plantoir: note: " + block.notes.notAVideo[expect.note].replace("{page}", "Units/Videos.md").replace("{line}", "1").replace("{address}", address)
      if (notes[0] !== wanted) failures.push(`${c.name}: the note reads ${JSON.stringify(notes[0])}`)
    }
  } else if (expect.video) {
    const videos = elements.filter((node) => node.tagName === "video")
    if (videos.length !== 1) { failures.push(`${c.name}: ${videos.length} videos, expected one (${html.slice(0, 160)})`); continue }
    const label = videos[0].properties.ariaLabel
    if (label !== expect.video.label) failures.push(`${c.name}: a screen reader hears ${JSON.stringify(label)}, the contract's ${JSON.stringify(expect.video.label)}`)
    const src = expect.video.src
    if (src !== undefined && videos[0].properties.src !== src) failures.push(`${c.name}: the address ${videos[0].properties.src}, the contract's ${src}`)
  } else if (expect.sound || expect.pdf) {
    const [what, tag, name] = expect.sound ? ["sound players", "audio", "ariaLabel"] : ["frames", "iframe", "title"]
    const shown = elements.filter((node) => node.tagName === tag)
    if (shown.length !== 1) { failures.push(`${c.name}: ${shown.length} ${what}, expected one (${html.slice(0, 160)})`); continue }
    const label = shown[0].properties[name]
    const wanted = (expect.sound ?? expect.pdf).label
    if (label !== wanted) failures.push(`${c.name}: a screen reader hears ${JSON.stringify(label)}, the contract's ${JSON.stringify(wanted)}`)
    // Nothing else of the tag changes: the page looks as it did.
    const others = Object.keys(shown[0].properties).filter((key) => key !== name).sort().join(" ")
    const stock = expect.sound ? "controls src" : "className src"
    const src = (expect.sound ?? expect.pdf).src
    if (src !== undefined && shown[0].properties.src !== src) failures.push(`${c.name}: the address ${shown[0].properties.src}, the contract's ${src}`)
    // The site's own address for it (Quartz's CrawlLinks) must still name the page typed.
    if (expect.pdf && src !== undefined) {
      const onTheSite = site.transformLink("Units/Videos", shown[0].properties.src, { strategy: "shortest", allSlugs: [] })
      const page = src.includes("#") ? src.slice(src.indexOf("#")) : ""
      const kept = onTheSite.includes("#") ? onTheSite.slice(onTheSite.indexOf("#")) : ""
      if (kept !== page) failures.push(`${c.name}: the site's address is ${onTheSite}, which should end in ${JSON.stringify(page)}`)
    }
    if (elements.some((node) => node.tagName === "img")) failures.push(`${c.name}: a picture is still there`)
    if (others !== stock) failures.push(`${c.name}: the tag carries ${others}, expected ${stock}`)
  } else if (expect.link) {
    if (frames.length !== 0 || links.length !== 1) failures.push(`${c.name}: ${frames.length} players and ${links.length} links`)
  } else if (expect.unchanged !== undefined) {
    if (!html.includes(expect.unchanged)) failures.push(`${c.name}: the pasted code was changed: ${html.slice(0, 200)}`)
    // OFM's rehype-raw makes the pasted code an element AFTER PlantoirVideo
    // has run, so it is an iframe here, and never one of Plantoir's.
    if (frames.some((node) => classOf(node).includes("plantoir-video"))) failures.push(`${c.name}: a player was made from pasted code`)
  } else {
    failures.push(`${c.name}: the case expects nothing this check knows`)
  }
}
for (const c of block.ownVideos) {
  const { html, elements } = await site.render(c.page)
  const videos = elements.filter((node) => node.tagName === "video")
  if (videos.length !== 1) { failures.push(`${c.page}: ${videos.length} videos, expected one (${html.slice(0, 160)})`); continue }
  const written = (value) => (value === undefined || value === null ? null : String(value))
  const { width, height, style } = videos[0].properties
  const read = { width: written(width), height: written(height), style: written(style) }
  if (JSON.stringify(read) !== JSON.stringify(c.expect)) failures.push(`${c.page}: ${JSON.stringify(read)}, expected ${JSON.stringify(c.expect)}`)
}
for (const c of block.ownPictures) {
  const { html, elements } = await site.render(c.page)
  const pictures = elements.filter((node) => node.tagName === "img")
  if (pictures.length !== 1) { failures.push(`${c.page}: ${pictures.length} pictures, expected one (${html.slice(0, 160)})`); continue }
  const written = (value) => (value === undefined || value === null ? null : String(value))
  const { width, height, alt } = pictures[0].properties
  const read = { width: written(width), height: written(height), alt: written(alt) }
  if (JSON.stringify(read) !== JSON.stringify(c.expect)) failures.push(`${c.page}: ${JSON.stringify(read)}, expected ${JSON.stringify(c.expect)}`)
}
// #1174: a page with a picture is the same to the byte with and without the
// change that shows a PDF and a sound file.
const before = await import(pathToFileURL(process.argv[4]).href)
let samePictures = 0
for (const c of [...block.cases.filter((one) => one.expect.picture), ...block.ownPictures]) {
  const now = (await site.render(c.page)).html
  const then = (await before.render(c.page)).html
  if (now !== then) failures.push(`${c.page}: a picture's HTML changed: ${now.slice(0, 160)}, before ${then.slice(0, 160)}`)
  samePictures += 1
}
if (samePictures <= block.ownPictures.length) failures.push("no picture case was compared")
if (JSON.stringify(site.rules.FALLBACK_TITLES) !== JSON.stringify(block.titles)) failures.push(`titles: videoRules.js has ${JSON.stringify(site.rules.FALLBACK_TITLES)}`)
if (JSON.stringify(site.rules.PLAYER_ATTRIBUTES) !== JSON.stringify(block.player.attributes)) failures.push(`attributes: videoRules.js has ${JSON.stringify(site.rules.PLAYER_ATTRIBUTES)}`)
if (JSON.stringify(site.rules.NOT_A_VIDEO) !== JSON.stringify(block.notes.notAVideo)) failures.push("notAVideo: videoRules.js says it differently")
console.log(JSON.stringify(failures))
"""


def main() -> int:
    block = contracts.section("shared-rules", "videoEmbeds")
    failures = []
    as_built = OFM_TS.with_name("ofm-as-a-build-leaves-it.ts")
    without_the_change = OFM_TS.with_name("ofm-without-pdf-and-sound-as-pictures.ts")
    path_as_built = PATH_TS.with_name("path-as-a-build-leaves-it.ts")
    work = Path(tempfile.mkdtemp(prefix="plantoir-video-rules-"))
    try:
        shutil.copyfile(PATH_TS, path_as_built)
        if not build_site.patch_pdf_page_in_capitals(path_as_built):
            failures.append("a build cannot keep the page of a PDF whose name ends in capitals: path.ts has changed shape")
        # OFM reads its addresses with the path.ts a build leaves too.
        stock = OFM_TS.read_text(encoding="utf-8")
        if stock.count('"../../util/path"') == 0:
            failures.append("ofm.ts no longer reads its addresses with path.ts")
        as_built.write_text(stock.replace('"../../util/path"', '"../../util/path-as-a-build-leaves-it"'), encoding="utf-8")
        if not build_site.patch_video_embed_size(as_built):
            failures.append("a build cannot give a teacher's own video its size: ofm.ts has changed shape")
        if not build_site.patch_picture_embed_size(as_built):
            failures.append("a build cannot give a teacher's own picture its size: ofm.ts has changed shape")
        if not build_site.patch_youtube_addresses(as_built):
            failures.append("a build cannot keep Quartz's YouTube step off a picture: ofm.ts has changed shape")
        shutil.copyfile(as_built, without_the_change)
        if not build_site.patch_pdf_and_sound_as_pictures(as_built):
            failures.append("a build cannot show a PDF or a sound file written as a picture: ofm.ts has changed shape")
        (work / "package.json").write_text('{"type": "module"}\n', encoding="utf-8")
        for name, ofm in (("site", as_built), ("before", without_the_change)):
            entry = (ENTRY.replace("__OFM__", json.dumps(str(ofm)))
                     .replace("__VIDEO__", json.dumps(str(TRANSFORMERS / "plantoirVideo.ts")))
                     .replace("__PATH__", json.dumps(str(path_as_built)))
                     .replace("__RULES__", json.dumps(str(TRANSFORMERS / "videoRules.js"))))
            (work / f"{name}.ts").write_text(entry, encoding="utf-8")
        (work / "build.mjs").write_text(BUILD, encoding="utf-8")
        (work / "runner.mjs").write_text(RUNNER, encoding="utf-8")
        (work / "block.json").write_text(json.dumps(dict(block, ownVideos=OWN_VIDEOS, ownPictures=OWN_PICTURES)), encoding="utf-8")
        for name in ("site", "before"):
            built = subprocess.run(["node", str(work / "build.mjs"), str(MODULES), str(work / f"{name}.ts"),
                                    str(work / f"{name}.mjs")], capture_output=True, text=True,
                                   env=dict(os.environ, NODE_PATH=str(MODULES)))
            if built.returncode != 0:
                break
        if built.returncode != 0:
            failures.append("the site's transformers did not bundle: " + (built.stderr or built.stdout).strip()[-600:])
        else:
            said = subprocess.run(["node", str(work / "runner.mjs"), str(work / "site.mjs"), str(work / "block.json"),
                                   str(work / "before.mjs")],
                                  capture_output=True, text=True)
            if said.returncode != 0:
                failures.append("the rules did not run in Node: " + said.stderr.strip()[-600:])
            else:
                failures.extend(json.loads(said.stdout.strip().splitlines()[-1]))
    finally:
        shutil.rmtree(work, ignore_errors=True)
        as_built.unlink(missing_ok=True)
        without_the_change.unlink(missing_ok=True)
        path_as_built.unlink(missing_ok=True)
    for failure in failures:
        print("   " + failure)
    print(f"{'FAIL' if failures else 'PASS'}: videoEmbeds cases through the site's own Markdown reader, "
          f"PlantoirVideo and Quartz's own YouTube step ({len(block['cases'])} cases, {len(OWN_VIDEOS)} videos and {len(OWN_PICTURES)} pictures of the teacher's own, {len(failures)} problem(s))")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
