// The statistical plots (#1093) of one page, measured in a browser and judged:
// for plots_draw.mjs (Chrome for Testing: a light page, a dark page, a phone)
// and rendered_features.mjs (the same browser and WebKit: a laptop, a phone and
// the page's print styles). The page is browser-checks/fixtures/rendered/Plots.md,
// which verify.sh also plants as its Plots Fixture.
//
//   MEASURE   an expression for the page: every plot, as it stands
//   judgePlots(seen, { paper, wide })   what is wrong with it, in words
//   THE_MISTAKE, judgeMistake(seen)   the block that cannot be drawn
//
// The page has one plot of every kind, and of every look a group's bars have.
// PLOTS is what each must show: `marks`, how many there are of what
// plot_drawing.py names, each to be seen on its own; `texts`, the same of its
// lettering; `looks`, how many bars each look of a group has, and `inEach`, how
// many looks there are when it is not three; `onEnd`, the names under the bars
// when they are too long to stand level; `rows`, what its Data line opens to,
// null for the one kind with no data.

import { readFileSync } from "node:fs"

const RULES = JSON.parse(readFileSync(new URL("../../contracts/shared-rules.json", import.meta.url), "utf-8")).plotFences
const { lettering: LETTERING, drawing: DRAWING } = RULES.look.contrast
const DATA_WORD = RULES.dataLine.word
const INSTEAD = RULES.errors.whatStudentsSee.words
// What is typed in the block with a mistake, and nowhere else on the site.
const TYPED = ["plantoirfifteen", "plantoir-mistake-title"]
// How far apart a colour's red, green and blue may be and still be a grey.
const GREY = 12

// The six looks a group's bars have, in order (plotFences.twoGroups.mostBars).
// Of those with lines: the layer that holds them, which ways they run, and what
// they are called.
const LOOKS = ["Solid", "Lined", "Pale", "Back", "Level", "Crossed"]
const WITH_LINES = {
  Lined: { layer: "Lines", ways: "slant", words: "slanted lines" },
  Back: { layer: "BackLines", ways: "back", words: "lines slanted the other way" },
  Level: { layer: "LevelLines", ways: "level", words: "level lines" },
  Crossed: { layer: "CrossedLines", ways: "back slant", words: "crossed lines" },
}

export const PLOTS = [
  { title: "Getting to school", marks: { bars: 4 }, rows: 2 },
  { title: "Ways to school", marks: { boxes: 2, medians: 2, whiskers: 4, whiskerEnds: 4, outliers: 1 }, texts: { names: 2 }, rows: 3 },
  { title: "Study and marks", marks: { points: 6, line: 1 }, rows: 7 },
  { title: "What the line missed", marks: { points: 6, zero: 1 }, rows: 7 },
  { title: "Friday’s quiz", marks: { dots: 6 }, rows: 2 },
  { title: "Minutes to school", marks: {}, texts: { stems: 5, leaves: 11, key: 1 }, rows: 1 },
  // The shading is a pale wash with no outline: the curve is what is judged.
  { title: "Seedlings", marks: { curve: 1 }, pale: { shade: 1 }, rows: null },
  { title: "Getting to school, a polygon", marks: { polygon: 1, corners: 7 }, rows: 2 },
  { title: "How we travel", marks: { barsSolid: 3 }, texts: { names: 3 }, rows: 4 },
  { title: "Two grades, side by side", marks: {}, looks: 2, texts: { names: 2, barNames: 3 }, rows: 3 },
  { title: "Two grades, stacked", marks: {}, looks: 2, texts: { names: 2, barNames: 3 }, rows: 3 },
  { title: "Heads in two flips", marks: { bars: 3 }, rows: 4 },
  { title: "Two grades, six ways", marks: {}, looks: 2, inEach: 6, texts: { names: 2, barNames: 6 }, rows: 3 },
  { title: "Books borrowed", marks: { barsSolid: 5 }, texts: { names: 5 }, onEnd: ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"], rows: 6 },
]
for (const plot of PLOTS) {
  if (!plot.looks) continue
  for (const look of LOOKS.slice(0, plot.inEach ?? 3)) {
    plot.marks["bars" + look] = plot.looks
    plot.marks["key" + look] = 1
  }
}

export const MEASURE = `
(async () => {
  await document.fonts.ready
  const wanted = ${JSON.stringify(PLOTS)}
  const withLines = ${JSON.stringify(WITH_LINES)}
  const canvas = document.createElement("canvas")
  canvas.width = canvas.height = 1
  const brush = canvas.getContext("2d", { willReadFrequently: true })
  // The colour as the screen has it: \`over\` first, then this one on it.
  const painted = (colour, opacity, over) => {
    brush.globalAlpha = 1
    brush.fillStyle = "rgb(" + over.join(",") + ")"
    brush.fillRect(0, 0, 1, 1)
    brush.globalAlpha = opacity
    brush.fillStyle = colour
    brush.fillRect(0, 0, 1, 1)
    return Array.from(brush.getImageData(0, 0, 1, 1).data).slice(0, 3)
  }
  const light = (colour) => {
    const parts = colour.map((value) => value / 255).map((value) => value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4)
    return 0.2126 * parts[0] + 0.7152 * parts[1] + 0.0722 * parts[2]
  }
  const contrast = (one, other) => {
    const [low, high] = [light(one), light(other)].sort((a, b) => a - b)
    return Math.round(((high + 0.05) / (low + 0.05)) * 100) / 100
  }
  const background = (element) => {
    for (let at = element; at; at = at.parentElement) {
      const colour = getComputedStyle(at).backgroundColor
      if (colour !== "rgba(0, 0, 0, 0)" && colour !== "transparent") return painted(colour, 1, [255, 255, 255])
    }
    return [255, 255, 255]
  }
  // What \`element\`'s fill and its outline paint on \`over\`; nothing of one that
  // cannot be seen.
  const paints = (element, over) => {
    const style = getComputedStyle(element)
    let opacity = 1
    for (let at = element; at && at.tagName !== "FIGURE"; at = at.parentElement) opacity *= Number(getComputedStyle(at).opacity)
    if (!element.checkVisibility({ visibilityProperty: true })) return []
    const found = []
    if (style.fill !== "none") found.push(painted(style.fill, opacity * Number(style.fillOpacity), over))
    if (style.stroke !== "none" && parseFloat(style.strokeWidth) >= 1) found.push(painted(style.stroke, opacity * Number(style.strokeOpacity), over))
    return found
  }
  // The faintest of them, each by its fill or its outline, whichever is more.
  const least = (elements, over) => {
    let lowest = null
    for (const element of elements) {
      const measured = Math.max(1, ...paints(element, over).map((colour) => contrast(colour, over)))
      if (lowest === null || measured < lowest) lowest = measured
    }
    return lowest
  }
  const shown = (element) => element.checkVisibility({ visibilityProperty: true }) && element.getBoundingClientRect().height > 0
  const plots = []
  Array.from(document.querySelectorAll(".center article figure.pl-statplot:not(.pl-figure-failed)")).forEach((figure, index) => {
    const svg = figure.querySelector(":scope > svg")
    svg.scrollIntoView({ block: "center", behavior: "instant" })
    const details = figure.querySelector("details.pl-statplot-data")
    const table = details ? details.querySelector("table") : null
    // A printer leaves the page's own background off: a plot is on the paper.
    const over = matchMedia("print").matches ? [255, 255, 255] : background(figure)
    const box = svg.getBoundingClientRect()
    const view = svg.viewBox.baseVal
    const all = (name, tags = "path, line") => Array.from(svg.querySelectorAll("." + name + "_marks > :is(" + tags + ")"))
    const marks = {}
    for (const kind of Object.keys({ ...wanted[index]?.marks, ...wanted[index]?.pale })) {
      const every = all(kind)
      let drawn = 0
      let covered = null
      for (const mark of every) {
        const size = mark.getBoundingClientRect()
        if (Math.max(size.width, size.height) >= 2) drawn += 1
        const met = document.elementFromPoint((size.left + size.right) / 2, (size.top + size.bottom) / 2)
        if (!svg.contains(met)) covered = met ? met.tagName.toLowerCase() + (met.id ? "#" + met.id : "") : "nothing"
      }
      // A box's median lies on the box, not on the page.
      const behind = kind === "medians" ? svg.querySelector(".boxes_marks > path") : null
      const under = behind ? painted(getComputedStyle(behind).fill, 1, over) : over
      marks[kind] = { drawn, covered, contrast: least(every, under) }
    }
    const texts = {}
    for (const kind of Object.keys(wanted[index]?.texts ?? {})) texts[kind] = all(kind, "text").filter((text) => text.textContent.trim() !== "" && shown(text)).length
    // The looks of a group's bars, and of its key, by lightness alone: the
    // lines on each bar that has them, and which way they run, any line on a bar
    // of another look, and how far the solid is from the pale.
    const looks = {}
    if (wanted[index]?.looks) {
      for (const part of ["bars", "key"]) {
        const lineLooks = Object.keys(withLines).filter((look) => all(part + look).length > 0)
        const lines = {}
        for (const look of lineLooks) {
          lines[look] = all(part + withLines[look].layer).filter((line) => least([line], over) >= ${DRAWING}).map((line) => {
            const across = Number(line.getAttribute("x2"))
            const down = Number(line.getAttribute("y2"))
            return { at: line.getBoundingClientRect(), way: down === 0 ? "level" : across * down > 0 ? "back" : "slant" }
          })
        }
        const onBar = (bar, some) => {
          const own = bar.getBoundingClientRect()
          return some.filter(({ at }) => {
            const across = (at.left + at.right) / 2
            const down = (at.top + at.bottom) / 2
            return across > own.left && across < own.right && down > own.top && down < own.bottom
          })
        }
        const missing = []
        let strayed = 0
        for (const look of lineLooks) {
          for (const bar of all(part + look)) {
            const ways = [...new Set(onBar(bar, lines[look]).map((line) => line.way))].sort().join(" ")
            if (ways !== withLines[look].ways && !missing.includes(look)) missing.push(look)
          }
          for (const other of ["Solid", "Pale", ...lineLooks]) {
            if (other !== look) for (const bar of all(part + other)) strayed += onBar(bar, lines[look]).length
          }
        }
        const [solid, pale] = ["Solid", "Pale"].map((look) => all(part + look))
        const fill = (bar) => bar ? painted(getComputedStyle(bar).fill, 1, over) : over
        looks[part] = {
          missing, strayed,
          solidFromPale: contrast(fill(solid[0]), fill(pale[0])),
        }
      }
    }
    // Names on end are taller than they are wide.
    const names = all("names", "text").map((text) => {
      const own = text.getBoundingClientRect()
      return { says: text.textContent, onEnd: own.height > own.width }
    })
    const letters = Array.from(svg.querySelectorAll("text")).filter((text) => text.textContent.trim() !== "")
    const outside = []
    const together = []
    const boxes = letters.map((text) => text.getBoundingClientRect())
    letters.forEach((text, at) => {
      const own = boxes[at]
      const past = Math.max(box.left - own.left, own.right - box.right, box.top - own.top, own.bottom - box.bottom)
      if (past > 0.5) outside.push(text.textContent + " (" + past.toFixed(1) + " px)")
      for (let other = at + 1; other < boxes.length; other += 1) {
        const across = Math.min(own.right, boxes[other].right) - Math.max(own.left, boxes[other].left)
        const down = Math.min(own.bottom, boxes[other].bottom) - Math.max(own.top, boxes[other].top)
        if (across > 1 && down > 3) together.push(text.textContent + " / " + letters[other].textContent)
      }
    })
    const scale = view.width > 0 ? box.width / view.width : 0
    const sizes = letters.map((text) => parseFloat(getComputedStyle(text).fontSize) * scale)
    let coloured = 0
    for (const mark of svg.querySelectorAll("path, line, text")) {
      if (paints(mark, over).some((colour) => Math.max(...colour) - Math.min(...colour) > ${GREY})) coloured += 1
    }
    // A table of many columns slides sideways in its own box, as every table of
    // a site does: how far that box reaches is what counts, when it slides.
    const slides = table?.closest(".table-container")
    const reach = slides && ["auto", "scroll"].includes(getComputedStyle(slides).overflowX) ? slides : table
    const caption = figure.querySelector(":scope > figcaption")
    plots.push({
      title: all("title", "text").map((text) => text.textContent.trim()).join(" "),
      described: caption?.textContent.trim() ?? "",
      captionShown: caption ? shown(caption) : false,
      coloured,
      width: Math.round(box.width * 10) / 10,
      height: Math.round(box.height * 10) / 10,
      shape: view.width > 0 && Math.abs(box.height / box.width - view.height / view.width) < 0.01,
      left: Math.round(box.left * 10) / 10,
      right: Math.round(box.right * 10) / 10,
      letters: letters.length,
      smallest: sizes.length > 0 ? Math.round(Math.min(...sizes) * 10) / 10 : 0,
      lettering: least(letters, over),
      marks, texts, looks, names,
      grid: least(svg.querySelectorAll(".role-axis-grid line"), over),
      axis: least(svg.querySelectorAll(".role-axis-tick line, .role-axis-domain line"), over),
      outside, together,
      open: details ? details.open : null,
      dataShown: details ? shown(details) : false,
      rows: table && table.checkVisibility() && table.getBoundingClientRect().height > 0 ? table.querySelectorAll("tr").length : 0,
      tableRight: reach ? Math.round(reach.getBoundingClientRect().right * 10) / 10 : 0,
      dataWord: details ? contrast(painted(getComputedStyle(details.querySelector("summary")).color, 1, over), over) : null,
      word: details ? details.querySelector("summary").textContent : null,
    })
  })
  return {
    theme: document.documentElement.getAttribute("saved-theme"),
    pageWide: document.documentElement.scrollWidth,
    plots,
  }
})()
`

// What one look at the page showed, against what it must. `wide` is the
// screen's own width: a phone's browser widens its window.innerWidth to fit a
// page that runs off the screen, so the page is not asked. On `paper` a plot
// is its picture alone, in black on white.
export function judgePlots(seen, { paper = false, wide = null } = {}) {
  const problems = []
  if (seen.plots.length !== PLOTS.length) problems.push(`${seen.plots.length} plots on the page, not ${PLOTS.length}`)
  if (wide !== null && seen.pageWide > wide + 1) problems.push(`the page is ${seen.pageWide} px wide on a screen ${wide} px wide`)
  seen.plots.forEach((plot, index) => {
    const wanted = PLOTS[index]
    if (!wanted) return
    const say = (what) => problems.push(`“${wanted.title}”: ${what}`)
    if (plot.title !== wanted.title) say(`the plot in its place is “${plot.title}”`)
    if (!plot.described.includes(wanted.title)) say(`a screen reader is told “${plot.described}”`)
    if (plot.width < 200 || plot.height < 60 || !plot.shape) say(`it is ${plot.width} by ${plot.height} px${plot.shape ? "" : ", out of its shape"}`)
    if (wide !== null && (plot.left < -0.5 || plot.right > wide + 0.5)) say(`it runs from ${plot.left} to ${plot.right} px on a screen ${wide} px wide`)
    for (const [kind, count] of Object.entries({ ...wanted.marks, ...wanted.pale })) {
      if (plot.marks[kind].drawn !== count) say(`${plot.marks[kind].drawn} of its ${count} ${kind} drawn`)
      else if (plot.marks[kind].covered !== null) say(`one of its ${kind} is covered by ${plot.marks[kind].covered}`)
      else if (wanted.marks[kind] && plot.marks[kind].contrast < DRAWING) say(`one of its ${kind} stands out by only ${plot.marks[kind].contrast} to 1`)
    }
    for (const [kind, count] of Object.entries(wanted.texts ?? {})) {
      if (plot.texts[kind] !== count) say(`${plot.texts[kind]} of its ${count} ${kind} written`)
    }
    for (const [part, look] of Object.entries(plot.looks)) {
      const where = part === "bars" ? "the bars of a group" : "the bars of its key"
      for (const missing of look.missing) say(`${where} cannot be told apart without colour: the ${WITH_LINES[missing].words} are not on the bar that has them`)
      if (look.strayed > 0) say(`${where} cannot be told apart without colour: ${look.strayed} lines are on a bar of another look`)
      if (look.solidFromPale < DRAWING) say(`${where} cannot be told apart without colour: the solid one is only ${look.solidFromPale} to 1 from the pale one`)
    }
    if (wanted.onEnd) {
      const standing = plot.names.filter((name) => name.onEnd).map((name) => name.says)
      if (standing.join("|") !== wanted.onEnd.join("|")) say(`its names are not all whole and set on end: “${plot.names.map((name) => name.says).join("”, “")}”`)
    } else if (wanted.marks.barsSolid && plot.names.some((name) => name.onEnd)) say("its names are set on end and have the room to stand level")
    if (plot.letters === 0) say("it has no lettering")
    if (plot.lettering < LETTERING) say(`lettering stands out from the page by only ${plot.lettering} to 1`)
    if (plot.outside.length > 0) say(`lettering cut off at the drawing's edge: ${plot.outside.join(", ")}`)
    if (plot.together.length > 0) say(`lettering on top of lettering: ${plot.together.join(", ")}`)
    if ((plot.open === null) !== (wanted.rows === null)) say(plot.open === null ? "it has no Data line" : "it has a Data line and no data")
    if (paper) {
      if (plot.dataShown || plot.rows > 0) say(`its Data line is on paper${plot.rows > 0 ? `, with ${plot.rows} rows of numbers` : ""}`)
      if (plot.captionShown) say("what a screen reader reads is on paper")
      if (plot.coloured > 0) say(`${plot.coloured} parts of it have a colour on paper`)
    } else if (plot.open !== null) {
      if (plot.word !== DATA_WORD || !plot.dataShown) say(`its Data line says “${plot.word}”${plot.dataShown ? "" : " and cannot be seen"}`)
      if (plot.dataWord < LETTERING) say(`the Data line's word stands out by only ${plot.dataWord} to 1`)
    }
  })
  return problems
}

// The one block that cannot be drawn: its sentence, and nothing typed in it on
// the page or in what search reads.
export const THE_MISTAKE = `
(async () => {
  const article = document.querySelector(".center article")
  const index = document.querySelector('script[src$="postscript.js"], script[src$="prescript.js"]')
  const search = await (await fetch(new URL("static/contentIndex.json", index.src))).text()
  const places = { "the page": document.documentElement.outerHTML, "search": search }
  const typed = []
  for (const [place, text] of Object.entries(places)) for (const word of ${JSON.stringify(TYPED)}) if (text.includes(word)) typed.push(word + " in " + place)
  return {
    figures: Array.from(article.querySelectorAll("figure.pl-figure-failed")).map((figure) => ({
      says: figure.textContent.trim(), parts: Array.from(figure.querySelectorAll("*")).map((part) => part.tagName.toLowerCase()).join(", "),
      seen: figure.checkVisibility({ visibilityProperty: true }) && figure.getBoundingClientRect().height > 10,
    })),
    typed,
    searchRead: search.includes("plantoir-after-mistake"),
    around: ["plantoir-before-mistake", "plantoir-after-mistake"].every((words) => article.innerText.includes(words)),
  }
})()
`

export function judgeMistake(seen) {
  const problems = []
  if (seen.figures.length !== 1) problems.push(`${seen.figures.length} plots that could not be drawn are on the page, not 1`)
  for (const figure of seen.figures) {
    if (figure.says !== INSTEAD || figure.parts !== "p") problems.push(`in place of the plot with a mistake stands “${figure.says}” (${figure.parts}), not the sentence “${INSTEAD}” alone`)
    if (!figure.seen) problems.push("the sentence in place of the plot with a mistake cannot be seen")
  }
  if (seen.typed.length > 0) problems.push(`what was typed in the plot with a mistake reached students: ${seen.typed.join(", ")}`)
  if (!seen.searchRead) problems.push("the page is not in what search reads, so the check would prove nothing")
  if (!seen.around) problems.push("the words before or after the plot with a mistake are gone")
  return problems
}
