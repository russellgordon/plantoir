// Two things a diagram tells apart by their colour stay apart (#1272): the states of
// a Gantt chart's tasks, a Git graph's branches, a chart's bars and its line, and the
// neighbours in a timeline, a mind map, a journey and a pie. Words that can be read
// say nothing of this: a task under way and a finished one were once both grey.

// Seen at a glance between two boxes side by side; and not one colour, for two
// neighbours that their places and their words tell apart as well (OKLab: black to
// white is 1).
export const APART = 0.08
export const NEIGHBOURS_APART = 0.01

// Run in the page: for each drawing, what it tells apart and the colours of it.
export const COLOURS_TOLD_APART = () => {
  const found = []
  const colourOf = (element, property) => getComputedStyle(element)[property]
  const numbered = (drawing, selector, name, property) => {
    const colours = new Map()
    for (const element of drawing.querySelectorAll(selector)) {
      const number = (element.closest(`[class*="${name}"]`)?.getAttribute("class") ?? "").match(new RegExp(`${name}(-?\\d+)`))?.[1]
      if (number !== undefined && !colours.has(number)) colours.set(number, colourOf(element, property))
    }
    return [...colours].sort((one, two) => Number(one[0]) - Number(two[0])).map(([, colour], index) => [`${index + 1}`, colour])
  }
  for (const drawing of document.querySelectorAll("article pre > code.mermaid > svg")) {
    const kind = drawing.getAttribute("aria-roledescription")
    const page = ["the page", getComputedStyle(document.documentElement).getPropertyValue("--light").trim()]
    const add = (every, colours) => found.push({ kind, every, colours })
    if (kind === "gantt") {
      const states = new Map()
      for (const task of drawing.querySelectorAll("rect.task")) {
        const state = { task: "to do", active: "under way", done: "finished", crit: "critical" }[task.getAttribute("class").match(/\b(task|active|done|crit)\d/)?.[1]]
        if (state) states.set(state, colourOf(task, "fill"))
      }
      add(true, [...states])
    }
    if (kind === "gitGraph") add(true, [page, ...numbered(drawing, "path.arrow", "arrow", "stroke")])
    if (kind === "xychart") {
      const ground = drawing.querySelector("rect.background")
      const plots = Array.from(drawing.querySelectorAll('[class*="bar-plot"] rect:first-child, [class*="line-plot"] path'))
      add(true, [["the chart's ground", colourOf(ground, "fill")], ...plots.map((plot) => [plot.tagName === "rect" ? "the bars" : "the line", colourOf(plot, plot.tagName === "rect" ? "fill" : "stroke")])])
    }
    if (kind === "timeline") add(false, numbered(drawing, ".timeline-node path.node-bkg", "section-", "fill"))
    if (kind === "mindmap") add(false, numbered(drawing, "path.edge", "section-edge-", "stroke"))
    if (kind === "journey") add(false, numbered(drawing, "rect.journey-section", "section-type-", "fill"))
    if (kind === "pie") add(false, Array.from(drawing.querySelectorAll("path.pieCircle")).map((slice, index) => [`slice ${index + 1}`, colourOf(slice, "fill")]))
  }
  return found
}

function inOklab(colour) {
  const text = colour.startsWith("#") ? [1, 3, 5].map((start) => parseInt(colour.slice(start, start + 2), 16)) : (colour.match(/[\d.]+/g) ?? []).slice(0, 3).map(Number)
  const [red, green, blue] = text.map((value) => (value / 255 <= 0.04045 ? value / 255 / 12.92 : ((value / 255 + 0.055) / 1.055) ** 2.4))
  const long = Math.cbrt(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue)
  const middle = Math.cbrt(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue)
  const short = Math.cbrt(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue)
  return [
    0.2104542553 * long + 0.793617785 * middle - 0.0040720468 * short,
    1.9779984951 * long - 2.428592205 * middle + 0.4505937099 * short,
    0.0259040371 * long + 0.7827717662 * middle - 0.808675766 * short,
  ]
}

export function colourApart(one, two) {
  const [first, second] = [inOklab(one), inOklab(two)]
  return Math.hypot(...first.map((value, index) => value - second[index]))
}

// The pairs in what COLOURS_TOLD_APART found that are too alike, and how many were judged.
export function tooAlike(found) {
  const alike = []
  let pairs = 0
  for (const { kind, every, colours } of found) {
    for (let index = 0; index < colours.length; index += 1) {
      for (let other = index + 1; other < (every ? colours.length : Math.min(index + 2, colours.length)); other += 1) {
        const difference = colourApart(colours[index][1], colours[other][1])
        pairs += 1
        if (!(difference >= (every ? APART : NEIGHBOURS_APART))) alike.push({ kind, every, said: `${kind}: ${colours[index][0]} and ${colours[other][0]} are too alike (${difference.toFixed(3)})` })
      }
    }
  }
  return { alike, pairs }
}
