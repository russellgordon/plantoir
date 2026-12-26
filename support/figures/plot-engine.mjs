// Loads the engine that draws statistical plots, Vega and Vega-Lite (#1093),
// and turns one Vega-Lite description into SVG text. Used while a site is
// built; never by the site, never in a browser.
//
// Nothing is fetched. The two files are the ones the website builder carries
// (contracts/toolchain.json -> pins -> vega and vegaLite), run in a bare
// script context: no require, no process, no fetch. That stops an accident. It
// is NOT a sandbox: setTimeout and the others handed in are Node's own objects,
// and hostile code could reach Node through them. So only the pinned bytes run
// here, and a teacher's text goes into a description as data values and plain
// strings only, never as an expression, a field name or a `signal`. The one door Vega itself
// has to the outside, its data loader, is replaced by one that refuses, and a
// description that knocked on it is an error rather than a plot with its data
// missing (Vega only warns, and draws the empty axes).

import { createHash } from "crypto"
import { readFileSync } from "fs"
import { join } from "path"
import vm from "vm"

// In the order they must run: Vega-Lite's file reads `vega` as it loads.
export const ENGINE_FILES = [
  { pin: "vega", file: "vega.min.js" },
  { pin: "vegaLite", file: "vega-lite.min.js" },
]

// `folder` holds the two files. `pins` is the contract's list of pins, or
// null to load without checking. A file whose bytes are not the pinned ones is
// refused before it runs: the bytes hashed are the bytes run.
export function loadPlotEngine(folder, pins) {
  const said = []
  const keep = (...parts) => {
    said.push(parts.join(" "))
  }
  const surroundings = {
    console: { log: keep, info: keep, debug: keep, warn: keep, error: keep },
    structuredClone,
    setTimeout,
    clearTimeout,
    URL,
  }
  surroundings.self = surroundings
  vm.createContext(surroundings)

  const loaded = []
  for (const { pin, file } of ENGINE_FILES) {
    const bytes = readFileSync(join(folder, file))
    const sha256 = createHash("sha256").update(bytes).digest("hex")
    if (pins !== null) {
      const pinned = pins.find((one) => one.pin === pin)
      if (!pinned || pinned.fileSha256 !== sha256) {
        throw new Error(file + " is not the pinned file (its SHA-256 is " + sha256 + ")")
      }
    }
    vm.runInContext(bytes.toString("utf8"), surroundings, { filename: file })
    loaded.push({ pin, file, sha256, version: surroundings[pin].version })
  }
  return { vega: surroundings.vega, vegaLite: surroundings.vegaLite, loaded, said }
}

// The SVG text of one Vega-Lite description. Throws if it cannot be drawn, or
// if it asked for anything outside itself.
export async function drawSvg(engine, description) {
  const asked = []
  const refuse = (address) => {
    asked.push(String(address))
    return Promise.reject(new Error("nothing outside the plot is read"))
  }
  const compiled = engine.vegaLite.compile(description)
  const view = new engine.vega.View(engine.vega.parse(compiled.spec), {
    renderer: "none",
    loader: { load: refuse, sanitize: refuse },
  })
  const svg = await view.toSVG()
  if (asked.length > 0) {
    throw new Error("the plot asked for " + asked.join(", "))
  }
  return svg
}
