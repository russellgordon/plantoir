// Tests for lib/sketch_lines.mjs (#1200), with a stand-in sketch that empties
// as GeoGebra's does. Run by test_rendered_lib.py.
import { LinesJudge, readTheLines, watchTheLines } from "./sketch_lines.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${detail})`}`)
  if (!good) failures += 1
}

// A page with one sketch of 150 lines, opened after the watch is set.
function openedSketch() {
  let changed = null
  globalThis.MutationObserver = class {
    constructor(callback) { changed = callback }
    observe() {}
  }
  const classes = new Set()
  const canvas = { tagName: "CANVAS", addEventListener: (kind, listener) => { canvas.hears = listener } }
  const box = { id: "sketch-box", contains: (one) => one === box || one === canvas }
  const figure = {
    dataset: { geogebra: JSON.stringify({ commands: new Array(150).fill({ text: "A = (0, 0)" }) }) },
    classList: { contains: (name) => classes.has(name) },
    querySelector: () => box,
  }
  const api = {
    points: 0,
    loadedWith: null,
    getAllObjectNames() { return new Array(this.points).fill("P") },
    setBase64(file, loaded) { this.points = 0; this.loadedWith = file; this.loaded = loaded },
    newConstruction() { this.points = 0 },
  }
  let heard = null
  globalThis.window = { sketch: api, addEventListener: (kind, listener) => { heard = listener } }
  globalThis.document = { querySelectorAll: () => [figure] }
  watchTheLines(0)
  classes.add("pl-geogebra-loaded")
  changed()
  changed()
  const judge = new LinesJudge()
  // A Space on its way down the page: the window first, then, unless the
  // loader holds it back at the sketch's box, what it was pressed on.
  const space = (held, target = canvas, isTrusted = true) => {
    const event = { key: " ", isTrusted, target }
    heard?.(event)
    if (!held && target === canvas) canvas.hears?.(event)
  }
  return { api, judge, figure, box, space, count: (points) => { if (points !== undefined) api.points = points; judge.take(readTheLines(0)) } }
}

// The PC's run: 149 counted, then the next count falls in the finishing load.
const slow = openedSketch()
slow.count(80)
slow.count(149)
slow.api.points = 150
let calledBack = false
slow.api.setBase64("what the lines built", () => { calledBack = true })
slow.count()
slow.count(150)
slow.api.loaded()
expect("the sketch's own finishing load is no reset, though every point was never counted before it", slow.judge.reset() === null, slow.judge.reset())
expect("the loader's call still reaches GeoGebra, with its file and its answer", slow.api.loadedWith === "what the lines built" && calledBack, slow.api.loadedWith)
expect("the sketch is watched from the moment it opens", readTheLines(0).watching, "not watching")

const emptied = openedSketch()
emptied.count(80)
emptied.count(0)
expect("a reset while the lines run is a reset", emptied.judge.reset()?.includes("fell 1 times, to 0 from 80"), emptied.judge.reset())

const late = openedSketch()
late.count(151)
late.count(0)
expect("a reset after the last line, before the finishing load, is a reset", late.judge.reset()?.includes("fell 1 times, to 0 from 151"), late.judge.reset())

const unseen = openedSketch()
unseen.count(80)
unseen.api.newConstruction()
unseen.count(90)
expect("a reset between two counts is a reset: the loader starts its lines again", unseen.judge.reset()?.includes("start its lines again 1 times"), unseen.judge.reset())

const fromFile = openedSketch()
fromFile.count(80)
fromFile.api.points = 2
fromFile.api.setBase64("the sketch's file", () => {})
fromFile.count(90)
expect("a load of the sketch's file before every point is there is the lines starting again", fromFile.judge.reset()?.includes("start its lines again 1 times"), fromFile.judge.reset())

const marker = openedSketch()
marker.count(151)
marker.count(150)
expect("the loader's own marker taken out is no reset", marker.judge.reset() === null, marker.judge.reset())

const held = openedSketch()
held.space(true)
held.space(true, held.box)
held.space(true, { tagName: "BODY" })
held.count(80)
expect("a Space the loader holds back never reached the sketch", held.judge.letThrough() === null && held.judge.aimed === 1, `${held.judge.letThrough()}, aimed ${held.judge.aimed}`)

const let_through = openedSketch()
let_through.space(true)
let_through.space(false)
let_through.count(80)
expect("a Space that reaches the sketch while its lines run is seen, though no reset came of it", let_through.judge.letThrough()?.includes("1 of 2 presses") && let_through.judge.reset() === null, let_through.judge.letThrough())

const over = openedSketch()
over.figure.dataset.geogebraCommands = "ran"
over.space(false)
over.count(150)
expect("a Space once the lines are over is the student's own", over.judge.letThrough() === null && over.judge.aimed === 0, over.judge.letThrough())

const scripted = openedSketch()
scripted.space(false, undefined, false)
scripted.count(80)
expect("a key no person pressed is not counted", scripted.judge.letThrough() === null && scripted.judge.aimed === 0, scripted.judge.letThrough())

process.exit(failures > 0 ? 1 : 0)
