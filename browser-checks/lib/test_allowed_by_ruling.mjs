// What the owner allowed the rendered check to leave out (rulings 288 and
// 313.17, #893, #917), and that it leaves out nothing else (lib/allowed_by_ruling.mjs with
// the real list in rendered_rows.json). No browser, no network:
//
//   node browser-checks/lib/test_allowed_by_ruling.mjs

import { readFileSync } from "node:fs"
import { dirname, join } from "node:path"
import { fileURLToPath } from "node:url"
import { allowedSkip, setAsideByRuling, setAsideWords, skipWords } from "./allowed_by_ruling.mjs"

const ROWS = JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), "..", "rendered_rows.json"), "utf-8"))
const SKIPS = ROWS.allowedByRuling.skips
const LINES = ROWS.allowedByRuling.consoleLines

let failures = 0
function expect(what, passed, detail = "") {
  if (!passed) failures += 1
  console.log(`${passed ? "OK" : "FAIL"}: ${what}${passed || detail === "" ? "" : ` (${detail})`}`)
}

const both = ["chromium", "webkit"]
const onThePC = { platform: "win32", engine: "webkit", running: both }

// Everything left out in one place: every row and sabotage the list lets go.
function leftOut(where) {
  const names = []
  for (const row of ROWS.rows) if (allowedSkip(SKIPS, { ...where, kind: "rows", name: row.name })) names.push("row " + row.name)
  for (const one of ROWS.sabotages) if (allowedSkip(SKIPS, { ...where, kind: "sabotages", name: one.name })) names.push("sabotage " + one.name)
  return names.sort()
}
const ON_THE_PC = ["row music play", "row phet", "sabotage music engine", "sabotage music percussion missing", "sabotage music sound missing", "sabotage own host media", "sabotage phet cropped", "sabotage phet isolation", "sabotage phet tracking"]

expect("in WebKit on a PC exactly the things ruled on are left out", JSON.stringify(leftOut(onThePC)) === JSON.stringify(ON_THE_PC), leftOut(onThePC).join(", "))
expect("in Edge on a PC nothing is left out", leftOut({ ...onThePC, engine: "chromium" }).length === 0)
expect("in Safari's engine on a Mac nothing is left out", leftOut({ ...onThePC, platform: "darwin" }).length === 0)
expect("in Chrome on a Mac nothing is left out", leftOut({ ...onThePC, platform: "darwin", engine: "chromium" }).length === 0)
expect("in WebKit on a PC with no Edge beside it nothing is left out: Edge is who it is left to", leftOut({ ...onThePC, running: ["webkit"] }).length === 0)

const phet = allowedSkip(SKIPS, { ...onThePC, kind: "rows", name: "phet" })
expect("a skip says it is one, by which ruling, and who checks it instead", /^skipped, allowed by ruling 288\.1: .*Edge/.test(skipWords(phet)), skipWords(phet))
// Music has a ruling of its own, 313.17, which extends 288.1: every line names it.
const music = allowedSkip(SKIPS, { ...onThePC, kind: "rows", name: "music play" })
expect("the music skip names its ruling, why, and who plays the tune instead", /^skipped, allowed by ruling 313\.17: a tune is not played .*cannot play sound; Edge plays it on a PC, and Safari's engine on a Mac$/.test(skipWords(music)), skipWords(music))
for (const entry of SKIPS) {
  for (const name of entry.rows) expect(`the row ${name} is a real one`, ROWS.rows.some((row) => row.name === name))
  for (const name of entry.sabotages) {
    const sabotage = ROWS.sabotages.find((one) => one.name === name)
    // Left to Edge must be true: a sabotage Edge does not run is left to nobody.
    const row = ROWS.rows.find((one) => one.name === sabotage?.aims)
    const runs = (engines) => !engines || engines.includes(entry.leftTo)
    expect(`the sabotage ${name} is a real one, and runs in ${entry.leftTo}`, Boolean(sabotage) && runs(sabotage.engines) && runs(sabotage.gateEngines) && runs(row.engines) && !sabotage.hosts)
  }
}
// A row left out must not be asked to prove itself, and one that is judged must be.
const provenOnThePC = ROWS.sabotages.filter((one) => one.aims === "phet" && !leftOut(onThePC).includes("sabotage " + one.name)).map((one) => one.name)
expect("PhET's credit line is still judged, and proven, in WebKit on a PC", JSON.stringify(provenOnThePC) === JSON.stringify(["phet credit"]), provenOnThePC.join(", "))

// A row set aside cannot hide a failure elsewhere: every other row that judges
// the Music page still runs in WebKit on a PC, and is still proven there.
const judgedOnMusic = ROWS.rows.filter((row) => (row.page === "Music" || row.page === "*") && !allowedSkip(SKIPS, { ...onThePC, kind: "rows", name: row.name })).map((one) => one.name)
expect("with the press of Play set aside, every other row on the Music page is still judged in WebKit on a PC", JSON.stringify(judgedOnMusic) === JSON.stringify(["music", "fonts", "clean page", "own host"]), judgedOnMusic.join(", "))
const musicProven = ROWS.sabotages.filter((one) => one.aims === "music" && !leftOut(onThePC).includes("sabotage " + one.name)).map((one) => one.name)
expect("the drawing, the credit and the long line are still proven in WebKit on a PC", JSON.stringify(musicProven) === JSON.stringify(["music drawing gone", "music credit", "music long line"]), musicProven.join(", "))

// The one console line (288.3).
const SITE = "[::1]:61826"
const SIMULATION = `http://${SITE}/static/phet/gas-properties/?yotta=false&allowLinks=false&locale=fr&screens=1`
const UNLOAD = "Permissions policy violation: unload is not allowed in this document."
const aside = (line, at, engine = "chromium", siteRoot = `http://${SITE}/`) => setAsideByRuling(LINES, { lines: [line], where: [at], engine, siteRoot }).size
expect("the line as Edge said it, from a simulation, is set aside", aside(`${UNLOAD} (${SIMULATION})`, SIMULATION) === 1)
expect("the same without its address after it is set aside", aside(UNLOAD, SIMULATION) === 1)
expect("the same line from the page itself is kept", aside(`${UNLOAD} (http://${SITE}/Rendered-Check/Simulation)`, `http://${SITE}/Rendered-Check/Simulation`) === 0)
expect("the same line from a page that only names a simulation in its address is kept", aside(UNLOAD, `http://${SITE}/Rendered-Check/Quiz?from=/static/phet/gas-properties/`) === 0)
expect("the same line from another host's simulation is kept", aside(UNLOAD, "https://phet.colorado.edu/static/phet/gas-properties/") === 0)
// A GitHub Pages website stands in a folder of its address (#669).
const IN_A_FOLDER = "https://account.github.io/abc1o-s1-2027/"
expect("the line from a simulation of a site in a folder of its address is set aside", aside(UNLOAD, `${IN_A_FOLDER}static/phet/gas-properties/`, "chromium", IN_A_FOLDER) === 1)
expect("the line from a simulation on the same host outside the site's folder is kept", aside(UNLOAD, "https://account.github.io/static/phet/gas-properties/", "chromium", IN_A_FOLDER) === 0
  && aside(UNLOAD, "https://account.github.io/another-site/static/phet/gas-properties/", "chromium", IN_A_FOLDER) === 0)
expect("the same line said nowhere is kept", aside(UNLOAD, "") === 0 && aside(UNLOAD, null) === 0)
expect("the same line in WebKit is kept", aside(UNLOAD, SIMULATION, "webkit") === 0)
expect("another permission refused in a simulation is kept", aside("Permissions policy violation: fullscreen is not allowed in this document.", SIMULATION) === 0)
expect("the line with anything after it is kept", aside(`${UNLOAD} And more.`, SIMULATION) === 0)
expect("the line with anything before it is kept", aside(`Uncaught: ${UNLOAD}`, SIMULATION) === 0)
expect("the refused inline handler of #1230 is kept", aside(`Executing inline event handler violates the following Content Security Policy directive 'script-src 'self''. (${SIMULATION})`, SIMULATION) === 0)
expect("the missing Web Audio is kept", aside("error: this browser does not support Web Audio", SIMULATION) === 0 && aside("error: this browser does not support Web Audio", SIMULATION, "webkit") === 0)

const three = setAsideByRuling(LINES, { lines: [UNLOAD, "something else", UNLOAD], where: [SIMULATION, SIMULATION, SIMULATION], engine: "chromium", siteRoot: `http://${SITE}/` })
expect("each line is set aside by its place, and the others stay", three.size === 2 && three.has(0) && !three.has(1) && three.has(2))
const words = setAsideWords(three)
expect("what is set aside is said once, with its count, its words and its ruling", words.length === 1 && words[0].includes("2 line(s)") && words[0].includes(UNLOAD) && words[0].endsWith("allowed by ruling 288.3"), words.join(" | "))
expect("nothing set aside says nothing", setAsideWords(new Map()).length === 0)

expect("only ruling 288's parts and 313.17 (music) are in the list", [...SKIPS, ...LINES].map((one) => one.ruling).sort().join(",") === "288.1,288.2,288.3,313.17")

console.log(failures === 0 ? "DONE: every case passed" : `DONE: ${failures} case(s) failed`)
process.exit(failures === 0 ? 0 : 1)
