// The light and the dark look of a Mermaid diagram (#1261, #1272).
//
// mermaid.inline.ts, as build_site.patch_mermaid_two_looks leaves it, draws with
// what is here. On paper a page is always in its light look (ruling 380), and a
// diagram cannot be drawn again as a print begins: Mermaid works a little at a
// time, and measured its words in the paper's own type, which cut them off. So on
// a dark page each diagram is drawn twice as the page opens, first light, kept
// beside it for the paper alone, and then dark for the screen.
// documentation/06-quartz-customizations.md, "F4".

export type Look = "light" | "dark"

// On a diagram from the moment it is asked for until it is drawn in the look
// asked for: what is in it until then may be the light drawing for the paper.
export const DRAWING = "data-plantoir-drawing"
// The light drawing beside a diagram on a dark page (print.scss shows it on
// paper in the diagram's place, and `display: none` keeps it from a screen, a
// screen reader and the Tab key).
export const FOR_PAPER = "plantoir-diagram-for-paper"

// One of the page's colours in either look, whichever it is shown in: read from
// the site's own stylesheet, so that nothing on the page changes for it.
export function lookColour(name: string, look: Look): string {
  let found = ""
  for (const sheet of document.styleSheets) {
    let rules: CSSRuleList
    try {
      rules = sheet.cssRules
    } catch {
      continue // Another website's stylesheet may not be read.
    }
    for (const rule of rules) {
      if (!(rule instanceof CSSStyleRule)) {
        continue
      }
      const selector = rule.selectorText.replace(/["'\s]/g, "")
      if (selector === ":root" || (look === "dark" && selector === ":root[saved-theme=dark]")) {
        found = rule.style.getPropertyValue(name).trim() || found
      }
    }
  }
  return found || getComputedStyle(document.documentElement).getPropertyValue(name)
}

// Mermaid's own colours for the kinds of diagram Quartz names none for. They are
// worked out from the page's accents, and left dark words on dark shapes: a
// timeline, a mind map, a Git graph, a journey (#1272). `tints` are the pie's,
// each apart from the page and from the others; brought nearer the page here until
// small words on them have room to spare, since Mermaid brightens some as it draws.
export function everyKindsColours(colours: Record<string, string>, tints: string[]) {
  const words = colours["--dark"]
  const page = colours["--light"]
  const line = colours["--darkgray"]
  const behind = (colour: string) => {
    let nearer = colour
    for (let step = 1; step <= 20 && contrast(nearer, words) < BEHIND_WORDS; step += 1) {
      nearer = mixed(colour, page, step / 20)
    }
    return nearer
  }
  const behindWords = tints.map(behind)
  const tint = (index: number) => (behindWords.length > 0 ? behindWords[index % behindWords.length] : page)
  const theme: Record<string, unknown> = {
    textColor: words,
    titleColor: words,
    nodeTextColor: words,
    // Behind a word on an arrow: the site's highlight, as strong as Mermaid's two
    // see-through layers of it were, but solid.
    edgeLabelBackground: behind(mixed(page, colours["--highlight"], 0.575)),
    // What stands behind a word on a line, in a row of a table.
    secondaryColor: tint(1),
    tertiaryColor: tint(0),
    secondaryTextColor: words,
    tertiaryTextColor: words,
    // A note is yellow, as paper notes are.
    noteBkgColor: behind(NOTE),
    noteTextColor: words,
    noteBorderColor: line,
    labelTextColor: words,
    loopTextColor: words,
    signalTextColor: words,
    actorTextColor: words,
    attributeBackgroundColorOdd: page,
    attributeBackgroundColorEven: page,
    relationLabelColor: words,
    requirementTextColor: words,
    // Gantt
    sectionBkgColor: page,
    altSectionBkgColor: page,
    sectionBkgColor2: page,
    gridColor: line,
    taskBkgColor: tint(0),
    activeTaskBkgColor: tint(1),
    // Finished is grey and critical is red, as in any Gantt chart.
    doneTaskBkgColor: behind(colours["--lightgray"]),
    critBkgColor: behind(CRITICAL),
    taskBorderColor: line,
    activeTaskBorderColor: line,
    doneTaskBorderColor: line,
    critBorderColor: CRITICAL,
    taskTextColor: words,
    taskTextDarkColor: words,
    taskTextLightColor: words,
    taskTextOutsideColor: words,
    taskTextClickableColor: words,
    // Git graph
    commitLabelColor: words,
    commitLabelBackground: page,
    tagLabelColor: words,
    tagLabelBackground: page,
    tagLabelBorder: line,
    xyChart: {
      backgroundColor: page,
      titleColor: words,
      xAxisTitleColor: words,
      xAxisLabelColor: words,
      xAxisTickColor: line,
      xAxisLineColor: line,
      yAxisTitleColor: words,
      yAxisLabelColor: words,
      yAxisTickColor: line,
      yAxisLineColor: line,
      plotColorPalette: [colours["--secondary"], line, colours["--tertiary"], colours["--gray"]].join(","),
    },
  }
  for (let index = 0; index < 12; index += 1) {
    theme["cScale" + index] = tint(index)
    theme["cScaleLabel" + index] = words
    theme["cScaleInv" + index] = line
  }
  for (let index = 0; index < 8; index += 1) {
    theme["git" + index] = tint(index)
    theme["gitInv" + index] = line
    theme["gitBranchLabel" + index] = words
  }
  return theme
}

const BEHIND_WORDS = 7
const NOTE = "#fff5ad"
const CRITICAL = "#d92d20"

// A colour's channels, 0 to 255, from `#abc`, `#aabbcc` or `rgb(…)`.
function channels(colour: string): number[] {
  const text = colour.trim()
  if (!text.startsWith("#")) {
    return (text.match(/[\d.]+/g) ?? []).map(Number)
  }
  const long = text.length < 6 ? text.replace(/[^#]/g, (digit: string) => digit + digit) : text
  return [1, 3, 5].map((start) => parseInt(long.slice(start, start + 2), 16))
}

function mixed(from: string, to: string, amount: number): string {
  const end = channels(to)
  const parts = channels(from).slice(0, 3).map((value, index) => Math.round(value + (end[index] - value) * amount))
  return "#" + parts.map((value) => value.toString(16).padStart(2, "0")).join("")
}

const contrast = (one: string, two: string) => apart(brightness(one) ?? 0, brightness(two) ?? 0)

// The light drawing just made in each diagram, moved beside it for the paper.
export function keepForPaper(diagrams: HTMLElement[]) {
  for (const diagram of diagrams) {
    const drawing = diagram.querySelector(":scope > svg")
    if (!drawing) {
      continue
    }
    const kept = document.createElement("code")
    kept.className = FOR_PAPER
    kept.appendChild(drawing)
    diagram.after(kept)
  }
}

export function takeFromPaper(diagram: HTMLElement) {
  for (const kept of diagram.parentElement?.querySelectorAll(`:scope > .${FOR_PAPER}`) ?? []) {
    kept.remove()
  }
}

// Some kinds call their arrowheads the same in every drawing, and a browser takes
// the first of that name on the page: another diagram's, or the dark one's on
// paper. So each name within a drawing becomes its own; Mermaid's name for the
// whole drawing is one already.
function ownNames(drawing: Element) {
  const names = new Map<string, string>()
  for (const element of drawing.querySelectorAll("[id]")) {
    names.set(element.id, `${drawing.id}-${element.id}`)
    element.id = names.get(element.id) as string
  }
  const renamed = (text: string) =>
    text.replace(/#([\w:.-]+)/g, (whole: string, name: string) => (names.has(name) ? "#" + names.get(name) : whole))
  // A drawing's own title and description, for a screen reader, are named on it.
  for (const element of [drawing, ...drawing.querySelectorAll("*")]) {
    for (const attribute of Array.from(element.attributes)) {
      if (attribute.name === "aria-labelledby" || attribute.name === "aria-describedby") {
        attribute.value = attribute.value.replace(/[^\s]+/g, (name: string) => names.get(name) ?? name)
        continue
      }
      const aReference = attribute.value.includes("url(") || (attribute.localName === "href" && attribute.value.startsWith("#"))
      if (aReference) {
        attribute.value = renamed(attribute.value)
      }
    }
  }
  for (const style of drawing.querySelectorAll("style")) {
    style.textContent = renamed(style.textContent ?? "")
  }
}

// How bright a colour is as WCAG counts it; null for none to see.
function brightness(colour: string): number | null {
  const parts = channels(colour)
  if (parts.length < 3 || parts[3] === 0) {
    return null
  }
  const linear: number[] = []
  for (const part of parts.slice(0, 3)) {
    const value = part / 255
    linear.push(value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4)
  }
  return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2]
}

const apart = (one: number, two: number) => (Math.max(one, two) + 0.05) / (Math.min(one, two) + 0.05)

// What is put right in each drawing just made.
export function finishDrawings(diagrams: HTMLElement[]) {
  for (const diagram of diagrams) {
    const drawing = diagram.querySelector(":scope > svg")
    if (drawing) {
      ownNames(drawing)
    }
  }
  wordsOnColouredBoxes(diagrams)
}

// A box the teacher coloured (`style`, `classDef`) without a colour for its words
// keeps its colour, and its words become black or white, whichever is read better,
// when the page's own colour cannot be read on it.
function wordsOnColouredBoxes(diagrams: HTMLElement[]) {
  for (const diagram of diagrams) {
    // A C4 diagram writes each word's colour where the site's own colour for the
    // words of a page overrides it: dark words on its dark blue boxes.
    for (const word of diagram.querySelectorAll<SVGElement>('svg[aria-roledescription="c4"] g.person-man text[fill]')) {
      word.style.setProperty("fill", word.getAttribute("fill"))
    }
    for (const box of diagram.querySelectorAll("svg g.node")) {
      const shape = box.querySelector<SVGElement>(":scope > :is(rect, circle, ellipse, polygon, path), :scope > g:not(.label) > path")
      if (!shape || shape.style.getPropertyValue("fill") === "") {
        continue
      }
      const behind = brightness(getComputedStyle(shape).fill)
      if (behind === null) {
        continue
      }
      for (const word of box.querySelectorAll<HTMLElement | SVGElement>("foreignObject :is(span, p, div), text, tspan")) {
        const property = word instanceof SVGElement ? "fill" : "color"
        const colour = brightness(getComputedStyle(word).getPropertyValue(property))
        if (colour === null || apart(colour, behind) >= 4.5) {
          continue
        }
        const readable = apart(behind, 0) >= apart(behind, 1) ? "#000" : "#fff"
        word.style.setProperty(property, readable, "important")
      }
    }
  }
}
