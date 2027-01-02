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
// Not named as the print marks are: this code is in pages that did not ask to print (#454).
export const DRAWING = "data-diagram-drawing"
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

// Mermaid works out from the page's accents the colours Quartz does not name
// (`own`: what it makes of them), and left dark words on dark shapes: a timeline, a
// mind map, a Git graph, a journey (#1272). A shape keeps its colour when the page's
// words can be read on it, and otherwise becomes lighter or darker, in the same hue,
// until they can. Two things that mean something different never become alike.
export function everyKindsColours(colours: Record<string, string>, own: Record<string, any>) {
  const words = colours["--dark"]
  const page = colours["--light"]
  const line = colours["--darkgray"]
  // Mermaid brightens some boxes as it draws them: read on both.
  const readable = (colour: string, room: number) =>
    Math.min(contrast(colour, words), contrast(brightened(colour), words)) >= room
  const behind = (colour: string, enough = WORDS_READ) => {
    if (readable(colour, enough)) {
      return colour
    }
    const lighter = contrast(words, "#fff") > contrast(words, "#000")
    const [hue, full, start] = hueOf(colour)
    let light = start
    // Almost black and almost white have a hue nobody sees until it is moved.
    const strength = start < 0.15 || start > 0.85 ? Math.min(full, 0.45) : full
    let nearer = colour
    for (let step = 0; step < 100 && !readable(nearer, BEHIND_WORDS); step += 1) {
      light = Math.max(0, Math.min(1, light + (lighter ? 0.01 : -0.01)))
      nearer = ofHue(hue, strength, light)
    }
    return nearer
  }
  // The first of some colours that can be told from all of those.
  const apartFrom = (others: string[], wanted: string[], enough = TOLD_APART) => {
    const nearest = (colour: string) => Math.min(...others.map((other) => difference(colour, other)))
    let best = wanted[0]
    for (const colour of wanted) {
      if (nearest(colour) >= enough) {
        return colour
      }
      if (nearest(colour) > nearest(best)) {
        best = colour
      }
    }
    return best
  }
  const turned = (colour: string) => {
    const [hue, strength, light] = hueOf(colour)
    return [0, 40, -40, 80, -80, 120, -120, 180].map((by) => ofHue(hue + by, Math.max(strength, by === 0 ? 0 : 0.35), light))
  }
  const accents = [colours["--secondary"], colours["--tertiary"]]
  const finished = behind(own.doneTaskBkgColor)
  const critical = behind(own.critBkgColor)
  // Strong, with black or white words (finishDrawings), and never a red or a grey.
  const redOrGrey = (colour: string) => {
    const [hue, strength] = hueOf(colour)
    return strength < 0.1 || (strength > 0.3 && Math.abs(((hue + 540) % 360) - 180) < 25)
  }
  const underWay = apartFrom([page, finished, critical], [...accents, BLUE].filter((colour) => !redOrGrey(colour)), 0.15)
  const theme: Record<string, unknown> = {
    textColor: words,
    titleColor: words,
    nodeTextColor: words,
    // Behind a word on an arrow: the site's highlight, as strong as Mermaid's two
    // see-through layers of it were, but solid.
    edgeLabelBackground: behind(mixed(page, colours["--highlight"], 0.575), BEHIND_WORDS),
    // What stands behind a word on a line, in a row of a table.
    secondaryColor: behind(colours["--secondary"]),
    tertiaryColor: behind(colours["--tertiary"]),
    secondaryTextColor: words,
    tertiaryTextColor: words,
    noteBkgColor: behind(own.noteBkgColor),
    noteTextColor: words,
    labelTextColor: words,
    loopTextColor: words,
    signalTextColor: words,
    actorTextColor: words,
    attributeBackgroundColorOdd: behind(own.attributeBackgroundColorOdd),
    attributeBackgroundColorEven: behind(own.attributeBackgroundColorEven),
    relationLabelColor: words,
    requirementTextColor: words,
    // Gantt: to do is an outline, finished is grey, critical is red, and under way
    // is the course's accent, or its second, or blue, when those are red or grey.
    taskBkgColor: page,
    taskBorderColor: line,
    activeTaskBkgColor: underWay,
    activeTaskBorderColor: line,
    doneTaskBkgColor: finished,
    critBkgColor: critical,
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
    xyChart: {
      ...own.xyChart,
      titleColor: words,
      xAxisTitleColor: words,
      xAxisLabelColor: words,
      xAxisTickColor: line,
      xAxisLineColor: line,
      yAxisTitleColor: words,
      yAxisLabelColor: words,
      yAxisTickColor: line,
      yAxisLineColor: line,
      plotColorPalette: plots(own.xyChart, [accents[0], ...STRONG, accents[1]], apartFrom).join(","),
    },
  }
  // A timeline and a mind map. In a course whose page is white Mermaid makes most of
  // these one grey: one that cannot be told from its neighbour changes too.
  const scale: string[] = []
  for (let index = 0; index < 12; index += 1) {
    const wanted = own["cScale" + index]
    const before = scale.slice(-2)
    let colour = behind(wanted)
    if (before.length > 0 && (colour !== wanted || difference(colour, before[before.length - 1]) < THE_SAME)) {
      colour = apartFrom(before, turned(colour).map((one) => behind(one, BEHIND_WORDS)))
    }
    scale.push(colour)
    theme["cScale" + index] = colour
    theme["cScaleLabel" + index] = words
  }
  // A branch is a line on the page before it is a box with a name: it keeps a colour
  // that can be seen there, and the name on it is set in what can be read on it.
  const branches: string[] = [page]
  for (let index = 0; index < 8; index += 1) {
    const colour = apartFrom(branches, [...turned(own["git" + index]), ...STRONG])
    branches.push(colour)
    theme["git" + index] = colour
    theme["gitBranchLabel" + index] = contrast(colour, words) >= WORDS_READ ? words : readOn(brightness(colour) ?? 0)
    theme["fillType" + index] = behind(own["fillType" + index])
  }
  return theme
}

// A chart's bars and lines, in Mermaid's own colours when they can be seen on it.
function plots(chart: Record<string, string>, instead: string[], apartFrom: (others: string[], wanted: string[], enough: number) => string) {
  const wanted = chart.plotColorPalette.split(",")
  const seen = (colour: string) => contrast(colour, chart.backgroundColor) >= 2
  if (wanted.slice(0, 2).every(seen)) {
    return wanted
  }
  const chosen = [chart.backgroundColor]
  for (let index = 0; index < 5; index += 1) {
    chosen.push(apartFrom(chosen, instead.filter((colour) => seen(colour) && !chosen.includes(colour)), 0.15))
  }
  return chosen.slice(1)
}

const BEHIND_WORDS = 7
const WORDS_READ = 5
// The least difference that is seen at a glance between two boxes (OKLab).
const TOLD_APART = 0.08
// Under this two colours are taken for one.
const THE_SAME = 0.01
const CRITICAL = "#d92d20"
const BLUE = "#2a78c2"
const STRONG = ["#c2570c", BLUE, "#2b8a4b", "#a23e9c", "#8a6d00"]

// A colour's channels, 0 to 255, however it is written.
const paint = document.createElement("canvas").getContext("2d") as CanvasRenderingContext2D
function channels(colour: string): number[] {
  paint.fillStyle = "#000"
  paint.fillStyle = colour
  const text = String(paint.fillStyle)
  if (!text.startsWith("#")) {
    return (text.match(/[\d.]+/g) ?? []).map(Number)
  }
  return [1, 3, 5].map((start) => parseInt(text.slice(start, start + 2), 16))
}

const written = (parts: number[]) =>
  "#" + parts.map((value) => Math.round(Math.max(0, Math.min(255, value))).toString(16).padStart(2, "0")).join("")

function mixed(from: string, to: string, amount: number): string {
  const end = channels(to)
  return written(channels(from).slice(0, 3).map((value, index) => value + (end[index] - value) * amount))
}

const brightened = (colour: string) => written(channels(colour).slice(0, 3).map((value) => value * 1.2))

// Hue in degrees, strength and lightness from 0 to 1 (HSL), and back.
function hueOf(colour: string): number[] {
  const [red, green, blue] = channels(colour).map((value) => value / 255)
  const most = Math.max(red, green, blue)
  const range = most - Math.min(red, green, blue)
  const light = most - range / 2
  if (range === 0) {
    return [0, 0, light]
  }
  const sixth = most === red ? (green - blue) / range : most === green ? 2 + (blue - red) / range : 4 + (red - green) / range
  return [sixth * 60, range / (1 - Math.abs(2 * light - 1)), light]
}

const ofHue = (hue: number, strength: number, light: number) =>
  written(channels(`hsl(${(hue + 360) % 360}, ${strength * 100}%, ${light * 100}%)`))

// How different two colours look (OKLab): 0 for the same, 1 for black and white.
function difference(one: string, two: string): number {
  const [first, second] = [one, two].map((colour) => {
    const [red, green, blue] = channels(colour).slice(0, 3).map(linear)
    const l = Math.cbrt(0.4122 * red + 0.5363 * green + 0.0514 * blue)
    const m = Math.cbrt(0.2119 * red + 0.6807 * green + 0.1074 * blue)
    const s = Math.cbrt(0.0883 * red + 0.2817 * green + 0.6300 * blue)
    return [0.2105 * l + 0.7936 * m - 0.0041 * s, 1.978 * l - 2.4286 * m + 0.4506 * s, 0.0259 * l + 0.7828 * m - 0.8087 * s]
  })
  return Math.hypot(...first.map((value, index) => value - second[index]))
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
  const parts = colour === "none" ? [] : channels(colour)
  if (parts.length < 3 || parts[3] === 0) {
    return null
  }
  const [red, green, blue] = parts.slice(0, 3).map(linear)
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue
}

function linear(part: number): number {
  const value = part / 255
  return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4
}

const apart = (one: number, two: number) => (Math.max(one, two) + 0.05) / (Math.min(one, two) + 0.05)

// Black or white, whichever is read better on a colour this bright.
const readOn = (behind: number) => (apart(behind, 0) >= apart(behind, 1) ? "#000" : "#fff")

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
    // A task under way in a Gantt chart, its words inside it.
    for (const word of diagram.querySelectorAll<SVGElement>('svg text.taskText[class*=" activeText"]')) {
      const task = word.ownerDocument.getElementById(word.id.replace(/-text$/, ""))
      const behind = task && brightness(getComputedStyle(task).fill)
      if (typeof behind === "number") {
        word.style.setProperty("fill", readOn(behind), "important")
      }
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
        word.style.setProperty(property, readOn(behind), "important")
      }
    }
  }
}
