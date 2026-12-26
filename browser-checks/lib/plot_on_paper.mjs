// What one statistical plot (#1093) looks like on paper, for the two checks
// that print: print_plain_page.mjs (⌘P) and print_handout.mjs (Print).
//
// Their fixtures hold one plot whose title is the word TITLE and whose label,
// at the drawing's foot, is the word FOOT: a histogram (HISTOGRAM), or 60 points
// whose Data line, longer than a sheet, was open when the page was printed
// (OPEN_POINTS). Chrome writes a drawing's lettering into a PDF as words, so
// poppler says where the drawing begins and ends, and its colours are read from
// the page as it would be printed. `plotOnPaper(file, folder, plot)` answers
// `problems`:
//
// - the title and the foot are each on paper once, on ONE sheet and in that
//   order: a plot split over two sheets is not whole;
// - a plot is its picture alone (plotFences.dataLine.onPaper): the word on the
//   Data line, the numbers typed and what a screen reader reads are nowhere;
// - the drawing is black on white: no colour anywhere in it, its bars or points
//   black (a plot printed from a dark page once kept the dark page's), and white
//   round it.
//
// Needs poppler (pdftotext, pdftoppm), as the checks that call it do.

import { execFileSync } from "node:child_process"
import { mkdtempSync, readFileSync, readdirSync } from "node:fs"
import { join } from "node:path"

const DATA_WORD = JSON.parse(readFileSync(new URL("../../contracts/shared-rules.json", import.meta.url), "utf-8")).plotFences.dataLine.word

export const TITLE = "plantoir-plot-title"
export const FOOT = "plantoir-plot-foot"
const DPI = 100
// How far apart a pixel's red, green and blue may be and still be a grey.
const GREY = 12
const BLACK = 40
const WHITE = 245
// Of each: its numbers as typed, the first words of its description, and the
// least of the drawing that is black. The histogram's bars fill about a sixth of
// it, and the 60 points a twentieth.
export const HISTOGRAM = { typed: /\b12,\s*15,\s*15\b/, described: "Histogram:", leastBlack: 0.08 }
export const OPEN_POINTS = { typed: /\b\d+\.(?:37|53)\b/, described: "Scatter plot:", leastBlack: 0.02 }
const LEAST_WHITE = 0.5

// pdftoppm writes binary PPM: "P6", width, height, maximum, then three bytes
// a pixel.
function readPpm(file) {
  const bytes = readFileSync(file)
  const head = /^P6\s+(\d+)\s+(\d+)\s+\d+\s/.exec(bytes.subarray(0, 64).toString("latin1"))
  return { width: Number(head[1]), height: Number(head[2]), pixels: bytes.subarray(head[0].length) }
}

export function plotOnPaper(file, folder, plot = HISTOGRAM) {
  const sheets = execFileSync("pdftotext", ["-bbox", file, "-"], { encoding: "utf-8", stdio: ["ignore", "pipe", "ignore"] }).split("<page ").slice(1)
  const found = { [TITLE]: [], [FOOT]: [] }
  let dataWords = 0
  sheets.forEach((sheet, index) => {
    for (const match of sheet.matchAll(/<word xMin="([\d.-]+)" yMin="([\d.-]+)" xMax="([\d.-]+)" yMax="([\d.-]+)">(.*?)<\/word>/g)) {
      if (match[5] === DATA_WORD) dataWords += 1
      if (Object.hasOwn(found, match[5])) found[match[5]].push({ sheet: index + 1, left: Number(match[1]), top: Number(match[2]), right: Number(match[3]), bottom: Number(match[4]) })
    }
  })
  // `end` is where the plot's foot ends and `lastWords` where the sheet's last
  // line does, its footer aside (the bottom inch), in points from the top.
  const answer = { sheet: null, end: null, lastWords: null, problems: [] }
  for (const [word, places] of Object.entries(found)) {
    if (places.length !== 1) answer.problems.push(`the plot's “${word}” is on paper ${places.length} times, not once`)
  }
  const words = execFileSync("pdftotext", [file, "-"], { encoding: "utf-8", stdio: ["ignore", "pipe", "ignore"] })
  if (dataWords > 0) answer.problems.push(`the word “${DATA_WORD}” is on paper`)
  const typed = plot.typed.exec(words)
  if (typed) answer.problems.push(`the numbers typed for the plot are on paper (“${typed[0].replace(/\s+/g, " ")}”)`)
  if (words.includes(plot.described)) answer.problems.push(`what a screen reader reads is on paper (“${plot.described}”)`)
  if (answer.problems.length > 0) return answer
  const [title, foot] = [found[TITLE][0], found[FOOT][0]]
  answer.sheet = title.sheet
  answer.end = foot.bottom
  const sheet = sheets[title.sheet - 1]
  const floor = Number(/height="([\d.]+)"/.exec(sheet)[1]) - 72
  answer.lastWords = foot.bottom
  for (const match of sheet.matchAll(/yMax="([\d.-]+)">/g)) if (Number(match[1]) <= floor) answer.lastWords = Math.max(answer.lastWords, Number(match[1]))
  if (foot.sheet !== title.sheet) {
    answer.problems.push(`the plot is split over sheets: its title on ${title.sheet}, its foot on ${foot.sheet}`)
    return answer
  }
  // By their middles: a word's box in a PDF is as high as its face allows.
  const height = (place) => Math.round((place.top + place.bottom) / 2)
  if (!(height(title) < height(foot))) answer.problems.push(`the plot's foot is not under its title (${height(title)} and ${height(foot)} pt down)`)

  // The drawing from its title's left end to as far right of the foot's middle.
  const shots = mkdtempSync(join(folder, "plot-on-paper-"))
  execFileSync("pdftoppm", ["-r", String(DPI), "-f", String(title.sheet), "-l", String(title.sheet), file, join(shots, "p")], { stdio: "ignore" })
  const image = readPpm(join(shots, readdirSync(shots)[0]))
  const scale = DPI / 72
  const middle = (foot.left + foot.right) / 2
  const left = Math.floor(title.left * scale)
  const right = Math.min(image.width, Math.ceil((2 * middle - title.left) * scale))
  let coloured = 0
  let black = 0
  let white = 0
  let every = 0
  for (let y = Math.floor(title.top * scale); y < Math.ceil(foot.bottom * scale); y += 1) {
    for (let x = left; x < right; x += 1) {
      const at = (y * image.width + x) * 3
      const parts = [image.pixels[at], image.pixels[at + 1], image.pixels[at + 2]]
      every += 1
      if (Math.max(...parts) - Math.min(...parts) > GREY) coloured += 1
      else if (parts[0] <= BLACK) black += 1
      else if (parts[0] >= WHITE) white += 1
    }
  }
  answer.black = Math.round((black / every) * 1000) / 1000
  answer.white = Math.round((white / every) * 1000) / 1000
  if (coloured > 0) answer.problems.push(`the plot is not black on white: ${coloured} of its ${every} dots of ink have a colour`)
  if (!(answer.black >= plot.leastBlack)) answer.problems.push(`the plot's bars or points are not black: only ${answer.black} of the drawing is`)
  if (!(answer.white >= LEAST_WHITE)) answer.problems.push(`the plot is not on white: only ${answer.white} of the drawing is`)
  return answer
}
