#!/usr/bin/env node
// Is the engine that draws statistical plots here, is it the pinned one, and
// does it draw (#1093)? Loads it as a build does and draws one small fixed
// plot, two bars from finished numbers. Run with no network inside the image
// by verify.sh, and by Windows' fetch-runtime.ps1 once the two files are in place.
//
//   node plot-engine-smoke.mjs --engine <folder of the two files>
//                              --toolchain <contracts/toolchain.json>
//
// Prints one line. "OK: ..." and exit 0, or "FAIL: ..." and exit 1.

import { readFileSync } from "fs"
import { loadPlotEngine, drawSvg } from "./plot-engine.mjs"

const DESCRIPTION = {
  width: 200,
  height: 120,
  data: {
    values: [
      { from: 10, to: 20, count: 5 },
      { from: 20, to: 30, count: 4 },
    ],
  },
  mark: { type: "bar", aria: false },
  encoding: {
    x: { field: "from", type: "quantitative", bin: { binned: true, step: 10 }, title: "Minutes" },
    x2: { field: "to" },
    y: { field: "count", type: "quantitative", title: "Students" },
  },
}

function argument(name) {
  const at = process.argv.indexOf("--" + name)
  if (at < 0 || at + 1 >= process.argv.length) {
    throw new Error("--" + name + " is missing")
  }
  return process.argv[at + 1]
}

// The bars are the paths of the one group Vega marks as rectangles.
function barsIn(svg) {
  const group = svg.match(/<g class="mark-rect role-mark[^>]*>(.*?)<\/g>/s)
  return group ? (group[1].match(/<path /g) || []).length : 0
}

try {
  const pins = JSON.parse(readFileSync(argument("toolchain"), "utf8")).pins
  const engine = loadPlotEngine(argument("engine"), pins)
  for (const one of engine.loaded) {
    const pinned = pins.find((pin) => pin.pin === one.pin).value
    if (one.version !== pinned) {
      throw new Error(one.file + " says it is version " + one.version + ", and the pin is " + pinned)
    }
  }
  const svg = await drawSvg(engine, DESCRIPTION)
  if (!svg.startsWith("<svg") || !svg.endsWith("</svg>")) {
    throw new Error("what came back is not a drawing")
  }
  if (barsIn(svg) !== DESCRIPTION.data.values.length) {
    throw new Error("the drawing has " + barsIn(svg) + " bars, not " + DESCRIPTION.data.values.length)
  }
  const files = engine.loaded.map((one) => one.file + " " + one.version + " " + one.sha256)
  console.log("OK: " + files.join(", ") + "; " + svg.length + " characters of SVG, Node " + process.version)
} catch (error) {
  console.log("FAIL: " + (error && error.message ? error.message : error))
  process.exitCode = 1
}
