// Circuits students can try, from a page's own fences (#487): the site's half.
//
// The build (scripts/circuits.py) has already read every ```circuit fence on
// the pages students can see, checked the circuit each names, put it in
// quartz/static/circuit-files/, and left what the site needs in
// quartz/plantoir-circuits/manifest.json. This only PLACES them, in two
// stages, as plantoirPhet.ts does:
//
// * markdown stage - a fence the manifest knows becomes `<figure
//   class="pl-figure pl-circuit">` holding nothing but a figcaption with its
//   description (hidden on screen; what a screen reader reads). An mdast node
//   with data.hName, never a raw html node, so the quiz reader sees a figure.
// * html stage - the card goes in: the teacher's picture when there is one,
//   the description, the button that opens the circuit (circuits.inline.ts
//   makes the frame only then), what a printout says, and the link to the
//   simulator's licence and source, under every card
//   (circuitFences.licence).
//
// A fence the manifest does not know stays the plain code block it always
// was: a site with no circuits is byte for byte as before.

import { Root as MdRoot, Code } from "mdast"
import { Element, Root as HtmlRoot, ElementContent } from "hast"
import { visit } from "unist-util-visit"
import { readFileSync, statSync } from "fs"
import { join } from "path"
import { QuartzTransformerPlugin } from "../types"
import { FullSlug, pathToRoot } from "../../util/path"
// @ts-ignore - plain JavaScript, shared with the figures transformer
import { keyOf } from "./figureRules.js"

type Entry = {
  ok: boolean
  alt: string
  circuit: string
  picture: string | null
  query: string
}
type Manifest = {
  words: Record<string, string>
  size: string
  engine: string
  licencePage: string
  // By page (its path in the site's content, NFC), then by fence key.
  pages: Record<string, Record<string, Entry>>
}

const WORKSPACE = join("quartz", "plantoir-circuits")
const LANGUAGE = "circuit"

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

function circuitsOf(known: Manifest, file: { data: { relativePath?: unknown } }): Record<string, Entry> | null {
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

function filled(template: string, values: Record<string, string>): string {
  return template.replace(/\{([A-Za-z]+)\}/g, (whole, name) => (name in values ? values[name] : whole))
}

export const PlantoirCircuits: QuartzTransformerPlugin = () => ({
  name: "PlantoirCircuits",
  markdownPlugins() {
    return [
      () => (tree: MdRoot, file) => {
        const known = manifest()
        const circuits = known === null ? null : circuitsOf(known, file)
        if (circuits === null) {
          return
        }
        visit(tree, "code", (node: Code, index, parent) => {
          if ((node.lang ?? "") !== LANGUAGE || parent === undefined || index === undefined) {
            return
          }
          const key: string = keyOf(node.value)
          const entry = circuits[key]
          if (entry === undefined || !entry.ok) {
            return
          }
          parent.children[index] = {
            type: "plantoirCircuit",
            data: {
              hName: "figure",
              hProperties: { className: ["pl-figure", "pl-circuit"], dataCircuitKey: key },
              hChildren: [element("figcaption", { className: ["pl-sr-only"] }, [text(entry.alt)])],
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
        const circuits = known === null ? null : circuitsOf(known, file)
        if (known === null || circuits === null) {
          return
        }
        const words = known.words
        const root = pathToRoot(file.data.slug as FullSlug)
        visit(tree, "element", (node: Element) => {
          if (node.tagName !== "figure" || !classesOf(node).includes("pl-circuit")) {
            return
          }
          const entry = circuits[String(node.properties?.dataCircuitKey ?? "")]
          if (entry === undefined) {
            return
          }
          node.properties.dataCircuit = JSON.stringify({
            circuit: `${root}/${entry.circuit}`,
            url: `${root}/${known.engine}index.html?${entry.query}`,
            title: entry.alt,
            loading: words.loading,
            couldNotLoad: words.couldNotLoad,
          })
          const children: ElementContent[] = []
          if (entry.picture !== null) {
            children.push(
              element(
                "img",
                {
                  className: ["pl-circuit-picture"],
                  src: `${root}/${entry.picture}`,
                  alt: "",
                  loading: "lazy",
                  decoding: "async",
                },
                [],
              ),
            )
          }
          children.push(
            // The box the simulator opens in, not there at all until a tap.
            // Its live region says the circuit is on its way, once.
            element("div", { className: ["pl-circuit-stage"], hidden: true }, [
              element("div", { className: ["pl-circuit-loading"], role: "status", ariaLive: "polite" }, []),
            ]),
            element("p", { className: ["pl-circuit-description"], ariaHidden: "true" }, [text(entry.alt)]),
            element("div", { className: ["pl-circuit-controls"] }, [
              element("button", { type: "button", className: ["pl-circuit-open"] }, [
                text(filled(words.open, { size: known.size })),
              ]),
              element("button", { type: "button", className: ["pl-circuit-again"], hidden: true }, [
                text(words.startOver),
              ]),
              // The router leaves this link alone: the page it opens is the
              // simulator's own, not one of the course's.
              element(
                "a",
                {
                  className: ["pl-circuit-licence"],
                  href: `${root}/${known.licencePage}`,
                  rel: ["license"],
                  dataRouterIgnore: "",
                },
                [text(words.licence)],
              ),
            ]),
            element("p", { className: ["pl-circuit-message"], role: "status", hidden: true }, []),
            element("p", { className: ["pl-circuit-print-note"] }, [text(words.printNote)]),
          )
          const caption = node.children.find(
            (child) => child.type === "element" && child.tagName === "figcaption",
          ) as Element | undefined
          node.children = caption !== undefined ? [...children, caption] : children
        })
      },
    ]
  },
})
