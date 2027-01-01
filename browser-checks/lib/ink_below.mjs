// What a PDF has on paper below its last words (#1253): `inkBelow(file, folder,
// word)` finds the sheet `word` is on and answers `sheet`, `rows` (the rows of
// dots, at 100 a inch, with a mark in them between that line of words and the
// bottom inch, where a page's corners are) and `sheetsAfter`.
//
// Needs poppler (pdftotext, pdftoppm), as the checks that call it do.

import { execFileSync } from "node:child_process"
import { mkdtempSync, readFileSync, readdirSync } from "node:fs"
import { join } from "node:path"

const DPI = 100
// A hairline drawn across a row of dots is still darker than this.
const WHITE = 250
const CORNERS = 72

export function inkBelow(file, folder, word) {
  const sheets = execFileSync("pdftotext", ["-bbox", file, "-"], { encoding: "utf-8", stdio: ["ignore", "pipe", "ignore"] }).split("<page ").slice(1)
  const at = sheets.findIndex((sheet) => sheet.includes(word))
  if (at < 0) return { sheet: null, rows: 0, sheetsAfter: 0 }
  const line = new RegExp(`yMax="([\\d.]+)">[^<]*${word}`).exec(sheets[at])
  const height = Number(/height="([\d.]+)"/.exec(sheets[at])[1])
  const shots = mkdtempSync(join(folder, "ink-below-"))
  execFileSync("pdftoppm", ["-r", String(DPI), "-gray", "-f", String(at + 1), "-l", String(at + 1), file, join(shots, "p")], { stdio: "ignore" })
  // pdftoppm -gray writes binary PGM: "P5", width, height, maximum, then one byte a dot.
  const bytes = readFileSync(join(shots, readdirSync(shots)[0]))
  const head = /^P5\s+(\d+)\s+(\d+)\s+\d+\s/.exec(bytes.subarray(0, 64).toString("latin1"))
  const width = Number(head[1])
  const dots = bytes.subarray(head[0].length)
  let rows = 0
  for (let y = Math.ceil((Number(line[1]) * DPI) / 72) + 2; y < Math.floor(((height - CORNERS) * DPI) / 72); y += 1) {
    if (dots.subarray(y * width, (y + 1) * width).some((dot) => dot < WHITE)) rows += 1
  }
  return { sheet: at + 1, rows, sheetsAfter: sheets.length - at - 1 }
}
