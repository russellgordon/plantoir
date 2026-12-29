// 3D models a student can turn (#691): the site's half.
//
// The build (scripts/models.py) has already turned each embed of a model
// into a ```3d block, read every such block on the pages students can see,
// found and looked into each model's file, and left what the site needs in
// quartz/plantoir-models/manifest.json. This only PLACES them, in two
// stages, as plantoirGeoGebra.ts does:
//
// * markdown stage - a block the manifest knows becomes `<figure
//   class="pl-figure pl-model">` holding nothing but its figcaption: the
//   title and the description, which show on screen and on paper. Built as an
//   mdast node with data.hName, never a raw html node, so the self-check
//   quizzes see a figure, and Description reads the description and never the
//   block's lines.
// * html stage - the card goes in: the teacher's picture when one is named,
//   the button that says the size (models.inline.ts loads the viewer only
//   then), the buttons that turn the model, the download link when the
//   teacher asked for one, and the line paper has.
//
// A block the manifest does not know (a site with no model, one that cannot
// be shown) stays the plain code block it always was.
//
// The model's file and the picture are published once each, by the site's own
// emitter (siteFiles.declareRule); the addresses are made here with its own
// slugifyFilePath, so the two cannot disagree.

import { Root as MdRoot, Code } from "mdast"
import { Element, Root as HtmlRoot, ElementContent } from "hast"
import { visit } from "unist-util-visit"
import { readFileSync, statSync } from "fs"
import { join } from "path"
import { QuartzTransformerPlugin } from "../types"
import { FilePath, FullSlug, pathToRoot, slugifyFilePath } from "../../util/path"
// @ts-ignore - plain JavaScript, shared with the figures transformer
import { keyOf } from "./figureRules.js"

type Entry = {
  ok: boolean
  title: string | null
  alt: string | null
  kind: string
  // How many triangles a binary STL holds; null for the text kind and a GLB.
  triangles: number | null
  height: number
  view: { azimuth: number; elevation: number; distance: number }
  colour: string
  colourAsked: boolean
  download: boolean
  // Paths in the site's content.
  model: string
  picture: string | null
  size: string
}
type Manifest = {
  words: Record<string, string>
  steps: { turn: number; tilt: number; zoom: number }
  // By page (its path in the site's content, NFC), then by block key.
  pages: Record<string, Record<string, Entry>>
}

const WORKSPACE = join("quartz", "plantoir-models")
const LANGUAGE = "3d"
// The buttons under an open model, in order (modelFences.page.controls).
const CONTROLS = ["turnLeft", "turnRight", "tiltUp", "tiltDown", "zoomIn", "zoomOut", "reset"]

let cached: { stamp: number; manifest: Manifest | null } | null = null

function manifest(): Manifest | null {
  const path = join(process.cwd(), WORKSPACE, "manifest.json")
  let stamp = -1
  try {
    stamp = statSync(path).mtimeMs
  } catch {
    cached = null
    return null
  }
  if (cached === null || cached.stamp !== stamp) {
    try {
      cached = { stamp, manifest: JSON.parse(readFileSync(path, "utf-8")) as Manifest }
    } catch {
      cached = { stamp, manifest: null }
    }
  }
  return cached.manifest
}

// This page's models, by block key, or null.
function modelsOf(known: Manifest, file: { data: { relativePath?: unknown } }): Record<string, Entry> | null {
  const page = String(file.data.relativePath ?? "").normalize("NFC")
  return known.pages?.[page] ?? null
}

function text(value: string): ElementContent {
  return { type: "text", value }
}

function element(tagName: string, properties: Record<string, unknown>, children: ElementContent[]): Element {
  return { type: "element", tagName, properties: properties as Element["properties"], children }
}

function classesOf(node: Element): string[] {
  const value = node.properties?.className
  if (Array.isArray(value)) {
    return value.map((item) => String(item))
  }
  return typeof value === "string" ? value.split(/\s+/) : []
}

function caption(entry: Entry): Element {
  const lines: ElementContent[] = []
  if (entry.title) {
    lines.push(element("strong", { className: ["pl-model-title"] }, [text(entry.title)]))
  }
  if (entry.alt) {
    if (lines.length > 0) {
      // Read as two sentences by a page's description, which joins the text.
      lines.push(text(" "))
    }
    lines.push(element("span", { className: ["pl-model-description"] }, [text(entry.alt)]))
  }
  return element("figcaption", {}, lines)
}

// Content paths of the course's files this page uses that its tree does not
// name as an address (#901): the site's emitter carries them.
declare module "vfile" {
  interface DataMap {
    plantoirFiles: string[]
  }
}

export const PlantoirModels: QuartzTransformerPlugin = () => ({
  name: "PlantoirModels",
  markdownPlugins() {
    return [
      () => (tree: MdRoot, file) => {
        const known = manifest()
        const models = known === null ? null : modelsOf(known, file)
        if (models === null) {
          return
        }
        visit(tree, "code", (node: Code, index, parent) => {
          if ((node.lang ?? "") !== LANGUAGE || parent === undefined || index === undefined) {
            return
          }
          const key: string = keyOf(node.value)
          const entry = models[key]
          if (entry === undefined || !entry.ok) {
            return
          }
          parent.children[index] = {
            type: "plantoirModel",
            data: {
              hName: "figure",
              hProperties: { className: ["pl-figure", "pl-model"], dataModelKey: key },
              hChildren: [caption(entry)],
            },
          } as unknown as Code
        })
      },
    ]
  },
  htmlPlugins() {
    return [
      () => (tree: HtmlRoot, file) => {
        const known = manifest()
        const models = known === null ? null : modelsOf(known, file)
        if (known === null || models === null) {
          return
        }
        const words = known.words
        const root = pathToRoot(file.data.slug as FullSlug)
        visit(tree, "element", (node: Element) => {
          if (node.tagName !== "figure" || !classesOf(node).includes("pl-model")) {
            return
          }
          const entry = models[String(node.properties?.dataModelKey ?? "")]
          if (entry === undefined) {
            return
          }
          const model = slugifyFilePath(entry.model as FilePath)
          const declared = file.data.plantoirFiles ?? []
          declared.push(entry.model)
          if (entry.picture !== null) {
            declared.push(entry.picture)
          }
          file.data.plantoirFiles = declared

          const description = [entry.title, entry.alt].filter((said) => said).join(". ")
          // The file's address from the top of the site, which the check of a
          // site's files reads (siteFiles.addresses, fromSiteRoot).
          node.properties.dataModelFile = model
          node.properties.dataModel = JSON.stringify({
            root,
            kind: entry.kind,
            triangles: entry.triangles,
            view: entry.view,
            steps: known.steps,
            colour: entry.colour,
            colourAsked: entry.colourAsked,
            description,
            loading: words.loading,
            couldNotOpen: words.couldNotOpen,
            cannotDraw: words.cannotDraw,
          })
          node.properties.style = `--pl-model-height: ${entry.height}px`

          const card: ElementContent[] = []
          if (entry.picture !== null) {
            card.push(
              element(
                "img",
                {
                  className: ["pl-model-picture"],
                  src: `${root}/${slugifyFilePath(entry.picture as FilePath)}`,
                  alt: "",
                  loading: "lazy",
                  decoding: "async",
                },
                [],
              ),
            )
          }
          card.push(
            element("button", { type: "button", className: ["pl-model-open"] }, [
              text(words.openModel.replace("{size}", entry.size)),
            ]),
            // Empty until a press, so a screen reader hears the words once.
            element("div", { className: ["pl-model-loading"], role: "status", ariaLive: "polite" }, []),
          )
          const controls = CONTROLS.map((name) =>
            element("button", { type: "button", className: ["pl-model-control"], dataModelPress: name }, [
              text(words[name]),
            ]),
          )
          node.children.push(
            element("div", { className: ["pl-model-card"] }, card),
            element("div", { className: ["pl-model-view"], hidden: true }, []),
            element(
              "div",
              { className: ["pl-model-controls"], role: "group", ariaLabel: words.controls, hidden: true },
              controls,
            ),
            element("p", { className: ["pl-model-message"], role: "status", hidden: true }, []),
          )
          if (entry.download) {
            const name = entry.model.split("/").pop() ?? ""
            // Left to the browser: the site's router would fetch the file and
            // go to its address, and the download and its name would be lost.
            node.children.push(
              element("p", { className: ["pl-model-download"] }, [
                element("a", { href: `${root}/${model}`, download: name, dataRouterIgnore: true }, [
                  text(words.download),
                ]),
              ]),
            )
          }
          node.children.push(element("p", { className: ["pl-model-print-note"] }, [text(words.printNote)]))
        })
      },
    ]
  },
})
