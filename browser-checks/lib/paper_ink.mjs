// A box drawn on paper, read back from a printed PDF's pixels (#519; shared
// with My Progress since #595): is the box left of an item's words drawn in
// INK, and is anything drawn inside it? Used by task_boxes.mjs (the page's own
// boxes) and my_progress.mjs (the marks My Progress draws). The PDF's text
// layer cannot say this: a box in a colour too light for white paper is there
// all the same. poppler's pdftotext and pdftoppm; no packages.

import { execFileSync } from "node:child_process"
import { readFileSync } from "node:fs"
import { join } from "node:path"

const DPI = 150

// The box just left of an item's first words (`sequence`, one word each), on
// whichever sheet of `file` holds them; `folder` takes the pictures.
export function boxInkBefore(file, folder, sequence) {
  const sheets = execFileSync("pdftotext", ["-bbox", file, "-"], { encoding: "utf-8", stdio: ["ignore", "pipe", "ignore"] }).split("<page ").slice(1)
  for (let sheet = 0; sheet < sheets.length; sheet += 1) {
    const words = Array.from(sheets[sheet].matchAll(/<word xMin="([\d.]+)" yMin="([\d.]+)" xMax="([\d.]+)" yMax="([\d.]+)">(.*?)<\/word>/g))
      .map((match) => ({ xMin: Number(match[1]), yMin: Number(match[2]), xMax: Number(match[3]), yMax: Number(match[4]), word: match[5] }))
    const at = words.findIndex((_, index) => sequence.every((word, offset) => words[index + offset]?.word === word))
    if (at < 0) continue
    const page = String(sheet + 1)
    const prefix = join(folder, `p${page}`)
    execFileSync("pdftoppm", ["-r", String(DPI), "-gray", "-singlefile", "-f", page, "-l", page, file, prefix], { stdio: ["ignore", "ignore", "ignore"] })
    const image = readPgm(prefix + ".pgm")
    const word = words[at]
    const height = word.yMax - word.yMin
    return boxInk(image, { xMin: word.xMin - 3 * height, xMax: word.xMin - 1, yMin: word.yMin, yMax: word.yMax })
  }
  return { found: false, words: "not on paper" }
}

function readPgm(file) {
  const bytes = readFileSync(file)
  const fields = []
  let at = 0
  while (fields.length < 4) {
    while (/\s/.test(String.fromCharCode(bytes[at]))) at += 1
    let field = ""
    while (!/\s/.test(String.fromCharCode(bytes[at]))) {
      field += String.fromCharCode(bytes[at])
      at += 1
    }
    fields.push(field)
  }
  at += 1
  return { width: Number(fields[1]), height: Number(fields[2]), pixels: bytes.subarray(at) }
}

// A box drawn in INK, left of a word: its sides are the columns where ink
// (darker than 200 of 255) runs unbroken up and down through the word's
// middle for most of a box's height, and its top and bottom are where its
// left side's run ends; what is inside is counted - pixels darker than
// mid-grey, three pixels in from each edge. Not found: no side in ink, so the
// box does not show on paper (Quartz's own unticked box, in its light grey).
function boxInk(image, area) {
  const scale = DPI / 72
  // The box is not centred on the word's own box, so each row from the
  // word's middle up to its top is tried as the row its sides cross - from
  // the MIDDLE up, so the box found is this line's. pdftotext's word box is
  // as tall as the line and more (31pt for 12pt words), so its top reaches
  // into the line above; scanning from the top found the previous item's box
  // once #693 made a task row 4px shorter (measured: the unticked box read
  // 62 inked pixels, the ticked one's count, though the PDF draws it empty).
  for (let row = Math.round(((area.yMin + area.yMax) / 2) * scale); row >= Math.round(area.yMin * scale); row -= 1) {
    const found = boxInkThrough(image, area, row)
    if (found.found) return found
  }
  return { found: false }
}

function boxInkThrough(image, area, middle) {
  const scale = DPI / 72
  const left = Math.max(0, Math.floor(area.xMin * scale))
  const right = Math.min(image.width, Math.ceil(area.xMax * scale))
  const inked = (x, y) => y >= 0 && y < image.height && image.pixels[y * image.width + x] < 200
  const side = Math.round(12 * scale) // the box: 16 CSS px, 12 pt
  const runOf = (x) => {
    let up = 0
    while (up < 2 * side && inked(x, middle - up - 1)) up += 1
    let down = 0
    while (down < 2 * side && inked(x, middle + down + 1)) down += 1
    return inked(x, middle) ? { up, down, length: up + down + 1 } : { up: 0, down: 0, length: 0 }
  }
  const sides = []
  for (let x = left; x < right; x += 1) {
    const run = runOf(x)
    if (run.length >= 0.6 * side) sides.push({ x, run })
  }
  if (sides.length < 2 || sides[sides.length - 1].x - sides[0].x < 0.6 * side) return { found: false }
  const boxLeft = sides[0].x
  const boxRight = sides[sides.length - 1].x
  const boxTop = middle - sides[0].run.up
  const boxBottom = middle + sides[0].run.down
  let inside = 0
  for (let y = boxTop + 3; y <= boxBottom - 3; y += 1) {
    for (let x = boxLeft + 3; x <= boxRight - 3; x += 1) {
      if (image.pixels[y * image.width + x] < 128) inside += 1
    }
  }
  return { found: true, inside, width: boxRight - boxLeft + 1, height: boxBottom - boxTop + 1 }
}
